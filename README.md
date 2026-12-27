# Hotspot Manager 1.0.1

Windows x64 WPF app for Wi-Fi hotspot and Ethernet Internet Connection Sharing, device management, usage quotas, and reports.

Build a self-contained version with `Scripts\Publish-Standalone.cmd`. Build the installer with `Scripts\Build-Installer.cmd` after installing .NET 8 SDK and Inno Setup 6 on the build PC.

Per-device packet metering requires Npcap via SharpPcap.

## Exit and resume

The title bar shows the installed version. Closing with X keeps the tray app running. **Exit** in the window or the tray stops the managed hotspot or selected ICS pair and closes monitoring. If Windows reports a shutdown failure, the app stays open for retry. Exit saves the selected route, network name and password (protected for the current Windows user). Opening the app resumes sharing on the saved adapters if it was active at Exit. Stop sharing before Exit to start idle. Windows DNS changes persist independently.

In Website rules, **Enable website filters** pauses or resumes the enabled rules together. Individual switches keep their settings across restarts and output changes.

## Network controls

Newly discovered devices start with Internet OFF. Existing saved approvals and manual blocks are preserved. While monitoring, WFP applies a default-deny forwarding rule for the selected sharing interface; only unambiguously discovered source addresses of approved clients are permitted. Website blocks have higher priority. The existing MAC filters still enforce device blocks and limits. This requires live gateway testing to confirm Windows NAT and adapter behavior; an approved device with a changed or undiscovered IP must be detected before forwarding is allowed. It is not protection against address spoofing. When Windows omits a connected Wi-Fi client’s IPv4, the app checks for a single matching neighbor on the capture adapter. If the address is missing or ambiguous, reconnect the client. Keep monitoring running.

In Devices, select a client and enter independent download and upload limits in Mbps. Use 0 to remove a limit. Packet capture and temporary Windows Filtering Platform filters implement a best-effort policer. Bursts, retransmissions and adapter timing affect throughput. This does not queue traffic or guarantee a precise speed.

Website rules resolve a hostname and its www counterpart to IPv4 and IPv6 destinations. A facebook.com rule (including www, m, mobile or web) also resolves common Facebook app API, fallback and messaging hosts. Existing rules pick this up on refresh. Shared destinations may affect Messenger or Facebook Login. This is an IP filter, so cached content remains visible and an app using different destinations may still connect. Rules only affect forwarded traffic on the sharing interface while monitoring is running. Refresh IPs updates the cache. DNS results can vary by client and shared CDN addresses may affect other domains. VPNs and alternate hostnames can bypass these rules. A URL path does not narrow the block.

## Verification

Run dotnet run --project Tests/TrafficChecks.csproj -c Release for counter, rate and domain checks. The disposable Windows CI runner also registers and removes temporary test filters on an unused interface with documentation addresses, verifies the light-only layout, responsive tables and rounded dropdowns at two sizes and builds the installer. These checks do not measure real client throughput.
