# Hotspot Manager 1.0

Windows x64 WPF app for Wi-Fi hotspot and Ethernet Internet Connection Sharing, device management, usage quotas, and reports.

Build a self-contained version with `Scripts\Publish-Standalone.cmd`. Build the installer with `Scripts\Build-Installer.cmd` after installing .NET 8 SDK and Inno Setup 6 on the build PC.

Per-device packet metering requires Npcap via SharpPcap.

## Network controls

In Devices, select a client and enter independent download and upload limits in Mbps. Use 0 to remove a limit. Packet capture and temporary Windows Filtering Platform filters implement a best-effort policer. Bursts, retransmissions and adapter timing affect throughput. This does not queue traffic or guarantee a precise speed.

Website rules resolve a hostname and its www counterpart to IPv4 and IPv6 destinations. Rules only affect forwarded traffic on the sharing interface while monitoring is running. Refresh IPs updates the cache. DNS results can vary by client and shared CDN addresses may affect other domains. VPNs and alternate hostnames can bypass these rules. A URL path does not narrow the block.

## Verification

Run dotnet run --project Tests/TrafficChecks.csproj -c Release for counter, rate and domain checks. The disposable Windows CI runner also registers and removes temporary test filters on an unused interface with documentation addresses, renders both themes at two sizes and builds the installer. These checks do not measure real client throughput.
