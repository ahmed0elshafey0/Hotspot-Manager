using System.Net;

namespace HotspotManager.Engine;

// Use the remote endpoint, never the client's own private address. The same
// prefixes exempt forwarded LAN traffic from short WFP rate windows.
internal sealed class TrafficScope
{
    internal readonly List<(IPAddress Address,int Bits)> Local = [];
    internal TrafficScope(IEnumerable<(IPAddress Address,int Bits)>? extra=null)
    {
        foreach(var cidr in new[]{"0.0.0.0/8","10.0.0.0/8","127.0.0.0/8","169.254.0.0/16",
            "172.16.0.0/12","192.168.0.0/16","224.0.0.0/3","::/128","::1/128","fc00::/7","fe80::/10","ff00::/8"})
        {
            var parts=cidr.Split('/');
            Local.Add((IPAddress.Parse(parts[0]),int.Parse(parts[1])));
        }
        if(extra==null) return;
        foreach(var (address,bits) in extra)
        {
            var bytes=address.GetAddressBytes();
            if(bits<=0 || bits>bytes.Length*8) continue;
            for(var i=bits;i<bytes.Length*8;i++) bytes[i/8]&=(byte)~(128>>(i%8));
            var prefix=new IPAddress(bytes);
            if(!Local.Contains((prefix,bits))) Local.Add((prefix,bits));
        }
    }

    internal bool IsLan(ReadOnlySpan<byte> packet,bool upload)
    {
        if(packet.Length<20) return true;
        var remote=(packet[0]>>4) switch
        {
            4=>packet.Slice(upload?16:12,4),
            6 when packet.Length>=40=>packet.Slice(upload?24:8,16),
            _=>ReadOnlySpan<byte>.Empty
        };
        if(remote.IsEmpty) return true;
        Span<byte> network=stackalloc byte[16];
        foreach(var (prefix,bits) in Local)
        {
            if(!prefix.TryWriteBytes(network,out var length) || length!=remote.Length) continue;
            var n=bits/8;
            if(remote[..n].SequenceEqual(network[..n]) &&
               (bits%8==0 || (remote[n]^(int)network[n])>>(8-bits%8)==0)) return true;
        }
        return false;
    }
}

// All members reference this same pair. Refreshing policies never replenishes
// a bucket unless the configured rate actually changes.
internal sealed class GroupRate
{
    private readonly RateBudget _down=new(),_up=new();
    private readonly object _gate=new();
    internal volatile bool DownBlocked,UpBlocked;
    internal void Configure(long down,long up,long now)
    {
        lock(_gate)
        {
            _down.Configure(down,now);
            _up.Configure(up,now);
            DownBlocked=_down.Blocked;
            UpBlocked=_up.Blocked;
        }
    }
    internal bool Observe(bool upload,int bytes,long now,out bool changed)
    {
        lock(_gate)
        {
            var budget=upload?_up:_down;
            var previous=budget.Blocked;
            var skip=budget.Observe(now,bytes);
            changed=previous!=budget.Blocked;
            DownBlocked=_down.Blocked;
            UpBlocked=_up.Blocked;
            return skip;
        }
    }
}
