#nullable enable
using System.IO;
using System.Reflection;
using HotspotManager.Engine;
using SharpPcap;
using SharpPcap.LibPcap;

// Exercise SharpPcap's event contract without opening an adapter or WFP session.
// A real OS wait handle makes a missed Dispose visible in the long-run measurements.
public class CaptureFixture : DispatchProxy
{
    private static readonly byte[] Frame = MakeFrame();
    private static byte[] MakeFrame()
    {
        var bytes = new byte[128];
        bytes[0] = 2;
        bytes[5] = 1;
        bytes[6] = 2;
        bytes[11] = 42;
        bytes[12] = 8;
        bytes[14] = 0x45;
        bytes[17] = 114;
        bytes[22] = 64;
        bytes[23] = 17;
        new byte[] { 192,168,1,9, 192,0,2,1 }.CopyTo(bytes, 26);
        return bytes;
    }

    private readonly EventWaitHandle _handle = new(false, EventResetMode.AutoReset);
    private PacketArrivalEventHandler? _packet;
    private CaptureStoppedEventHandler? _stopped;
    private int _stops, _disposals;
    internal string? FailAt { get; set; }
    internal static CaptureFixture CreateDevice() => (CaptureFixture)Create<ICaptureDevice, CaptureFixture>();

    internal Task Start(L2HotspotTrafficMonitor meter) =>
        meter.OpenWithRetryAsync(() => meter.AttachCapture((ICaptureDevice)this, () => { }), Task.Delay);

    internal Action LateCallbacks()
    {
        var packet = _packet ?? throw new Exception("Missing packet subscription");
        var stopped = _stopped ?? throw new Exception("Missing stop subscription");
        return () =>
        {
            packet(this, Packet());
            stopped(this, CaptureStoppedEventStatus.ErrorWhileCapturing);
        };
    }

    private PacketCapture Packet() => new((ICaptureDevice)this, new PcapHeader(0, 0, 128, 128), Frame);
    internal void Emit() => _packet?.Invoke(this, Packet());
    internal void EmitClient(byte suffix,bool local)
    {
        var bytes=(byte[])Frame.Clone();
        bytes[11]=suffix;
        bytes[29]=(byte)(suffix-33);
        if(local)new byte[]{192,168,1,100}.CopyTo(bytes,30);
        _packet?.Invoke(this,new PacketCapture((ICaptureDevice)this,new PcapHeader(0,0,128,128),bytes));
    }

    internal void VerifyClosed()
    {
        if (_stops != 1 || _disposals != 1 || _packet != null || _stopped != null || !_handle.SafeWaitHandle.IsClosed)
            throw new Exception($"Capture cleanup failed. Stop calls {_stops}, dispose calls {_disposals}");
    }

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        switch (method!.Name)
        {
            case "add_OnPacketArrival": _packet += (PacketArrivalEventHandler)args![0]!; break;
            case "remove_OnPacketArrival": _packet -= (PacketArrivalEventHandler)args![0]!; break;
            case "add_OnCaptureStopped": _stopped += (CaptureStoppedEventHandler)args![0]!; break;
            case "remove_OnCaptureStopped": _stopped -= (CaptureStoppedEventHandler)args![0]!; break;
            case "Open": break;
            case "StartCapture": break;
            case "StopCapture": _stops++; break;
            case "Dispose": _disposals++; _handle.Dispose(); break;
            case "get_LinkType": return PacketDotNet.LinkLayers.Ethernet;
            default: throw new NotSupportedException(method.Name);
        }
        if (FailAt == method.Name) throw new IOException("Simulated " + method.Name);
        return null;
    }

    internal static L2HotspotTrafficMonitor Meter()
    {
        var meter = new L2HotspotTrafficMonitor();
        const string mac = "02:00:00:00:00:2A";
        meter.SetClients([new HotspotClientAddresses(mac, ["192.168.1.9"])]);
        meter.SetDevicePolicy(mac, true, 0, false);
        return meter;
    }
}
