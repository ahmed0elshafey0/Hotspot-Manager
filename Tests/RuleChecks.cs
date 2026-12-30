using HotspotManager.Engine;
using System.Net;
using System.Buffers.Binary;

internal static class RuleChecks
{
    internal static void Run()
    {
        static void Require(bool ok, string what)
        {
            if (!ok) throw new Exception("Policy isolation: " + what);
        }
        var utc = DateTime.UtcNow;
        var local = new[]{"127.0.0.1","192.168.1.201","10.0.0.1","172.16.1.1","169.254.1.1",
            "100.64.1.1","fe80::1","fd01::2","ff02::1","::ffff:192.168.1.1"}.Select(IPAddress.Parse).ToArray();
        var server = IPAddress.Parse("2001:db8::123");
        var cache = new WebsiteAddressCache(local,utc);
        cache.Remember([server,..local],utc);
        Require(cache.Current(utc).SetEquals([server]),"local destination entered global website filters");
        var client = IPAddress.Parse("2001:db8::1");
        var saturday = new DateTime(2030,3,30,23,45,0);
        var rule = new SiteRule(Guid.NewGuid(),"example.org",["phone"],64,1425,15,0,0);
        Require(!rule.Active(saturday.AddTicks(-1)) && rule.Active(saturday) &&
            rule.Active(saturday.AddMinutes(30).AddTicks(-1)) && !rule.Active(saturday.AddMinutes(30)),"week wrap");
        var policies = new SitePolicy();
        policies.Clients([("phone",client),("other",client)]);
        policies.Configure([rule],new(){[rule.Domain]=[server,..local]});
        Require(!policies.DenyAddress(client,"example.org") && policies.Snapshot(0).Count==0,"ambiguous IPv6 address");
        policies.Clients([("phone",client)]);
        Require(policies.DenyAddress(client,"cdn.example.org") && !policies.DenyAddress(client,"example.org.invalid")
            && policies.Snapshot(1).SetEquals([new(client,server,true),new(client,server,false)]),"scope");
        var settings = new EngineSettings { SiteRules=[rule] };
        var ended = settings.ActiveSiteRules(saturday.AddMinutes(30));
        policies.Configure(ended,new());
        Require(policies.Snapshot(2).Count==0 && settings.GlobalDomains(["example.org"],ended).Contains("example.org"),"full block priority");

        foreach(bool v6 in new[]{false,true})
        {
            int header = v6?40:20;
            byte[] packet = new byte[header+1208];
            packet[0] = v6?(byte)0x60:(byte)0x45;
            packet[v6?6:9]=17;
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(v6?4:2),v6?(ushort)1208:(ushort)packet.Length);
            var udp = packet.AsSpan(header);
            BinaryPrimitives.WriteUInt16BigEndian(udp[2..],443);
            BinaryPrimitives.WriteUInt16BigEndian(udp[4..],1208);
            Require(L2HotspotTrafficMonitor.IsUdp443(packet) && NativeClassifier.InitialLength(packet)==0,"ordinary UDP is not QUIC");
            udp[8]=0xc0;
            udp[12]=1;
            Require(NativeClassifier.InitialLength(packet)==packet.Length,"v1 candidate");
            udp[8]=0xd0;
            BinaryPrimitives.WriteUInt32BigEndian(udp[9..],0x6b3343cf);
            Require(NativeClassifier.InitialLength(packet)==packet.Length && NativeClassifier.InitialLength(packet[..^1])==0,"v2 bounds");
            if(v6) packet[6]=44; else packet[6]=32;
            Require(!L2HotspotTrafficMonitor.IsUdp443(packet) && NativeClassifier.InitialLength(packet)==0,"fragment");
        }
        Console.WriteLine("Private DNS answers, IPv6 scopes, weekend schedules and QUIC candidate checks passed");
    }
}
