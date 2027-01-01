# Verified 1.0.77 · docs/verified-77

[RoutePilot v1.0.77](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.77) matches main at `716d1b784c3194d8228dbab7397870d16d55aaf5`. [Windows branch checks](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53161135646), [main checks](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53162202447) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53162202448) succeeded. The downloaded installer measured 64,106,276 bytes. SHA-256 `e0c01b9378e491cdfdde86aab9cc0c5fb5b36414af7c74a0bd534291ad94a7ec` matched the checksum file and GitHub asset digest.

Windows and local PowerShell fixtures simulated 13 SharedAccess paths without contacting SCM or ICS. A malformed DHCP response reproduced a false ACK on the previous parser. Regression checks now reject duplicate, truncated and unterminated options while accepting padded Offer, ACK and NAK. The browser fixture covered review, cancellation, confirmation, busy state and Ethernet exclusion at six widths plus forced colors. Hosted checks cover session permissions, route changes and queued DNS cancellation. Local traffic tests include 200 simulated capture cycles and 24 DNS listener restarts.

Pending acceptance includes physical lease acquisition, Windows service recovery and reconnect, mobile import/export, native WPF accessibility, capture and driver performance, routing recovery, upgrade and rollback. Remote routing reset remains unavailable. Do not infer lease or WAN access from service state.

# Verified 1.0.76 · docs/verified-76

[RoutePilot v1.0.76](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.76) matches main at `27fdc8af1a06b4fb96f445e61cd0c61ff22623c9`. [Windows branch checks](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53123162210), [main checks](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53158806601) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53158806610) succeeded. The downloaded installer measured 64,092,134 bytes. SHA-256 `e0f0b105707e6a5d3565f3f8b58d09b49b5e77a19f3bd57535d2f214c0a6c584` matched the checksum file and GitHub asset digest.

This release cancels obsolete dashboard queries and exports and stops XLSX row generation when a browser disconnects. Chromium covered delayed reports, obsolete 401 responses, filters, paging and replacement exports. The local .NET workbook test and hosted WPF storage fixture covered cancellation between rows.

The remaining acceptance work is physical mobile import and export, native WPF accessibility, capture and driver performance, routing recovery, upgrade and rollback. Remote DHCP repair and routing reset remain disabled pending hardware recovery evidence. Keep the existing schedule. Source and dependency reviews can continue when there is a reproducible software finding.

# Report cancellation after 1.0.75

Local Chromium passed at six viewport widths and at 390 px in simulated forced colors. Delayed fixtures covered replacement, an obsolete 401, date changes, retained export across paging, and a cancelled workbook arriving before its replacement. The portable workbook test confirmed cancellation between rows while preserving the prior Unicode and XML-control cases.

# Verified 1.0.75 · docs/verified-75

[RoutePilot v1.0.75](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.75) matches main at `858f0e8fc2b68e246ee982fca06058c1568f87ac`. [Branch Windows validation](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53120989425), [main Windows validation](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53121829420) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53121829391) succeeded. Public installer size 64,097,839 bytes. SHA-256 `f99900021e3dcaa1f2b8c367f127251d451515328a9c22ccfcad65e5ec33708c` matched the published checksum and GitHub asset digest.

This release addresses DNS socket ownership, bounded helper and dashboard shutdown, monitor cancellation, and tray menu ownership. Local TrafficChecks also ran 200 simulated capture cycles, concurrent DNS disposal, and 24 DNS listener start/stop cycles with TCP and UDP port reuse.

The hosted Windows fixture passed 96 WPF checks and sampled a synthetic WPF workload for two minutes. Process handles moved from 1,157 to 1,088, GDI stayed at 79 and USER moved from 41 to 39. The installer fixture preserved eight user files and excluded driver checks and application launch.

Physical Windows and mobile tests remain pending. Remote DHCP repair and routing reset remain local operations. Real host crash diagnosis still needs logs or a dump from the affected computer.

# Linux loopback dashboard measurements

Ran the production HTTPS listener and restart fixture in a standalone .NET 8 process, with WPF-only profile and transfer types stubbed and those routes unused. Each iteration reused a port twice, attempted duplicate binds, and closed with an authenticated request in progress. Samples are process-wide and after forced garbage collection.

| Restarts | Process handles | Socket descriptors | Managed MiB | Resident MiB |
|---:|---:|---:|---:|---:|
| 12 | 197 | 1 | 3.89 | 111.04 |
| 24 | 209 | 1 | 4.38 | 123.01 |
| 36 | 209 | 1 | 4.38 | 129.35 |
| 48 | 209 | 1 | 4.36 | 129.59 |
| 60 | 209 | 1 | 4.36 | 130.46 |
| 72 | 209 | 1 | 4.36 | 131.55 |

The handle count and socket descriptors stayed flat from restart 24 through restart 72. Managed memory stayed near 4.4 MiB. Resident memory increased during warm-up and grew more slowly in the latter samples. This short loopback workload does not cover a full WPF process or Windows drivers.

# Resource shutdown review after 1.0.74

Local TrafficChecks covers eight concurrent DNS stop callers with pending TCP and UDP and 24 further start/stop cycles with port reuse. Added hosted assertions for dashboard shutdown with an in-flight authenticated request, identical close tasks, restart, and tray menu disposal.

# Verified 1.0.74 · docs/verified-74

[RoutePilot v1.0.74](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.74) matches main at `6e01eee629f5ddc1d6ad24a8436db392e3a4bc8b`. [Branch Windows validation](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53117637450), [main Windows validation](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53118762162) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53118762182) succeeded. Public installer size 64,119,760 bytes. SHA-256 `eb5bd2880683e14dd4a20b466a6012982cb93e5648ad70eff45d801268141707` matched the manifest and GitHub asset digest.

This release addresses XLSX text encoding and device-details keyboard focus. LibreOffice Calc reopened and saved a fixture with Arabic, emoji, text beginning with an equals sign, and a long numeric identifier. Workbook XML checks and hosted endpoint tests covered control characters and literal escape text.

Physical phone import and exports, Windows drivers and routing recovery, and native accessibility, upgrade and rollback remain pending. Remote DHCP repair and routing reset await safe recovery evidence. Keep the existing schedule.

# Software follow-up after 1.0.73

Local .NET workbook package checks passed for XML control characters, literal escape-like text, Arabic, emoji, line endings, long numeric IDs and inline text. Chromium passed at six widths and in forced colors at 390 px. Added the control-text case to both hosted desktop storage and web endpoint checks.

# Verified 1.0.73 · docs/verified-73

[RoutePilot v1.0.73](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.73) matches `main` at `17caaba0a9b1935ae095569f625b066831a6e7e7`. [Branch validation](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53115511545), [main validation](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53116515031) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53116515019) succeeded. The public installer size was 64,094,797 bytes. SHA-256 `da5739516ecfc52d137ed88edc2dd0e8d82897a079c26f18c2afba19ef820954` matched both the published checksum file and GitHub's asset digest.

Physical tests remain pending by request. Resume physical phone import, large exports and native Windows driver, recovery, accessibility and upgrade tests when isolated equipment is available. Keep DHCP repair and routing reset local. No new schedule.

# Software follow-up after 1.0.72

TrafficChecks passed locally. Chromium covered six viewport widths and simulated forced colors at 390 px, including report focus, quick search and detached icon queue cleanup. NuGet reported no known vulnerabilities for the app and core project, including transitive packages, against nuget.org.

# Phone import lab preparation

[Windows run 53111441315](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53111441315) passed on 44a1e15, including TrafficChecks, WPF/browser checks and the hosted installer fixture. Local forced-colors simulation also passed at 390 px.

The physical phone and Windows case is pending. [The lab checklist](Tests/Manual/MOBILE_IMPORT.md) covers both import types, both detached draft types, an older preview after a saved edit, fresh consent and permission preservation. Local Chromium passed at widths 320, 360, 390, 768, 1366 and 1920 without uncaught page errors after disabling scheduled polling in the fixture. Previously an in-flight poll tried to write to the DOM after the fixture had replaced the body with its result marker.

# Verified 1.0.72 · docs/verified-72

[Release v1.0.72](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.72), main and audit/regression-72 matched [de693dbd8ce2acb532ef32bc2e2756a5ef64e0bf](https://github.com/ahmed0elshafey0/Hotspot-Manager/commit/de693dbd8ce2acb532ef32bc2e2756a5ef64e0bf). [Branch Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52951335911), [main Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52951838047) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52951837936) passed, including the Windows checks for duplicate HTTPS binding, network review authentication and synthetic overview commands.

Downloaded Setup_1.0.72.exe measured 62,159,554 bytes. SHA-256 db5477a041a06bb8dfc59e1e75745d7df44f00fb36a5debd1c42cd80e41eef40 matched SHA256SUMS.txt and the GitHub asset digest. A post-release simulated API 403 resolved the real public 1.0.72 page, installer size and identical digest. No local installation.

# 1.0.72 automated evidence

[Drafts](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52948344649) · [Update fallback](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52948753428) · [Reports](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52949053504) · [Shutdown](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52949199633) · [Accessibility](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52949422128) · [Routing and traffic](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52949795789) · [Installer regression](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52949942494) · [Device filters and search](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52950319097) · [Host appearance](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52950577098)

- TrafficChecks passed locally. Three concurrent synthetic clients reached two quota cutoffs and one denial. Excluded 300 LAN frames. Pooled WAN download/upload measured 5.011/2.003 Mbps and 1.002/0.501 after quota. Exercised 200 capture cycles, cancellation, late callbacks, adapter retry and simulated two-hour and 36-hour time gaps.
- Simulated GitHub 403 and 429, cooldown, malformed metadata and recovery. A separate simulated API refusal resolved the official public 1.0.71 asset with the expected size and digest.
- SQLite and WPF covered a blocked record outside the newest 10,000 mixed requests. Chromium compared CSV and workbook payload order at 10,000 and 9,999 rows. Retained separate workbook and backup byte checks.
- Chromium ran at 320, 360, 390, 768, 1366 and 1920 pixels plus forced colors at 390 in Arabic and English with four themes. Hosted WPF exercised 1000×620 and 1366×768. Icon tests cancelled three active and 29 queued requests and repeated toggling.
- Hosted installer fixtures switched distinct executables from pinned afe636a to 1.0.72 and back, checked preserved files and uninstalled. Driver prerequisites and application launch were excluded. Older software did not open the migrated database.

## Needs Real Testing

Use an isolated Windows lab. Check cable loss and reconnection, sleep and hibernate, reboot and process termination with active ICS, adapter replacement, partial DHCP and reset failures and rollback. Compare Npcap and WFP handle counts and WAN rates with independent measurements under simultaneous client load. Collect a redacted crash dump if a crash recurs. Check an installed upgrade and downgrade with drivers and a disposable migrated profile. Verify physical phone uploads, large exports, keyboard focus, Narrator, Windows high contrast and touch in both directions and four themes.

# Verified 1.0.71 · docs/verified-71

[Release v1.0.71](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.71) and main matched afe636a5e8ce2146b5bae1d09a088efa8805f3b4 from audit/import-drafts-71. [Branch Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52946341994), [main Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52946915060) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52946914986) succeeded. Downloaded Setup_1.0.71.exe was 62,129,182 bytes. SHA-256 304679fcdeb49ce5e30e715d0a173a773cff2ed762a521501d87e63c7f6f0518 matched SHA256SUMS.txt and GitHub's asset digest. No local installation.

# 1.0.71 test evidence

[Windows drafts](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52944824128), [backup](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52945060781) and [report query](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52945224373) passed. Tests detach both names after preview, reject apply and new preview, return to the same editor and reject replay. HTTPS sends 16,777,217 then 16,777,216 bytes with length and chunked framing, followed by confirmation. Preview uses a fixture handler. Database restore and stale data rejection run separately. The query compares 1,002 requests in one local day, including a newer observed request and an older block. Legacy bundled clients and mini summaries retain smaller windows.

Local Windows TrafficChecks passed including 200 capture cycles, classifier cancellation, interrupted snapshot recovery and concurrent WAN budgets. CA1416 warnings apply to Windows adapter APIs. Release build of Views passed. Forced colors simulation at 390 px checked the system highlight strip, percentage geometry and visible status labels. Native assistive technology remains untested. Local headless Chromium passed 320, 360, 390, 768, 1366 and 1920 px, both directions and four themes. Fixture checks include preview focus, retry with the same selection after failure, cleared password, renewed consent and 1,002 filtered export rows. [Hosted follow-up](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52945663904) includes adapter selection loss and return, route review rejection and a lower installer version using the same payload. WPF layout targets 1000×620 and 1366×768.

## Needs Real Testing

Physical phone file picker, touch and large uploads, Narrator and Windows high contrast, cable loss and reconnect, sleep and hibernate, process crash with active ICS and driver recovery, measured WAN rates and simultaneous device enforcement, Npcap and WFP teardown, and older application binaries against upgraded data require isolated hardware or a disposable system. Obtain sanitized event logs or a crash dump to diagnose a Windows crash. No live network changes or local setup runs.

# P2 editor and workbook follow-up

Windows run 52927962656 on 0c3902e passed after 52927457892 reproduced HTTP 413 for an exact-size workbook request. The regression fixture sends valid JSON with Arabic content padded to 4,194,304 bytes and one byte above. It checks both fixed and chunked transfers, refusal above the cap, and successful workbook content immediately after each refusal.

Browser checks cover reselecting a dirty profile, declining a switch, rejecting a stale revision, protecting a membership-only change and confirming discard. Local Chromium passed at 320, 360, 390, 768, 1366 and 1920 pixels. WPF checks cover leaving and returning via both levels of tabs, ordinary usage changes, and a conflicting profile edit. No real adapter or firewall changes.

# Two-hour Windows resource study

Workflow 52899110901 on 1f5564f ran the WPF dispatcher, synthetic SQLite reads and the production capture handlers on simulated Ethernet frames. The initial attempt 52898941614 stopped at compilation due to a missing System.IO import in the shared fixture. Windows rerun succeeded after correction. The capture_soak input opts into the 145-minute job. Ordinary builds retain the short path.

- 7,200.326 seconds measured, 90,340 reads, 9,030 cycles including one warm-up, 9,030,000 frames. Every cycle checked 128,000 uploaded bytes, callback removal, one device stop and disposal and closure of its OS handle.
- The CSV in Tests/Evidence was reconstructed from the workflow log. Each completed cycle emits exactly 1,000 frames. The last frame count agrees with the independent completion log. All 120 minute samples are present plus nine post-collection checkpoints. Full collections at baseline and every fifteen minutes influence the results.
- Natural samples had median private memory of 126.03, 125.18, 124.16 and 124.20 MiB by half hour. Corresponding handle medians were 1076.5, 965.5, 963 and 964. At minutes 60 and 120 after collection, managed memory was 18.737 and 18.738 MiB. GDI remained at 77, USER ended at 38. No sustained growth appeared under this workload.
- The follow-up change at 6c0315e passed local TrafficChecks with 200 simulated restarts and exact final drain. Windows-only Ethernet platform warnings appeared on Linux. This guard and test were added after the two-hour sample. Native capture, firewall enforcement and physical adapters were outside the simulation.

# Windows and browser evidence · 1.0.68 and follow-up

- 52886160603 at 577b937. 96 WPF layout checks, HTTPS authorization, DNS draft and route conflicts, blocked file recovery, eight packaged classifier restarts with a backlog, loopback QUIC and the seven-file upgrade fixture passed. Over two minutes and 1,544 state reads, handles changed from 1,112 to 1,060, GDI remained 77 and USER changed from 39 to 37. This short run used forced collections and synthetic data. It does not establish long-term stability. Both main workflows passed.
- Chromium at 360px with the production workbook writer in a fixture. All 8,784 hourly rows from leap year 2024 matched across CSV and XLSX, including 352 browser pages. Workbook body 579,917 bytes. A simulated icon service failure kept the initial and domain. Calc round-trip data and the exact large ID test are detailed below.
- 52887739423 at 90e0549. Tests/Views/BrowserChecks.cs covers disappearance, repeated refreshes and reappearance of a selected member. Tests/Views/Program.cs checks the desktop equivalent while preserving the quota field. DeviceSyncChecks verifies 8,808 hourly entries for the inclusive boundary and rejection beyond it. WebChecks rejects 10,002 rows including headings and then accepts 10,001, preserving the last Arabic row. The cross-target build and all six local Chromium widths passed. Continue with byte-size limits, mobile devices and longer native samples.

# 1.0.68 candidate evidence

- Cross-target WPF build succeeded. BrowserChecks ran in Chromium at 320, 360, 390, 768, 1366 and 1920 pixels. Covered Arabic and English labels, hidden IDs, result, period and severity filters, removed clients, leap February and a year boundary. Disabled polling and toast callbacks before the test replaces its own document.
- Browser export with synthetic rows at 360px selected 38 of 76 events and exported both pages from page two. The workbook route used the production ReportWorkbook writer via a local fixture. Parsed CSV, XLSX and LibreOffice Calc 26.8 round trips matched all 39 rows including headings. Included Arabic, quotes, spaces, line breaks and identifier 9007199254740993. XLSX remained RTL. No formula cells. CSV imported using UTF-8 with quoted fields as text. Spreadsheet automatic conversion and physical Excel remain untested.
- Local TrafficChecks passed including 50 cancellation cycles and eight owned child shutdowns. The initial test misread PipeStream direction flags as lifetime checks. The corrected test checks both OS handles and child exit. Linux compilation reports Windows-only CA1416 adapter warnings. No adapter or driver was modified.
- Windows coverage in Tests/Views includes StorageChecks for overlap, CSV and workbook literals, WebChecks for HTTPS Int64 boundaries, DeviceTransferChecks for DNS, hotspot revision and group conflicts. Tests/NativeChecks exercises eight packaged helper restarts under queued load on the hosted runner. Check run conclusions on the matching SHA before release.
- Outstanding checks include physical phones, very large files, longer handle and memory samples, real client connectivity and Windows driver stability.

# P2 after 1.0.67

[Windows checks 52841008451](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52841008451) passed on e3cf76f. The prior lock test 52840547814 had expected IOException only. File.Move reported UnauthorizedAccessException on a deliberately locked destination. The revised test catches those two failure types around the attempted write only. It still verifies unchanged bytes, the UI value, route identity and later successful writes. 96 WPF checks passed, as did simulated traffic, role guards, profile round trip and upgrade and uninstall preservation of seven fixture files.

Manual Windows validation ran Tests/Views/ResourceChecks.cs on the desktop dispatcher with synthetic SQLite data. Forty warm-up requests and 1,503 further reads, every twentieth request a full snapshot. The sampling routine requested garbage collection at each checkpoint.

| Elapsed ms | Reads | Handles | GDI | USER | Managed bytes | Private bytes | Working set bytes |
|---:|---:|---:|---:|---:|---:|---:|---:|
| 80 | 40 | 1120 | 81 | 41 | 17806024 | 142823424 | 307490816 |
| 30167 | 416 | 1104 | 81 | 39 | 16781224 | 120344576 | 288903168 |
| 60284 | 794 | 1098 | 81 | 39 | 16700856 | 123408384 | 291188736 |
| 90330 | 1168 | 1078 | 81 | 39 | 16679520 | 117260288 | 285134848 |
| 120402 | 1543 | 1071 | 81 | 37 | 16680024 | 115372032 | 245350400 |

A separate Playwright Chromium mock at 320, 360 and 390 px in both languages used touch input to export and preview a synthetic 42-device profile, access the third page, change approval handling, confirm consent again and apply. All six trials preserved file bytes, including 9007199254740993, and cleared password fields. Full WPF apply and HTTPS authorization are tested separately. A physical mobile browser connected to an installed application remains unverified.

# 1.0.67 isolated evidence

- DeviceTransferChecks now exercises a full profile round trip, different-session rejection, replay, preserved local secrets and a desktop limit drafted after preview. Verify this additional check on the release SHA.

- Windows run 52836917440 exposed a duplicate variable in the test harness. b4a8cb0 fixed it. Run [52837123888](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52837123888) passed protected settings, HTTPS password and role checks, desktop draft conflicts, zero disable and Ethernet rejection. [52837466590](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52837466590) passed the 10,003-row rank regression. The leading domain appeared only in the three rows outside the visible page.
- Run 52838246418 passed its WPF step including public-only certificate export and health counters. Check the candidate and final run conclusions before publication. Cross-build of Tests/Views in Release passed without errors or warnings.
- Chromium passed 320, 360, 390, 768, 1366 and 1920 px. Separate mock form tests submitted 24 credential and quota edits and 36 requests to open local controls across Arabic and English. No host action occurred. BrowserChecks exercises Ctrl+K, the client restriction, stale edits and Ethernet hiding. This is not a physical phone test.
- TrafficChecks passed locally with Linux platform warnings for Windows networking APIs. A stalled local child was stopped during an idle read and a blocked write. Fifty start and cancellation cycles covered duplicate shutdown and retry cancellation. No live device or driver was required.
- Needs real testing. Check actual desktop focus, password reload and sharing, low session limits, independent device cutoff, certificate trust, upgrade and rollback from an installed payload, long-running handle and RAM samples, accessible keyboard navigation and assistive technology.

# 1.0.66 evidence

- Windows run [52777317733](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52777317733) passed the initial transfer checks. [52778644250](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52778644250) passed the WPF ordering, counter and history batch.
- 52779521236 exposed HTTP 413 for a streamed workbook. The endpoint had required Content-Length. Commit 1ebcbc5 accepts an unknown length with Kestrel enforcing the actual byte limit. [52779983295](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52779983295) passed. The normal API limit remains 16 KiB. Backup upload is limited to 16 MiB and workbook data to 4 MiB.
- [52780359260](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52780359260) passed 96 WPF views, the role and expiry checks, literal XLSX cells, raw JSON integer preservation, missing and repeated fields, one-use previews, access defaults, counter and deletion scopes. The isolated two-version Inno fixture upgraded 1.0.65 to 1.0.66, then uninstalled the test application. It preserved seven fixture files through both steps. The test uses the current payload twice, a unique task name, no driver installation and no app launch.
- [52781003876](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52781003876) exercised updated SQLite, migration, interrupted imports and calendar-month group contributions. [52781538111](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52781538111) passed the Windows application and WPF stages with the cancelled retention test. Check the final branch and main runs against the exact release SHA.
- Local .NET 8 Release Views cross-build passed with zero errors and warnings. TrafficChecks passed, including server 416 fallback, shifted range rejection, cancellation and hash mismatch. Its Linux compile reported seven CA1416 Windows API platform warnings. Native traffic was simulated. NuGet's transitive advisory scan was clean after updating Microsoft.Data.Sqlite.
- Chromium ran the embedded browser suite at 320, 360, 390, 768, 1366 and 1920 px. Arabic and English and four themes passed. Separate open-panel probes showed no horizontal overflow in either direction. Keyboard search and Enter selected the correct device. A mocked HTTPS transfer at 360 px preserved a 64-bit integer, required confirmation and cleared the password after a 409 with no retry. A filtered 1,000-row report produced 500 matches and one header.
- Browser stress probe with 40 clients, 15 warm-up refreshes and 600 simulated updates retained 40 cards and 2,356 DOM elements at every checkpoint. An unsaved speed edit remained attached. This measures DOM growth only.
- SQL comparison on 200,000 synthetic visit rows and 256 devices in memory. Seven executions per query, median elapsed time. Device filter returned the same 782 rows in 108.79 ms before and 2.08 ms after. Blocked requests returned the same newest 1,000 in 31.19 ms before and 2.83 ms after. EXPLAIN QUERY PLAN selected IX_SiteVisits_DeviceTime and IX_SiteVisits_BlockedTime respectively. Disk and Windows timing may differ.

## Needs real testing

Check a physical phone, high contrast and assistive technology, portable and installed logon tasks, upgrade from an actual old payload, cancellation of elevation, full-profile recovery on an isolated machine and sustained private LAN sessions. Measure goodput and verify Npcap, WFP, ICS, hotspot adapter churn and standby on dedicated hardware. The test suite does not certify driver stability, real throughput or uninterrupted live routing.

# 1.0.65 isolated checks

- [Final application check](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52727887440) passed at 8fcb43f, including 96 WPF cases and six preserved upgrade files. The first publication run 52728826854 then stopped before publishing. Windows refused the TCP bind for a port chosen by UDP in the loopback DNS fixture (10013). Tests/Program.cs now requests a TCP port and retries a limited number of bind conflicts. All DNS assertions remain mandatory. No production listener or port changed.

- [Collector checks](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52725643590) passed. A Sunday-to-Monday month change split 60 and 20 bytes. Carry was 40 of 100. Reset followed by 7 bytes kept 27 in the daily and weekly counters and 7 in monthly usage. The cycle beginning March 15 showed 92 before and after commit, including the 5 bytes on March 15 and excluding 900 earlier bytes. Replaying the serialized batch did not duplicate reports.
- [Session and policy checks](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52726578057) passed. HTTPS clients shared the same cookie jar, resumed without extending idle time and needed new authentication after listener restart. Tests reload serialized settings and account metadata and reject stale permissions and expired queued writes. This is a listener restart, not a Windows reboot.
- Run 52726933280 exposed a variable name collision in WebChecks. Commit 09a0a1d corrected it. [Combined Windows checks](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52727349511) passed the traffic, build and WPF stages at 811214c, including role restrictions, reset replay protection, preserved device settings and preference synchronization. Local Chromium returned BROWSER_OK at 320, 360, 390, 768, 1366 and 1920. The Windows-targeted Views build reported zero warnings and errors.
- TrafficChecks ran on .NET 8. Simulated simultaneous 5/2 Mbps across three clients admitted 5.011/2.003, then 1.002/0.501 after quota. Separate caps with one lower individual limit admitted 10.425/4.110 then 2.405/1.102 in aggregate. Parallel burst contention, idle recovery, same-rate refresh, LAN scope, IPv6 ownership, private DNS destinations, QUIC framing, TLS fixtures and weekend rules passed. Existing Windows-only Ethernet API warnings appear in the portable build.
- A warmed in-memory PendingTraffic loop summed one million 1500-byte entries into 750 million bytes per direction in 123 ms in this workspace. It excludes the network stack, locking, disk, UI and drivers. The 4b66388 regression also checks both directions of an interval split across hours with no duplicate charges.

Needs real testing on isolated Windows hardware. Compare sustained WAN rates and LAN exclusions with Npcap and WFP, a real multi-device transfer, sleep and reboot, clock changes, DNS over encrypted transports, shared CDNs, physical adapter discovery, installer elevation, and notification delivery. No user network settings were changed. The upgrade fixture uses two installer version labels with the current payload and excludes driver setup and automatic launch.

# 1.0.64 Windows tables, discovery and session accounting

[Windows run 52720951551](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52720951551) passed. Local TrafficChecks and the Windows cross-build also passed.

- Initial run 52720347750 found a grouped Overview table underfilling a 731-unit viewport. After the layout change, 96 WPF view checks passed across four themes, English and Arabic, at 1000 and 1366 window widths. The suite validates alignment for 83 columns across 12 main tables and checks occupied width on visible grids. At 1000, NOT CONNECTED and 50 GB / Monthly each rendered on one line at approximately 11.19 and 11.78 device-independent units. The separate Members grid uses the same sizing code. Manual divider dragging and every possible DPI are not covered.
- A replacement dataset retained ascending and descending arrows and ordering for three refreshes in each direction. The IPv4 fixture included multiple local addresses, a second interface, a local address and an invalid neighbor. A real adapter was not probed.
- A synthetic reconnect followed by database replay and a failed transaction produced two sessions of 50 bytes each and 100 bytes of usage for the client.

# 1.0.63 meter recovery

- Local .NET 8 TrafficChecks passed, including an exception before publishing quota, a blocked second file move, restart after the first move, repeat recovery after a reset, and group cycle history across February 29 and March 31. Portable build emits existing Windows-only network API warnings. The Windows-targeted Views build completed with zero warnings and errors.
- [Windows checks](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52706433616) exercised SQLite under a temporary folder. Two device rows survived database reopen and a serialized replay with totals of 50 and 15 bytes. A trigger aborted the second row of a new batch. The first row stayed at 50. Retrying the new batch twice gave 100. This tests receipt rollback and duplicate suppression.
- Synthetic checks do not simulate a power cut, a disk controller failure, or a real routing session. No claim of complete desktop and web parity.

# 1.0.62 device grouping and quota text

Local .NET 8 Windows cross-build passed with zero warnings and errors. Local Chromium passed the dashboard harness over loopback at 390 and 1366 px. Direct local file navigation was unavailable. Windows regression coverage includes actual group header clicks, persistence after reload, sorting within groups, filtered web rows, renaming and contrasting quota labels. Inspected the synthetic Windows image of both production templates, including a shared quota at 42% crossing through the text. See [Windows run](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52689987770).

# 1.0.61 quota follow-up

[Windows checks at 54d2142](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52686640088) passed before the version change, including WPF, six browser widths, device sync and upgrade. Reviewed the synthetic quota-preview.png generated from both production WPF templates. Individual, shared and unlimited rows have visible tracks and centered captions. The 1.0.61 local cross-build of Tests/Views passed with zero errors and warnings. No live user data or local installer used.

# 1.0.60 validation

- The [initial Windows run](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52679196752) rejected the old table test after the centered label moved inside a contrast border. Commit 3315d1a checks the new structure and keeps the alignment and fill assertions.
- [Windows run for fd7664a](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52679928519) passed TrafficChecks, application build and the Views step. Coverage includes credential protection, role checks, HTTP 409, WPF layout, clock boundaries, quota warning jumps, browser controls, database recovery, live dashboard writes through the dispatcher and preserved monthly usage after session reset.
- After 3ba783c and 3de1966 the local script syntax and Chromium checks passed at 320, 360, 390, 768, 1366 and 1920 px. The fixtures exercise Arabic and English, all four themes, quota bands, live group rows, stale drafts, removals and open details.
- Synthetic Chromium check on this host, 100 simulated clients and 30 full changes of displayed speeds per width, with a forced layout read. No card replacements, lost focus, lost draft or scroll movement. Median update was 26.3 ms at 390 px and 18.2 ms at 1366 px. These exclude network latency.
- [Windows verification at dd50401](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52680492166) passed, including preservation of six files. An additional intercepted request check then caught an empty refresh after a rejected edit. The initial publish job was cancelled before release. After the fix, the browser sent one write, one state read and no retry. The draft survived and the conflict appeared immediately. Local checks passed at all six widths.
- For the exact release commit check [branch runs](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions?query=branch%3Aaudit%2Fdevice-sync-60) and [main workflows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions?query=branch%3Amain). The upgrade fixture uses the production installer directives with version labels 1.0.59 and 1.0.60 and preserved test JSON. Prerequisite installation and launch actions are excluded.
- Needs real testing on isolated Windows equipment. Verify hotspot first setup, client forwarding, WAN throughput during simultaneous LAN transfers, real-device reconnects, suspended browser tabs, reboot and recovery after sudden power loss.

# 1.0.59 validation

[Windows verification for fb3a839](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52671555304) passed. Local cross-build of Tests/Views had zero errors and warnings. Node syntax check passed.

- Simulated late adapters, retry cancellation, gateway reload and preservation, link loss on either side, same-name replacement and ICS repair guards passed. A pending restore is distinct from a stopped route. Cancelling retains the global preference.
- DHCP response policy for new and returning clients passed. Windows filter registration and cleanup passed on the isolated runner with an unused interface.
- WPF, restricted dashboard actions and browser status tests passed at 320, 360, 390, 768, 1366 and 1920 pixels. GitHub Actions also passed standalone publication, installer compilation and upgrade checks.
- Still needed on disposable hardware: DHCP lease on first start after reboot, cable removal and return, real forwarding, active client rules and browser controls during network changes. Recheck the main release digest after publication.

# 1.0.58 validation

Both checks on v1.0.57 main succeeded. The published installer digest matched SHA256SUMS.txt.

- Portable TrafficChecks passed. Added damaged, missing, stale temporary and backup files, and explicit empty decisions. Existing Windows API platform warnings apply on Linux.
- Final .NET 8 Release cross-build of Tests/Views passed with no errors or warnings.
- [Initial Windows run](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52665400389) passed on 585aa47.
- [Final Windows run](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52665557163) passed on ef54460 including traffic checks, SQLite, WPF, HTTPS, browser checks at 320, 360, 390, 768, 1366 and 1920 pixels, standalone publish and upgrade validation.
- Temporary storage tests reopen after simulated failure at five points from before writing through the final approval update. They check original file bytes, missing quota files, repeated recovery, unrelated journal rejection, committed revocation and isolation of device-only imports from local settings. Browser checks verify the access warning appears and clears.
- Remaining tests include physical power loss, locked storage on Windows, two real clients, adapter changes and DHCP. Full remote import is still missing. Confirm both main workflows and published checksum after integration.

# 1.0.57 validation

The baseline release v1.0.56 was published and its installer digest matched the release checksum. The following checks target the access and session changes.

| Check | Result | Scope |
|---|---|---|
| Portable TrafficChecks | Passed | Includes access-file write failure and failed deletion transaction. Platform-specific warnings on Linux. |
| Release build of Tests/Views | Passed | .NET 8 cross-build, zero warnings or errors. |
| Dashboard script syntax | Passed | Node syntax check only. |
| [Windows on 72bba45](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52617907167) | Passed | First password and dispatch changes. |
| [Windows on 43a6d6e](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52619360155) | Passed | Traffic checks, application, WPF, browser widths 320, 360, 390, 768, 1366 and 1920, HTTPS session policy, invalidation, access roles, dispatch expiry, packaging and upgrade. |

## Still needed

1. In a test installation, upgrade with an old default and separately with a custom login. Confirm local password replacement and retained custom login.
2. Use two independent clients. Change the policy while a desktop draft exists, verify conflict handling, then save with no pending draft. Confirm sign-out everywhere and compare the saved values on restart.
3. Confirm remembered sessions, browser reopen, explicit logout, real idle times and administrator access on physical mobile and desktop browsers.
4. Exercise controlled power loss between database and file updates in a disposable environment. No real customer network, traffic or data was used.
5. Verify release workflows and compare the installer digest against SHA256SUMS.txt on the main commit.
