# Hotspot Manager 1.0.15

Windows x64 WPF app for Wi-Fi hotspot and Ethernet Internet Connection Sharing, device management, usage quotas, and reports.

Build a self-contained version with `Scripts\Publish-Standalone.cmd`. Build the installer with `Scripts\Build-Installer.cmd` after installing .NET 8 SDK and Inno Setup 6.1 or later on the build PC.

Per-device packet metering requires Npcap via SharpPcap. Setup checks the Npcap driver service registration and x64 capture DLLs. If missing, interactive Setup downloads Npcap 1.90 directly from https://npcap.com, verifies its SHA-256 and starts the publisher's wizard. Complete that wizard to continue. If prompted, restart Windows and rerun Setup. For offline or silent deployment, install Npcap first. Updating the pinned download requires updating its SHA-256 in Installer/HotspotManager.iss.

## Exit and resume

The title bar shows the installed version. Closing with X keeps the tray app running. **Exit** in the window or the tray stops the managed hotspot or selected ICS pair and closes monitoring. If Windows reports a shutdown failure, the app stays open for retry. Exit saves the selected route, network name and password (protected for the current Windows user). Active Wi-Fi and Static Gateway sessions resume on the saved adapters. Static Gateway requires the same fixed LAN address. ICS always requires a manual start because Windows can overwrite the Ethernet IP. If ICS replaced your IP, stop sharing, enter the intended Gateway IPv4 and click Start sharing to confirm the change. Stop sharing before Exit to start idle. Windows DNS changes persist independently.

In Website rules, **Enable website filters** pauses or resumes the enabled rules together. Individual switches keep their settings across restarts and output changes.

## Network controls

New devices start with Internet OFF. WFP denies incoming unicast IPv4 and IPv6 frames on the sharing adapter by default. An approved MAC gets a higher-priority permit before Windows ICS translates addresses. Changing IP or missing address information in Windows no longer cancels approval. Broadcast DHCP requests, ARP and multicast neighbor discovery remain available. Website rules still apply at the forwarding layer. A randomized MAC that changes looks like a new device. MAC filtering cannot prevent impersonation. Verify access and blocking on a real Windows gateway with Npcap installed.

In Devices, select a client and enter independent download and upload limits in Mbps. Use 0 to remove a limit. Packet capture and temporary Windows Filtering Platform filters implement a best-effort policer. Bursts, retransmissions and adapter timing affect throughput. This does not queue traffic or guarantee a precise speed.

Website rules resolve a hostname and its www counterpart to IPv4 and IPv6 destinations. A facebook.com rule (including www, m, mobile or web) also resolves common Facebook app API, fallback and messaging hosts. Existing rules pick this up on refresh. Shared destinations may affect Messenger or Facebook Login. This is an IP filter, so cached content remains visible and an app using different destinations may still connect. Rules only affect forwarded traffic on the sharing interface while monitoring is running. Refresh IPs updates the cache. DNS results can vary by client and shared CDN addresses may affect other domains. VPNs and alternate hostnames can bypass these rules. A URL path does not narrow the block.

## Static Gateway (NAT)

Select Ethernet and enter a free client gateway beside Target adapter. Editing selects Static Gateway. Apply selection stores the preferred IP per adapter. Start sharing also saves it and asks before permanently configuring the target with no IPv4 default gateway and DHCP off. It retains the current prefix or uses /24 for missing or link-local addresses. The address remains after Stop or a NAT failure. A filled Gateway IPv4 field takes priority over ICS at Apply and Start, including saved addresses. Clear it to use automatic ICS for this session. Static Gateway does not provide DHCP. Configure client addresses, gateway and DNS manually or through a separate DHCP server. The app probes Get-NetNat before editing the network. If the provider is missing, a manual start can offer experimental fixed-address ICS for /24 networks with no active ICS. Windows may briefly assign 192.168.137.1 and issue mismatched DHCP leases. Avoid competing DHCP servers. Configure clients manually and test forwarding from an approved device. The app checks the pair and address after activation and requests shutdown on address drift. This mode requires confirmation on each start. An existing NAT or a permissions error blocks startup.

Keep the clients on their existing Ethernet subnet. Set their default gateway to the displayed Ethernet address, choose a reachable DNS resolver and approve their MAC addresses under Devices. This mode supplies IPv4 routing only. Use existing LAN DHCP settings or manual addresses. Stop or Exit removes the session NAT and restores Ethernet forwarding if the app enabled it.

## Ethernet startup

Connect the Ethernet cable before starting ICS. Setup of the private interface may temporarily interrupt Npcap. The app keeps the selected adapter protected and retries a missing interface for up to ten seconds. If error 2150891563 persists, run `Scripts\Diagnose-Npcap.cmd`. Verify that the Ethernet adapter is Up and its Npcap driver binding is enabled in Windows Network Connections (`ncpa.cpl`).

## Verification

Run dotnet run --project Tests/TrafficChecks.csproj -c Release for counter, rate and domain checks. The disposable Windows CI runner also registers and removes temporary test filters on an unused interface with documentation addresses, verifies the light-only layout, responsive tables and rounded dropdowns at two sizes and builds the installer. These checks do not measure real client throughput.
