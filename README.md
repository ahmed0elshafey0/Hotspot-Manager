# Hotspot Manager 1.0

Windows x64 WPF app for Wi-Fi hotspot and Ethernet Internet Connection Sharing, device management, usage quotas, and reports.

Build a self-contained version with `Scripts\Publish-Standalone.cmd`. Build the installer with `Scripts\Build-Installer.cmd` after installing .NET 8 SDK and Inno Setup 6 on the build PC.

Per-device packet metering requires Npcap via SharpPcap.

Website blocking
- The Website Blocking tab stores domain rules and installs temporary IPv4 destination filters for traffic forwarded from the active hotspot interface. Rules are applied while the traffic monitor/WFP session is running.
- This is best-effort IP-based blocking, not hostname/SNI inspection. Shared hosting/CDNs can cause collateral blocking; IPv6, encrypted DNS, VPNs, alternate subdomains, cached connections, and changing site IPs may bypass or limit a rule. Use the Refresh IPs action to refresh the resolved addresses.
