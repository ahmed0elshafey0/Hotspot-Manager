# Third-party notices

## SharpPcap

Hotspot Manager uses SharpPcap from NuGet to capture packets through the installed Npcap/libpcap-compatible service. SharpPcap is an open-source project; retain and comply with the license shipped with the upstream NuGet package.

- Upstream: https://github.com/dotpcap/sharppcap
- NuGet version referenced: 6.3.1

## Npcap

Npcap is not bundled. Interactive Setup downloads the installer directly from the publisher when needed. The publisher’s license and installation limits apply. See https://npcap.com/#download. Refer to its license and redistribution terms before redistributing installers or runtime files.

## Microsoft.Data.Sqlite

The project references Microsoft.Data.Sqlite 8.0.11 from NuGet. Its license and notices are available in the upstream package.

This archive intentionally excludes WinDivert binaries and its installation script because the former engine path was not working reliably with Windows NAT on the target setup.
