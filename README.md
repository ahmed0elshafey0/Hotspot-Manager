# Hotspot Manager 1.0.18

Windows x64 WPF app for Wi-Fi hotspot and Ethernet Internet Connection Sharing, device management, usage quotas, and reports.

Build a self-contained version with `Scripts\Publish-Standalone.cmd`. Build the installer with `Scripts\Build-Installer.cmd` after installing .NET 8 SDK and Inno Setup 6.1 or later on the build PC.

Per-device packet metering requires Npcap via SharpPcap. Setup checks the Npcap driver service registration and x64 capture DLLs. If missing, interactive Setup downloads Npcap 1.90 directly from https://npcap.com, verifies its SHA-256 and starts the publisher's wizard. Complete that wizard to continue. If prompted, restart Windows and rerun Setup. For offline or silent deployment, install Npcap first. Updating the pinned download requires updating its SHA-256 in Installer/HotspotManager.iss.

## Exit and resume

The title bar shows the installed version. Only one Hotspot Manager instance runs per Windows desktop session. Launching the shortcut again activates the existing window, including when it is minimized or hidden. Closing with X keeps the tray app running. **Exit** in the window or the tray stops the managed hotspot or selected ICS pair and closes monitoring. If Windows reports a shutdown failure, the app stays open for retry. Exit saves the selected route, network name and password (protected for the current Windows user). Active Wi-Fi sessions resume on the saved adapters. ICS requires a manual start because Windows can overwrite the Ethernet IP. If ICS replaced your IP, stop sharing, enter the intended Gateway IPv4 and click Start sharing to confirm the change. Stop sharing before Exit to start idle. Windows DNS changes persist independently.

In Website rules, the **Enable website filters** switch pauses or resumes the enabled rules together. Individual switches keep their settings across restarts and output changes.

In About → Notifications, turn all optional pop-up notifications off or control quota warnings, device connections, available updates, and background reminders individually. The master switch preserves the individual choices, and all settings persist across restarts. Muting affects alerts only. Quota enforcement, device approval, reports, update checks, and important error dialogs continue to work.

## Network controls

New devices start with Internet OFF. WFP denies incoming unicast IPv4 and IPv6 frames on the sharing adapter by default. An approved MAC gets a higher-priority permit before Windows ICS translates addresses. Changing IP or missing address information in Windows no longer cancels approval. Broadcast DHCP requests, ARP and multicast neighbor discovery remain available. Website rules still apply at the forwarding layer. A randomized MAC that changes looks like a new device. MAC filtering cannot prevent impersonation. Verify access and blocking on a real Windows gateway with Npcap installed.

In Devices, select a client and enter independent download and upload limits in Mbps. Use 0 to remove a limit. Packet capture and temporary Windows Filtering Platform filters implement a best-effort policer. Bursts, retransmissions and adapter timing affect throughput. This does not queue traffic or guarantee a precise speed.

Website rules resolve a hostname and its www counterpart to IPv4 and IPv6 destinations. A facebook.com rule (including www, m, mobile or web) also resolves common Facebook app API, fallback and messaging hosts. Existing rules pick this up on refresh. Shared destinations may affect Messenger or Facebook Login. This is an IP filter, so cached content remains visible and an app using different destinations may still connect. Rules only affect forwarded traffic on the sharing interface while monitoring is running. Refresh IPs updates the cache. DNS results can vary by client and shared CDN addresses may affect other domains. VPNs and alternate hostnames can bypass these rules. A URL path does not narrow the block.

## Ethernet Sharing (ICS)

Enter the desired client gateway next to the target. Apply selection and Start sharing save it per adapter. Leave it blank to use automatic Windows ICS addressing. Starting ICS may briefly set 192.168.137.1. After Windows activates the selected pair, the app applies your address, disables DHCP on the target adapter and removes its IPv4 default gateway. This setting persists. The app verifies the address and requests shutdown on a mismatch.

Windows ICS may still offer DHCP leases on its own subnet. Avoid competing DHCP servers. For a custom address, manually configure each client's IP, mask, gateway and DNS. Approve the device in Devices and test Internet access. Ethernet sharing requires a manual start after reopening.

## Ethernet startup

Connect the Ethernet cable before starting ICS. Setup of the private interface may temporarily interrupt Npcap. The app keeps the selected adapter protected and retries a missing interface for up to ten seconds. If error 2150891563 persists, run `Scripts\Diagnose-Npcap.cmd`. Verify that the Ethernet adapter is Up and its Npcap driver binding is enabled in Windows Network Connections (`ncpa.cpl`).

## Verification

Run dotnet run --project Tests/TrafficChecks.csproj -c Release for counter, rate and domain checks. The disposable Windows CI runner also registers and removes temporary test filters on an unused interface with documentation addresses, verifies the light-only layout, responsive tables and rounded dropdowns at two sizes and builds the installer. These checks do not measure real client throughput.
