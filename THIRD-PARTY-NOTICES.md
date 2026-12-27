# Third-party notices

## SharpPcap

Hotspot Manager uses SharpPcap from NuGet to capture packets through the installed Npcap/libpcap-compatible service. SharpPcap is an open-source project; retain and comply with the license shipped with the upstream NuGet package.

- Upstream: https://github.com/dotpcap/sharppcap
- NuGet version referenced: 6.3.1

## Npcap

Npcap is not bundled. Interactive Setup downloads the installer directly from the publisher when needed. The publisher’s license and installation limits apply. See https://npcap.com/#download. Refer to its license and redistribution terms before redistributing installers or runtime files.

## Microsoft.Data.Sqlite

The project references Microsoft.Data.Sqlite 8.0.11 from NuGet. Its license and notices are available in the upstream package.

## Optional port controls

Windows release builds include the unmodified x64 WinDivert 2.2.2 DLL and signed driver with their upstream license in PortFilter. Source and build instructions: https://github.com/basil00/WinDivert/tree/v2.2.2 . This component is reserved for optional reply filtering on the client-facing adapter.

## nDPI classifier

Release builds include an isolated hostname classifier using the replaceable nDPI 5.0 shared library under LGPLv3 or later. The LGPL is in Classifier/nDPI-LGPL.txt. Corresponding upstream source: https://github.com/ntop/nDPI/tree/375f99ef9fb4999d778b57bbeece171b3fa9fba6 . The helper source is Native/Classifier.c. See Scripts/Build-Classifier.sh to build or relink it with a modified library. Reverse engineering for debugging library modifications is permitted.
