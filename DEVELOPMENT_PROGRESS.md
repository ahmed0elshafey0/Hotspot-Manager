# Verified 1.0.77 · docs/verified-77

[RoutePilot v1.0.77](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.77) matches main at `716d1b784c3194d8228dbab7397870d16d55aaf5`. [Windows branch checks](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53161135646), [main checks](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53162202447) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53162202448) succeeded. The downloaded installer measured 64,106,276 bytes. SHA-256 `e0c01b9378e491cdfdde86aab9cc0c5fb5b36414af7c74a0bd534291ad94a7ec` matched the checksum file and GitHub asset digest.

Windows and local PowerShell fixtures simulated 13 SharedAccess paths without contacting SCM or ICS. A malformed DHCP response reproduced a false ACK on the previous parser. Regression checks now reject duplicate, truncated and unterminated options while accepting padded Offer, ACK and NAK. The browser fixture covered review, cancellation, confirmation, busy state and Ethernet exclusion at six widths plus forced colors. Hosted checks cover session permissions, route changes and queued DNS cancellation. Local traffic tests include 200 simulated capture cycles and 24 DNS listener restarts.

Pending acceptance includes physical lease acquisition, Windows service recovery and reconnect, mobile import/export, native WPF accessibility, capture and driver performance, routing recovery, upgrade and rollback. Remote routing reset remains unavailable. Do not infer lease or WAN access from service state.

# Verified 1.0.76 · docs/verified-76

[RoutePilot v1.0.76](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.76) matches main at `27fdc8af1a06b4fb96f445e61cd0c61ff22623c9`. [Windows branch checks](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53123162210), [main checks](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53158806601) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53158806610) succeeded. The downloaded installer measured 64,092,134 bytes. SHA-256 `e0f0b105707e6a5d3565f3f8b58d09b49b5e77a19f3bd57535d2f214c0a6c584` matched the checksum file and GitHub asset digest.

This release cancels obsolete dashboard queries and exports and stops XLSX row generation when a browser disconnects. Chromium covered delayed reports, obsolete 401 responses, filters, paging and replacement exports. The local .NET workbook test and hosted WPF storage fixture covered cancellation between rows.

The remaining acceptance work is physical mobile import and export, native WPF accessibility, capture and driver performance, routing recovery, upgrade and rollback. Remote DHCP repair and routing reset remain disabled pending hardware recovery evidence. Keep the existing schedule. Source and dependency reviews can continue when there is a reproducible software finding.

# Report cancellation after 1.0.75

Reviewed report request lifetime and Excel export. Added cancellation on replacement, filter changes and logout. Late results do not overwrite the active request or download an obsolete workbook. Paging through unchanged results keeps the workbook request. Added cancellation checks to server-side workbook validation and generation.

# Verified 1.0.75 · docs/verified-75

[RoutePilot v1.0.75](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.75) matches main at `858f0e8fc2b68e246ee982fca06058c1568f87ac`. [Branch Windows validation](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53120989425), [main Windows validation](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53121829420) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53121829391) succeeded. Public installer size 64,097,839 bytes. SHA-256 `f99900021e3dcaa1f2b8c367f127251d451515328a9c22ccfcad65e5ec33708c` matched the published checksum and GitHub asset digest.

This release addresses DNS socket ownership, bounded helper and dashboard shutdown, monitor cancellation, and tray menu ownership. Local TrafficChecks also ran 200 simulated capture cycles, concurrent DNS disposal, and 24 DNS listener start/stop cycles with TCP and UDP port reuse.

The hosted Windows fixture passed 96 WPF checks and sampled a synthetic WPF workload for two minutes. Process handles moved from 1,157 to 1,088, GDI stayed at 79 and USER moved from 41 to 39. The installer fixture preserved eight user files and excluded driver checks and application launch.

Physical Windows and mobile tests remain pending. Remote DHCP repair and routing reset remain local operations. Real host crash diagnosis still needs logs or a dump from the affected computer.

# Resource shutdown review after 1.0.74

Reviewed capture helpers, DNS socket ownership, dashboard lifetime, the monitor window and the notification-area menu. DNS shares a shutdown task, TCP handlers retain capacity through disposal, and capture gives both helpers a bounded drain. Dashboard shutdown invalidates sessions before giving in-flight requests a short drain window. Monitor close cancels probes and exit releases the tray menu.

# Verified 1.0.74 · docs/verified-74

[RoutePilot v1.0.74](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.74) matches main at `6e01eee629f5ddc1d6ad24a8436db392e3a4bc8b`. [Branch Windows validation](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53117637450), [main Windows validation](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53118762162) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53118762182) succeeded. Public installer size 64,119,760 bytes. SHA-256 `eb5bd2880683e14dd4a20b466a6012982cb93e5648ad70eff45d801268141707` matched the manifest and GitHub asset digest.

This release addresses XLSX text encoding and device-details keyboard focus. LibreOffice Calc reopened and saved a fixture with Arabic, emoji, text beginning with an equals sign, and a long numeric identifier. Workbook XML checks and hosted endpoint tests covered control characters and literal escape text.

Physical phone import and exports, Windows drivers and routing recovery, and native accessibility, upgrade and rollback remain pending. Remote DHCP repair and routing reset await safe recovery evidence. Keep the existing schedule.

# Software follow-up after 1.0.73

Prepared the 1.0.74 software follow-up from docs/verified-73. It fixes SpreadsheetML text encoding in the common workbook writer and keyboard focus when entering and leaving device details.

# Verified 1.0.73 · docs/verified-73

[RoutePilot v1.0.73](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.73) matches `main` at `17caaba0a9b1935ae095569f625b066831a6e7e7`. [Branch validation](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53115511545), [main validation](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53116515031) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53116515019) succeeded. The public installer size was 64,094,797 bytes. SHA-256 `da5739516ecfc52d137ed88edc2dd0e8d82897a079c26f18c2afba19ef820954` matched both the published checksum file and GitHub's asset digest.

Physical tests remain pending by request. Resume physical phone import, large exports and native Windows driver, recovery, accessibility and upgrade tests when isolated equipment is available. Keep DHCP repair and routing reset local. No new schedule.

# Software follow-up after 1.0.72

From docs/verified-72 and the physical test preparation branch, fixed report pagination focus and labels, settings search focus, and detached icon queue entries. Prepared 1.0.73 for hosted Windows validation.

# Phone import physical validation

[Windows run 53111441315](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/53111441315) passed on 44a1e15, including TrafficChecks, WPF/browser checks and the hosted installer fixture. Local forced-colors simulation also passed at 390 px.

Prepared [the phone import lab checklist](Tests/Manual/MOBILE_IMPORT.md) from docs/verified-72 on audit/physical-lab-72. Re-verified Setup_1.0.72.exe (62,159,554 bytes) against the manifest and GitHub asset digest. SHA-256 db5477a041a06bb8dfc59e1e75745d7df44f00fb36a5debd1c42cd80e41eef40. First open test still requires a physical phone and isolated Windows host. No version bump or release for these docs and fixture edits.

# Verified 1.0.72 · docs/verified-72

[Release v1.0.72](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.72), main and audit/regression-72 matched [de693dbd8ce2acb532ef32bc2e2756a5ef64e0bf](https://github.com/ahmed0elshafey0/Hotspot-Manager/commit/de693dbd8ce2acb532ef32bc2e2756a5ef64e0bf). [Branch Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52951335911), [main Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52951838047) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52951837936) passed, including the Windows checks for duplicate HTTPS binding, network review authentication and synthetic overview commands.

Downloaded Setup_1.0.72.exe measured 62,159,554 bytes. SHA-256 db5477a041a06bb8dfc59e1e75745d7df44f00fb36a5debd1c42cd80e41eef40 matched SHA256SUMS.txt and the GitHub asset digest. A post-release simulated API 403 resolved the real public 1.0.72 page, installer size and identical digest. No local installation.

# 1.0.72 · audit/regression-72

[Drafts](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52948344649) · [Update fallback](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52948753428) · [Reports](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52949053504) · [Shutdown](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52949199633) · [Accessibility](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52949422128) · [Routing and traffic](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52949795789) · [Installer regression](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52949942494) · [Device filters and search](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52950319097) · [Host appearance](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52950577098)

The browser now checks group and speed drafts across file selection, preview and apply. Blocked requests use their own query before the row cap. Update checks can use verified public metadata during GitHub throttling. Shutdown cancels icon and updater work. Local network confirmations validate adapter identity and current state. Added bilingual labels, keyboard navigation, status filters, broader Ctrl+K search and separate administrator controls for host appearance. The historical checklist retains 17 closed items and five pending live acceptance.

# Verified 1.0.71 · docs/verified-71

[Release v1.0.71](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.71) and main matched afe636a5e8ce2146b5bae1d09a088efa8805f3b4 from audit/import-drafts-71. [Branch Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52946341994), [main Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52946915060) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52946914986) succeeded. Downloaded Setup_1.0.71.exe was 62,129,182 bytes. SHA-256 304679fcdeb49ce5e30e715d0a173a773cff2ed762a521501d87e63c7f6f0518 matched SHA256SUMS.txt and GitHub's asset digest. No local installation.

# Development on audit/import-drafts-71

Base v1.0.70 at 0d934b6dda6a66549bac4ca94cc46b6c1cb49439 passed [Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52929551595) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52929551559). No later release was present when work began.

[Detached drafts](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52944824128) passed on f8e76d9, [backup boundaries](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52945060781) on 41c0e4f and [report windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52945224373) on ddbab9b. [Recovery and route checks](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52945663904) cover ebe6a65. The final run also compared filtered WPF grid and export rows against the web response and exercised forced colors.

First open P2 task is physical mobile recovery with a dirty Windows editor and an isolated host. Follow with busy report periods on a phone and native driver shutdown. Keep remote repair and reset disabled. No new schedule. Counts remain 17 of 22 and 73 partial, 2 missing, 2 local limitations of 77.

# P2 · 1.0.70 group editor and workbook review

Stable 1.0.69 at e9120212ef6fa7c2ba3332a5a6845886424f02d2 passed Windows runs 52926652427 and 52927414291 and publish run 52927414182. The tag matched main. Public Setup_1.0.69.exe was 62,123,673 bytes. SHA-256 eed06cc696dbefad96946dc38b62ad63a3e62f085ff279b806fd632321b7e3e1 matched the manifest and GitHub asset digest.

The two-hour capture evidence is in Tests/Evidence/capture-52899110901.csv from run 52899110901. Reuse that evidence for the isolated workload. Review native Npcap stop latency and resource use on a dedicated test machine before drawing driver conclusions.

Windows run 52927962656 on 0c3902e covers the follow-up desktop and browser drafts and the workbook byte limit. Check audit/policy-navigation-70, main, tag, both workflows and the public installer digest for 1.0.70 before resuming. Do not republish an existing release.

Continue P2 by comparing report detail windows on desktop and web, reviewing pending profile imports while a desktop draft is detached and checking mobile recovery. Remote DHCP and reset remain local handoffs until rollback and current route checks are verified. Then complete source and dependency review, accessibility and final regression. No live network changes, driver changes or local installer builds.

# 1.0.69 · Windows resource and capture review

Based on verified 1.0.68 at 577b937. Includes the group selection and report boundary work at 90e0549. User moved long-run capture and handle checks to the top of P2. On audit/capture-soak-69, 08e9804 serialized capture and added test fixtures. Manual two-hour job 52899110901 passed at 1f5564f. Follow-up 6c0315e moves the duplicate preparation guard ahead of mode changes and adds the in-flight quota test. See TEST_REPORT.md and the logged readings in Tests/Evidence/capture-52899110901.csv. Confirm the final version SHA, both main jobs and the public digest before considering publication verified.

# P2 · Verified release and group member follow-up

Stable v1.0.68 matched main and 577b93735e3798bf74df254f624d89408ad2838c. Manual Windows 52886160603, main Windows 52887429207 and publish 52887429333 succeeded. Downloaded Setup_1.0.68.exe (64,098,328 bytes). Its SHA-256 b6c3db8b6338954be77132d5b606d356b5ea5af21540e5cf4f98c4ddeb7550c1 matched SHA256SUMS.txt and the asset digest.

Development on audit/group-members-69 through 90e0549 passed Windows run 52887739423. This is a follow-up batch. It still has the 1.0.68 project number and is not in the published installer. Do not use the branch artifact as an update. Advance the project, scripts, manifest, notes and installer version together for the next stable batch.

Web and desktop now keep a selected device visible if missing during refresh, disable save and support explicit removal or recovery. The full supported hourly range includes empty hours on the last legal day. The authenticated workbook test checks the upper row boundary. See TEST_REPORT.md for evidence and limitations. 17 of 22 top-level tasks complete. Five remain open.

# P2 · 1.0.68

Base 24ca101 and v1.0.67 matched the downloaded installer and the GitHub checksum. On audit/resources-68, 7020e4d adds report calendar presets, scoped searches, precise export values, session overlap and profile conflict checks. 0c84bac adds bounded child exit and pipe cleanup with packaged restart tests. This candidate includes the rollback and resource checks through c791031. Local synthetic tests and spreadsheet results are in TEST_REPORT.md. Check the hosted conclusions and tag against the actual final commit before treating this candidate as published. The original 17 of 22 work items remain closed. The five open items include broader acceptance criteria.

# P2 resource and rollback checks

Stable v1.0.67 and main matched 24ca101b2d50b1afb70b55464e1b67e7ad34d85c. Branch 52839012509, Windows 52840340287 and publish 52840340009 succeeded. Independently downloaded Setup_1.0.67.exe (64,077,768 bytes) matched the SHA256SUMS file and GitHub digest 92439433f6ddb43d8f121120135bd4ffbd27c15ed703a22a54b11f4c4c479230.

Next branch audit/resources-68. ff04df9 added Windows rollback and refresh checks. e3cf76f fixed the expected sharing error on Windows. Hosted run 52841008451 passed. Full profile round trip and permission preservation passed on the desktop dispatcher. Mock mobile browser checks preserved raw bytes and required consent again after approval changes. No live network changes or new distribution in this follow-up. Backlog 17/22 complete. See TEST_REPORT.md for sample data, SESSION_STATE.md for next steps.

# RoutePilot 1.0.67 work

Verified v1.0.66 at 7c2a047. Main build 52836138723 and publication 52836138686 succeeded. Public Setup_1.0.66.exe had 64,095,108 bytes. Its SHA-256 289ee15330596ab26d739e03a3a50e63e4db2526d5c3843e84ec53fde5732eec matched the asset digest and manifest. Site requests opened newest first in the same-second WPF regression.

On audit/hotspot-67 the release candidate is 5218340. An additional review found a profile could overwrite an unsaved hotspot limit. Reject the conflicting preview or apply and omit the local gateway from web exports. The implementation commits are listed in AUDIT_REPORT.md. The first Windows fixture had a local variable conflict fixed in b4a8cb0. The corrected Windows build and ranking checks passed. Verify both workflows against the final SHA before declaring the next release published.

17 of 22 tasks closed (77.3%). Five remain open. Web coverage is 73 partial, two missing and two local constraints. See WEB_FEATURE_PARITY.md for the stricter evidence measure. No network settings changed in tests.

# RoutePilot 1.0.66

17 of 22 audit tasks closed (77.3%). Five remain open. WEB_FEATURE_PARITY.md tracks 69 partial, six missing and two native-only operations across 77 desktop features. No full equivalence is claimed.

- Device transfers a9085a8 and 9b0d5d3. MainWindow.DeviceBackup, DeviceTransfers and Maintenance share Windows and dashboard validation and journal recovery. Backup access changes require explicit opt-in on the web. A previous session's allowance cannot carry into a different session. 688e631 updates matching full-month contributions and the open desktop editor.
- Host settings 8d45b05. MainWindow.Preferences, Session and Web synchronize tray behavior, startup registration, restore preferences and automatic downloads. Downloading does not authorize installation.
- Report order 23fa3d3. Manual refresh or opening Site requests selects descending UTC time and descending row ID. Automatic refresh preserves an intentional manual sort. Status is independent.
- Reviewed maintenance bd262ef, aa4a095 and 371e7f6. Administrator confirmation is bound to one session for five minutes. Counter resets are independent. Scoped history deletes preserve later arrivals. Interrupted retention cleanup restores the prior preference. Desktop removal and dashboard removal use the same implementation.
- Reports d675188 and 1ebcbc5. Return only requested data, export filtered rows using ReportWorkbook, and accept streamed input within per-route size limits. See the 413 regression in TEST_REPORT.md.
- Storage 76634b9 and 7761d16. Add indexed queries, clean receipt-matched import debris and update the SQLite runtime. Updater 88899e8 and aa36fd2. Remote download controls, local final confirmation, synthetic range faults and hosted uninstall.
- Version 6b14cdc and dependency notices e885883. The version is 1.0.66. Verify the latest main and both workflows before release sign-off. See SESSION_STATE.md for next actions and AUDIT_REPORT.md for design and security tradeoffs.

# RoutePilot 1.0.65

Started from the newer published v1.0.64. Windows checks for the collector passed in run 52725643590. Windows traffic, build and WPF stages passed in run 52727349511 on 811214c. The follow-up 4b66388 keeps both directions of a split interval in the speed readout and passed portable checks. Require final branch CI before integration.

- P1 accounting 0325727. PendingTraffic, the L2 monitor, TrafficEngine, MainWindow, group reconciliation and DatabaseService retain the capture date through quota checkpoint and SQLite replay.
- P1 bandwidth eeec52b. Shared and individual policy paths use DeviceGroup.Limits. DuplexChecks covers simultaneous demand, contention, fallback, refreshed limits and idle recovery.
- P1 filters b8bcefe. Website caches, resolution and WFP targets exclude local destinations. RuleChecks exercises address ownership, weekend boundaries and QUIC framing.
- P1 dashboard bb430b7. Dispatcher checks and account revisions prevent expired or stale writes. Login metadata leaves pending edits valid.
- P2 group and setting controls 3521c5d and 811214c. Shared editor operations, current-cycle extras, admin-only reset and deletion, Windows notification preferences and explicit icon download consent. Regression coverage includes authorization and stale requests.

14 of 22 audit tasks closed (63.6%). Eight remain open, including the broader P2 parity task. The matrix has 77 desktop operations, 53 partial web implementations, 22 missing, 2 native limitations, 0 confirmed broken and 0 fully verified. Test evidence is partial for 40 rows and missing for 37.

Continue P2 device and settings parity. Start with protected device export and an import preview. Revalidate administrator access, device revisions, stopped sharing, and rollback before permitting writes. Then address remaining settings, report scope and exports, retention and migration, updater lifecycle, stability, accessibility and feasibility in TASK_BACKLOG order.

# RoutePilot 1.0.64

Windows tables use measured viewport proportions, adaptive text and single-line device status and quota values. Legacy pixel sizes are converted to weights. Refreshes preserve the current sort and arrows. Leaving the view resets user sorting. Device discovery reads IPv4 rows for the selected interface directly. Reports and connection totals use a single SQLite transaction keyed to the session active at sampling time.

# RoutePilot 1.0.63

1f13dca publishes traffic and quota snapshots as a pair and replays the pending usage report through a SQLite receipt before monthly and group reconciliation. Device removal, import and manual history deletion flush the pending report first. c782bdf updates the patch version. This changes persistence shared by both interfaces. No routing or approval change.

# RoutePilot 1.0.62

0f68077 groups devices using DeviceRow.IsUnknown, remembers visibility across both desktop tables and independently per web browser, and draws two-tone quota captions. 3eb612e prepares the version and notes. Grouping changes presentation only. Access, quotas, reporting and the device picker are unchanged.

# RoutePilot 1.0.61

Quota-only follow-up to v1.0.60. f940b23 keeps meters visible and shares editor defaults across desktop and web. 54d2142 adds regression checks and a synthetic Windows preview. 858b7e0 updates the version and release notes. No automatic quota, counter reset or permission changes.

# RoutePilot 1.0.60

Baseline v1.0.59 (98513b7). [Session](SESSION_STATE.md) · [Backlog](TASK_BACKLOG.md) · [Verification](TEST_REPORT.md) · [Audit](AUDIT_REPORT.md) · [Matrix](WEB_FEATURE_PARITY.md)

| Commit | Changes |
|---|---|
| e5b35ec, 2f3cea8, 18d81b5 | P1. Dashboard device snapshots, revision guards, desktop draft preservation, live details, removal, conflict and role tests. |
| 655cf96, 3315d1a | Centered quota bars in desktop devices and groups. Matching browser bars and threshold checks in 2f3cea8. |
| 659822c | P0. Removed prefilled Wi-Fi credentials from initial and reset selections. Protected custom passwords survive reload. |
| 4c5f7d2 | P1. Exact warning boundaries and persistence. Reject quotas below one byte. |
| ef0d0ee | Explicit state refresh on HTTP 409. Added a browser test with two conflicting edits. |
| 3ba783c, 3de1966 | Shared legacy quota units and stable group member rows during refresh. |
| 029b079, fd7664a | Version files, upgrade fixture, README and bilingual release notes. |

10 of 22 tasks complete (45.5%). The extra task is the discovered Wi-Fi credential issue. No row has full web parity. See the matrix for evidence and unresolved tests. Next P1 is interrupted accounting writes and reconciliation around calendar and group renewals. Confirm remote status before changing main or publishing.

# RoutePilot 1.0.59

Baseline 03ca8ca. [Session](SESSION_STATE.md) · [Backlog](TASK_BACKLOG.md) · [Evidence](TEST_REPORT.md) · [Audit](AUDIT_REPORT.md) · [Web coverage](WEB_FEATURE_PARITY.md)

| Commit | Changed areas |
|---|---|
| b48db68 | MainWindow session, routing and dashboard state, InternetConnectionSharingService, UiLanguage, LanDashboard, Web/dashboard.html and Windows regressions. Visible retry, cancellation, link detection and route confirmation. |
| fb3a839 | Build and installer versions, README and release notes. |

8 of 21 backlog items complete (38.1%). The network item covers simulation and isolated runner checks. Physical verification remains open. Of 77 operations, 48 have partial dashboard support, 27 are missing and 2 require local Windows access. 23 have partial evidence, 54 have no test evidence and none meet every parity criterion. No confirmed broken row.

# RoutePilot 1.0.58

Baseline 88af9cf. See [session](SESSION_STATE.md), [backlog](TASK_BACKLOG.md), [test evidence](TEST_REPORT.md), [audit](AUDIT_REPORT.md) and [desktop and web matrix](WEB_FEATURE_PARITY.md).

| Commit | Changed areas |
|---|---|
| 1bcb4c4 | Engine/TrafficEngine.cs and Tests/Program.cs distinguish missing independent access, invalid lists, empty lists and legacy upgrades. |
| 09fa79a | App.xaml.cs, MainWindow.DeviceBackup, DatabaseService and DeviceImportJournal protect interrupted imports. MainWindow, MainWindow.Web and Web/dashboard.html share approval failure status. StorageChecks and BrowserChecks exercise both. |
| 585aa47 | Version metadata, scripts, installer definition, README and bilingual release notes. |
| ef54460 | MainWindow.Maintenance, device restore, journal and storage checks cover profile settings and device-only isolation. |

7 of 21 backlog items complete (33.3%). 77 operations, 47 partial, 28 missing and two local limitations. 20 rows have partial test evidence and 57 have no test evidence. No confirmed broken row. No row meets every end-to-end verification criterion yet. Import controls remain desktop only.

# RoutePilot 1.0.57

Starting point bb05f75. See [checkpoint](SESSION_STATE.md), [test evidence](TEST_REPORT.md), [audit](AUDIT_REPORT.md), [web matrix](WEB_FEATURE_PARITY.md) and [backlog](TASK_BACKLOG.md).

| Commit | Work and changed areas |
|---|---|
| 72bba45 | First password and session checks in MainWindow.Web, LanDashboard, DashboardAccounts, localization, Web/dashboard.html and WebChecks |
| 3c1e564 | Review filter, quota display and switch refresh in MainWindow, DatabaseService, Web/dashboard.html and BrowserChecks. Version metadata, scripts and release notes |
| 13e8ecd | Device deletion safeguards in Engine/TrafficEngine.cs and failure injection in Tests/Program.cs |
| 43a6d6e | Admin session policy, desktop persistence and web form in MainWindow.Web.cs, LanDashboard.cs, dashboard.html, WebChecks and BrowserChecks |

6 of 21 current work items complete (28.6%). This counts backlog items, not time or product completeness. 77 desktop operations identified. Web status is 47 partial, 28 missing and 2 local limitations. No operation yet meets every end-to-end verification criterion. 60 untested and 17 partially tested across these rows. No confirmed broken row in this inventory. The first pass is incomplete.

# RoutePilot 1.0.56 · main

Access decisions live in engine-traffic-state.json.access.json alongside the traffic file. An empty allowlist is valid. Discovery does not write approvals. Desktop and web decisions log the same events. Historical decisions are for manual review only. See [release notes](ReleaseNotes/1.0.56.md).

# RoutePilot 1.0.55 · fix/ics-notification

Base 9c592f4 (1.0.54). Handle EVENT_E_ALL_SUBSCRIBERS_FAILED on ICS writes with readback, bounded retry and verified shutdown. Offer guarded desktop repair after repeat failure. Synthetic checks cover delayed changes, failure before and after commit, conflicts, rollback and repair guards. No live ICS or service changes in testing. See ReleaseNotes/1.0.55.md.

# RoutePilot 1.0.54 · fix/partial-ics

Base 550ef78 (1.0.53). Complete a missing Ethernet ICS role only on the selected pair, recheck before each change and wait for confirmation. Simulated Windows checks cover both partial states, foreign shares, delayed completion and rollback. No live sharing test. See ReleaseNotes/1.0.54.md.

# RoutePilot 1.0.53 · fix/monthly-recovery

Base 035a00e (1.0.52). Correct missing summary after migration and device import, recover available monthly WAN for offline devices and display usage for devices without quotas. Test retained report boundaries, reset protection and repeated imports on Windows. See ReleaseNotes/1.0.53.md.

# RoutePilot 1.0.52 · fix/stability-audit

Reviewed v1.0.51 (0d7772f). Separate Windows diagnostic run 52582683044 used full .NET analyzers. Regressions cover capture loss, 100,000 visit keys, queue limits, shutdown and state corruption. Windows verification required on the release head. No physical driver or sharing tests. See ReleaseNotes/1.0.52.md.

# RoutePilot 1.0.51 · main

Release of 8327436 on top of v1.0.50. See [release notes](ReleaseNotes/1.0.51.md) for table tools, schedule controls, scrolling and visual changes.

# RoutePilot 1.0.50 · feature/reliable-resume

Windows run 52543360606 passed synthetic network checks, browser tests, WPF and upgrade. Follow-up changes retain the last successful adapter pair across shutdown. Update cards use collapsible release notes. Local icons and domain initials cover the screenshot hosts. WPF checks include the red back arrow, inline schedule guidance and centered history retention value. Verify the final head again before publishing.

Base 0797f10 (1.0.49 published and verified). Changes cover the member table, equivalent usage units, click-to-search device pickers, WAN pacing and restoration of the last successful route. Test with synthetic delays, TCP frames, WPF, web and an installer upgrade fixture from 1.0.49. No physical network changes. Only promote an exact successful Windows head. See ReleaseNotes/1.0.50.md.

# RoutePilot · 1.0.49 · feature/wan-group-limits

Base 6957077 (v1.0.48). Synthetic Windows checks on e3669f6 passed traffic, WFP on unused interface, desktop and browser tests in run 52533128761. Local browser checks at 320–1920 px passed. Final changes include exit overlay and async ICS shutdown, per-period summary recovery, member picker tests, separate WAN caps and LAN monitoring. See ReleaseNotes/1.0.49.md. Run 52533856423 caught a dispatcher affinity error during the new Exit check. Explicitly enter the dispatcher before shutdown. Simulated clock jumps now exercise time recovery without changing the host clock. Verify exact head with windows-check.yml before promotion. No physical ICS changes. Verify the published setup and checksum against the latest release endpoint.

# RoutePilot · main · 1.0.48

- Reports now use a single tab strip. Open Filter to search or choose a date range. The button shows how many filters remain active when collapsed.
- Search devices by name, IP or MAC in Overview, report device selection and the combined website rule picker.
- Groups and Speed profiles have separate editors. Profile choices show names and speeds. Shared allowance settings appear when enabled.
- The update notice has balanced margins. Future updates show verification, sharing shutdown and installer launch progress. Verification runs before sharing stops.
- شريط موحّد للتقارير وفلاتر قابلة للطي، وبحث مدمج عن الأجهزة، وفصل المجموعات عن باقات السرعة، وتوضيح مراحل تثبيت التحديثات.

# RoutePilot · main · 1.0.47

- RoutePilot saves successful starts immediately and waits for the original adapters and Windows connection profile after a restart. Device policies load before monitoring starts.
- Fresh installs use English, RedWood, visible Windows startup, route and gateway recovery, background operation and direct HTTPS site icons. Existing preferences are preserved. Displayed domains may receive favicon requests. Disable fetching in About if needed.
- Devices now includes a Profiles & groups tab. Site icons have separate columns and appear on the top domain card. Reports have calendar buttons and aligned history actions. Web idle minutes are editable. About includes the developer and repository links.
- حفظ المشاركة فور التشغيل لاستعادتها بعد إعادة التشغيل، وإضافة تبويب الباقات والمجموعات وتحسين الأيقونات والتقويم ومهلة خمول الويب وروابط المطور.

# RoutePilot · feature/advanced-icons · 1.0.46 candidate

1.0.43 published and verified. SHA-256 23cf3665bb0ec0b9b39e8108b120b48be88eee640fab86477d8fa2cefec5cf38. 1.0.44 passed Windows 52484728552 including offline transfer and WPF notice navigation. Verify main runs 52486037136 and 52486037088 and download. 1.0.45 4748c99 includes Ctrl+K. Check 52486562206 for this exact revision before promotion. Earlier map 5e3d7e1 passed 52485444313.

1.0.46 candidate adds Services/SiteIcons, Controls/SiteIcon, Tests/Views/IconChecks and domain templates in WPF and web. Direct HTTPS requests opt-in only. Restricted public IPv4, DNS pinning, no redirects, bounded PNG decoding and shared local cache. Tests mock all downloads. Verify WPF and browser CI. Latest status above supersedes earlier entries.

# RoutePilot advanced development · 1.0.45 candidate

Source brief /workspace/scratch/advanced.txt. Base c0921c5 (1.0.38). Author Ahmed Elshafey. Branch feature/advanced-topology. Do not change a real network. No static NAT or per-site speed limits. All network changes opt-in. Run tests using synthetic data and disposable Windows runners.

## Release ledger

- 1.0.39 f739d25 published. Windows 52453521401. RoutePilot.Core, engine ownership guard, optional ICS recovery, traffic timing and DNS. Four synthetic flows over 60 s admitted 6,003,750 bytes against a 6,000,000-byte target. This does not measure adapter throughput.
- 1.0.40 a090855 published. Windows 52454576567. Profiles, monthly shared groups, rollover, updates to backups and dashboard. Group movement, concurrency and editing tested.
- 1.0.41 b33de2d published. Windows 52481947979 and release 52481947871. Verified 63,793,647 bytes, SHA-256 526eac88cffa54b6768fdc59eb447d9544550670757b5a9c0b912500198fd3fc. Passive monitor, IP alarms and optional checks while open.
- 1.0.42 7532730 published. Windows 52483351552 and release 52483351610. Verified 63,780,323 bytes, SHA-256 3c178f52fec08794d6c671d67220cf163ab1336eed6816cbc795f74566e86ef1. Sessions, timeouts, activity, revocation and optional persistent cookie.
- 1.0.43 f070356. Windows 52483724173 passed server authorization for all roles, shared group edits, 96 WPF cases and upgrade fixture preserving 5 user files. Main runs 52484868249 and 52484868262. Accounts and protected group/profile edits. Check release and installer before promoting 44.
- 1.0.44 741546b on feature/advanced-updates. Windows 52484728552 includes history 65b7584 (52484223011 passed separately), IP and column migration, status colors, optional startup downloads, offline SHA-256, clickable uninstalled notice, KB/MB and whole-second ETA. Test fixtures do not launch Setup or a driver on user hardware.
- 1.0.45 122ee92 desktop logical map followed by browser integration. MonitorWindow, MainWindow.Monitor, TopologyWindow, MainWindow.Web, Web/dashboard.html, Tests/Views, installer, scripts, version files and docs. Browser tested at 320/360/390/768/1366/1920, both languages, four themes, filters, zoom, role boundaries, password masking, restart and sign-out. Synthetic HTTPS tests complement actual loopback checks. Test desktop map and complete snapshot with Windows CI.

## Next actions

Compare origin/main with the ledger. Inspect GitHub runs, active jobs and tags before any push. Main publishes automatically. Only promote the tested feature head after the preceding release and exact installer digest are confirmed. Verify tag, bilingual notes, latest endpoint, Setup and SHA256SUMS. Never force push. Scripts in /workspace/scratch include verify43.py, verify44.py and promote.sh. Resolve failures on feature branches. The map is passive, uses logical groupings and never assumes a physical switch or access point.

## Seven workstreams

Estimates are scope estimates, not hardware validation. No live network, service deployment or user device reboot tested.

1. Stability & architecture ~30%. Continue safe hybrid service design, lifecycle, diagnostics and IPC. WinRT and ICS still use the interactive user. No service is installed. Further regression and benchmarking needed.
2. Administration ~50%. Monthly groups, caps, carry, extra, IP inventory and monitoring implemented. Remaining custom cycles, expiry/throttle, schedules and filtering in profiles, history and diagnostics.
3. Advanced networking ~15%. Passive logical map. DHCP coexistence, optional QoS and priority, WAN failover and optional discovery pending. Do not compete with Windows DHCP.
4. Access ~35%. Sessions and scoped accounts implemented. Portal and vouchers pending.
5. Integration ~15%. Backups include groups. Ctrl+K in MainWindow.Search and SearchWindow indexes devices, rules, settings and the latest 1,000 request domains. Automation, Telegram, API, approvals and recovery pending.
6. Reports ~35%. Status and IP history implemented. Favicon cache in testing. Analytics pending.
7. Final integration ~5%. Per-release Windows regression, localization, security, performance, documentation and final verification still required.

## Historical notes

# RoutePilot 1.0.38

Base 750a85b, feature/routepilot-1038. Updated desktop branding and routing header, logon path handling, dashboard TLS, credential form and rule tabs. Chromium fixtures passed at six widths. First Windows build, layout and loopback tests passed. Added Windows runner probes for real task registration without execution, IP SAN matching and rejection of incorrect current credentials. Verify extended CI and installer upgrade. No physical network changes. Verify latest release and checksum after successful publication.

# RoutePilot 1.0.37 — release verification

Base v1.0.36, main f420ce4b329f0b7024c05e8c1bde73380b2c6ccf. Work on feature/routepilot-1037.
Scope and test results are listed below.
Never modify a real network in tests. Push to main automatically publishes. Only fast-forward after checking latest main, reviewing changes and completing tests. No separate static NAT or site speeds.

- [x] Check repository, release metadata, updater manifest format and CI triggers.
- [x] Themes — new settings default to Redwood, saved choices retained. Updated Engine/EngineSettings.cs, Services/{ThemeService,ThemedMessageDialog}.cs, MainWindow.xaml and Tests/Views/Program.cs. Verify interactions and four themes in both languages. Reference Oracle JET 18.1.4 Redwood core radii.
- [x] Updates — resume, pause, cancel, retry, telemetry, release notes, trust and integrity, interruption tests.
- [x] Startup — Task Scheduler, tray, close, restore, adapter retries, custom gateway, uninstall.
- [x] Reports and SQLite — periods, totals, sessions, DNS semantics, indexes, filters, exports, retention, migration backups.
- [x] Web — login, overview, routing, devices/details, rules, reports, settings, responsive offline assets.
- [x] Localization — desktop follow, manual language, RTL, technical identifiers.
- [x] Security — LAN/HTTPS, validation, weak password warning, sessions, expiry, throttling, audit.
- [x] Health, backup/restore, activity, UX, performance and refactoring.
- [x] Test traffic, WPF, upgrade, single instance, storage, web at 320/360/390/768/1366/1920. Document hardware gaps.
- [ ] Version, README, bilingual notes, Ahmed Elshafey commit, Actions, release assets and discovery, Arabic report.

## Current checkpoint

[Windows verification 52402201184](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52402201184) passed for b5577af. Last reviewed origin/main f420ce4 and latest stable v1.0.36. No competing tag. 96 WPF views, 78 columns in 12 tables, all six browser widths, local HTTPS, session expiry, transfer faults, storage and workbook checks, WFP registration/cleanup, TLS and QUIC fixtures, installer compilation and upgrade fixture passed. Browser smoke test also checked sign-in, device draft preservation, session history, CSV download, RTL and logout with synthetic responses. No unresolved automated failures.

The upgrade fixture checks the setup directives and profile files using two version numbers. It excludes driver installation and launching the app. Physical adapter behavior, live throttling and enforcement, on-device logon and scaling still require field verification.

Next: fast-forward main to the reviewed code plus this checkpoint. Check both main workflows and the release tag, executable, manifest, hashes and latest-release response. Never force-push. The detailed handoff and Arabic user report will also be saved in the delivery workspace.

## Files changed

- `.github/workflows/windows-check.yml`
- `DEVELOPMENT_PROGRESS.md`
- `Engine/EngineSettings.cs`
- `Engine/L2HotspotTrafficMonitor.cs`
- `HotspotManager.csproj`
- `Installer/HotspotManager.iss`
- `MainWindow.Columns.cs`
- `MainWindow.Dashboard.cs`
- `MainWindow.DeviceBackup.cs`
- `MainWindow.Maintenance.cs`
- `MainWindow.Reports.cs`
- `MainWindow.Session.cs`
- `MainWindow.Updates.cs`
- `MainWindow.Web.cs`
- `MainWindow.xaml`
- `MainWindow.xaml.cs`
- `README.md`
- `ReleaseNotes/1.0.37.md`
- `Scripts/Build.cmd`
- `Scripts/Publish-Standalone.cmd`
- `Services/DatabaseService.cs`
- `Services/GitHubUpdateService.cs`
- `Services/LanDashboard.cs`
- `Services/ReportWorkbook.cs`
- `Services/StartupTask.cs`
- `Services/ThemeService.cs`
- `Services/ThemedMessageDialog.cs`
- `Services/UiLanguage.cs`
- `Tests/Check-Upgrade.ps1`
- `Tests/Program.cs`
- `Tests/TransferChecks.cs`
- `Tests/Views/BrowserChecks.cs`
- `Tests/Views/Program.cs`
- `Tests/Views/StorageChecks.cs`
- `Tests/Views/WebChecks.cs`
- `Web/dashboard.html`
- `app.manifest`

## Prior milestones (historical)

Updater implemented in Services/GitHubUpdateService.cs, MainWindow.Updates.cs, MainWindow.xaml(.cs), Services/UiLanguage.cs. Tests/TransferChecks.cs and Tests/Program.cs exercise Range and full responses, cancellation and checksum selection. Windows run 52366133859 built and passed traffic/HTTPS/single-instance, then the Mint-only palette assertion rejected Redwood. Now check default first then select Mint. Next: rerun Windows and implement startup.

Startup: Engine/EngineSettings.cs, MainWindow.Session.cs, MainWindow.xaml(.cs), Services/StartupTask.cs and UiLanguage.cs, Installer/HotspotManager.iss. Installed default Program Files path only. Tests/Views/Program.cs now expects wired restore intent. Run 52366467884 exposed pre-cancelled HTTP handler truncation; check cancellation before sending. Next rerun Windows, inspect report limits.

Reports: Services/DatabaseService.cs, MainWindow.Reports.cs, MainWindow.xaml, Services/UiLanguage.cs and Tests/Views/Program.cs. Six local-calendar presets, filter before limits, indexed normalized MAC and session time, no top-100 cut-off in device aggregates. Existing hourly series still limited to seven days. Next: web and security.

Web: MainWindow.Web.cs, MainWindow.Session.cs, Services/LanDashboard.cs, Web/dashboard.html, Tests/Views/{BrowserChecks,WebChecks}.cs. Added language selection, responsive routing/settings, chart, filtered report API/CSV, rename, password rotation and revocation. Local Chromium fixtures passed navigation/overflow at 320,360,390,768,1366,1920 in four themes and both directions. Windows runs 52366662596 and 52366891721 passed WPF, standalone publishing pending. Next verify latest CI and examine native publish logs. Remaining: form-safe updates across pages, details, rule edits, localization of dynamic records, performance under load and outstanding checklist above.

Maintenance: MainWindow.Maintenance.cs, MainWindow.DeviceBackup.cs, Engine/{EngineSettings,L2HotspotTrafficMonitor}.cs, MainWindow.xaml(.cs), Services/{DatabaseService,UiLanguage}.cs, MainWindow.Web.cs and Web/dashboard.html. Activity checks, secret-free profile merge, opt-in retention, date deletion, schema snapshot and batch history writes, rule editing and shared session reset. Version staged in project, installer, manifest, build scripts and README. Windows runs 52366662596 and 52366891721 succeeded through installer. Next: validate maintenance and add migration, profile and date tests. No real network changes or release.

StorageChecks.cs tests isolated legacy migration, idempotence, snapshots and UTC boundaries through a path-injected Services/DatabaseService.cs. Web actions now share desktop toggles and expose details, adapter and Windows connectivity, and per-device history. Aggregates moved off WPF dispatcher. Repeated the Chromium width matrix after edits, all passed. Next: final runner verification, harden startup and updater cancellation, review docs.

Resumed at 00:37 Cairo. Remote main still f420ce4 and latest v1.0.36. Runner 52368463890 at 62793ce passed all steps, including storage, WPF and installer build. Added fault and pause streams, trust checks, cached installer revalidation, explicit clock boundary and login throttling tests. Matching target required for automatic resume. Ctrl+1–6, tray usage and hidden-window throttling. Files: Tests/{TransferChecks,Views/WebChecks}.cs, Services/{LanDashboard,GitHubUpdateService}.cs, MainWindow.{Session,Dashboard,xaml}.cs. Next: run CI and finish docs, UX checks and installer upgrade validation.

Added column layout persistence in MainWindow.Columns.cs and desktop CSV formula protection. New Windows test Tests/Check-Upgrade.ps1 compiles two temporary versioned fixtures from the installer directives, checking payload and per-user JSON in a disposable Windows VM. It excludes the driver and application launch hooks. This does not test the signed-off production installer on hardware. Next review CI and dashboard translations.

UI and reports revision: MainWindow.Reports.cs, Services/{ReportWorkbook,DatabaseService,UiLanguage}.cs, Web/dashboard.html, Tests/Views/{StorageChecks,BrowserChecks}.cs. Removed seven-day truncation, aggregate long charts by day/month, keep hourly exports, added XLSX, browser print/PDF, translated fields, 25-row pages, draft persistence, bottom-up chart and time ticks. Local Chromium passed at all six widths, both directions/four themes. Separate 500-device and 1,000-record synthetic case verified retained input, page size, search and overflow. Next: review updated Windows results, install fixture, and release readiness.

Release candidate: 52400841478 and 52401073897 succeeded. The latter ran the disposable Windows installer fixture. Added overlap-aware session totals, blocked-only SQL selection and top-domain queries, per-response script nonces, login language following, refreshed README and ReleaseNotes/1.0.37.md. Added Tests/Views/{Program,StorageChecks,WebChecks} assertions. Remaining validation: candidate Windows workflow, check main for divergence, publish only after success, verify latest discovery and both assets. No physical network modified. Live adapters, actual Windows logon, elevated driver installation, Windows display scaling and production upgrade on hardware require field validation.

## Administrator and session safety

Removed factory credential prefill. Old factory credentials require a local reset before listening. Existing custom passwords remain valid. Desktop setup, browser rotation and managed accounts validate new passwords consistently. Added session checks at WPF dispatch and before returning API results. Windows-targeted build passed without warnings. Runtime checks pending on Windows.

## 1.0.57 candidate

Browser and desktop now use the same review predicate and overview quota calculation. The device list refreshes access buttons and review matches without resetting pending edits. Added a partial access-event index. Build and script syntax checks passed. The first Windows run passed the dashboard authentication and dispatch checks. Cross-surface regression checks are pending.

## Access persistence

Tests/Program.cs covers blocked writes and transaction rollback for device removal. Portable traffic tests passed. The first cross-surface Windows runner passed the new browser review, quota and draft checks. See WEB_FEATURE_PARITY.md for the working inventory.
