# DHCP and DNS review · 1.0.77

Wi-Fi DHCP repair is partially implemented with a one-use desktop grant, administrator authentication, route validation and explicit confirmation. The desktop-only review path remains the default. Routing reset still requires local confirmation. Physical DHCP recovery is pending.

# Report cancellation after 1.0.75

Report exports now stop when the browser cancels them. Changing pages alone does not change the export scope. No operation counts or parity statuses changed.

# Resource shutdown review after 1.0.74

Dashboard shutdown now expires sessions before draining active requests. No web operation counts or parity statuses changed.

# Software follow-up after 1.0.73

1.0.74 improves shared export handling and device-detail keyboard access. No operation status changed. Physical device checks remain pending.

# Software follow-up after 1.0.72

1.0.73 strengthens report and settings keyboard access. Scope and operation counts are unchanged. Hardware and native accessibility validation remain pending.

# Verified 1.0.72 · docs/verified-72

[Release v1.0.72](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.72), main and audit/regression-72 matched [de693dbd8ce2acb532ef32bc2e2756a5ef64e0bf](https://github.com/ahmed0elshafey0/Hotspot-Manager/commit/de693dbd8ce2acb532ef32bc2e2756a5ef64e0bf). [Branch Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52951335911), [main Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52951838047) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52951837936) passed, including the Windows checks for duplicate HTTPS binding, network review authentication and synthetic overview commands.

Downloaded Setup_1.0.72.exe measured 62,159,554 bytes. SHA-256 db5477a041a06bb8dfc59e1e75745d7df44f00fb36a5debd1c42cd80e41eef40 matched SHA256SUMS.txt and the GitHub asset digest. A post-release simulated API 403 resolved the real public 1.0.72 page, installer size and identical digest. No local installation.

# 1.0.72 coverage

77 operations. Implementation remains 73 partial, two missing direct network actions and two local-only limitations. Strict equivalence remains 0 of 75 eligible. Test evidence now covers 75 partially and leaves two local operations untested from the browser. The 12 newly covered rows verify source, target, gateway, DNS and link readouts, WAN and LAN displays, confirmed and cancelled master and individual filter commands including nDPI, fallback site initials, version and privacy text and the stop command. These are synthetic UI checks. They do not establish adapter writes, native filter activation or process exit.

The desktop blocked-only query now filters before limiting like the dashboard. Browser group and speed drafts survive conflicting imports. Admin host language and theme writes remain separate from browser settings. Ctrl+K searches current groups, speed profiles, site rules and recent requests. Direct DHCP repair and reset stay unavailable. Earlier counts below are historical.

# Verified 1.0.71 · docs/verified-71

[Release v1.0.71](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.71) and main matched afe636a5e8ce2146b5bae1d09a088efa8805f3b4 from audit/import-drafts-71. [Branch Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52946341994), [main Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52946915060) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52946914986) succeeded. Downloaded Setup_1.0.71.exe was 62,129,182 bytes. SHA-256 304679fcdeb49ce5e30e715d0a173a773cff2ed762a521501d87e63c7f6f0518 matched SHA256SUMS.txt and GitHub's asset digest. No local installation.

# 1.0.71 parity review

Recounted 77 rows with 73 partial, two missing and two local limitations. Individual requests and events share the desktop 10,000 row windows. Sessions and alerts share 5,000. The dashboard accepts 367 inclusive local dates. Its dedicated blocked-only query filters before limiting. A desktop outcome filter searches the loaded window. CSV and Excel use all filtered pages, subject to Excel byte limits. Mobile import recovery is simulated. Physical use, accessibility and large profiles remain open.

# Desktop and web coverage

P2 after 1.0.69. Run 52927962656 adds group and profile draft protection and the precise workbook byte boundary. These operations remain partial until cross-device review. No new operation or status change.

1.0.69 resource checks used 90,340 desktop dispatcher reads, including full and compact dashboard state. The capture test uses synthetic devices. Counts remain 73 partial, two missing and two native limitations across 77 operations.

This is a first-pass inventory of user operations, grouped by purpose. Add newly discovered operations before counting them. Desktop status refers to implementation presence. A web operation earns Complete only after shared logic, equivalent results, authorization, synchronization and regression checks all pass. Partial includes existing workflows without complete evidence. Missing means no corresponding control was found. Test status is independent. Local Windows tray integration and initial listener activation need a local session. The other gaps remain in scope, including administration after bootstrap.

Evidence sources are MainWindow.xaml and partial classes, GroupsEditor, Web/dashboard.html, Services/LanDashboard.cs, MainWindow.Web.cs and Tests/Views. API names are /api actions or session routes. The browser also manages accounts and revocation. Those web-only operations are outside the desktop denominator.

In 1.0.58 both surfaces use the same approval failure flag. Browser checks cover warning visibility and clearing. Storage tests cover local rollback only. The web still lacks both import controls.

In 1.0.59 the dashboard uses the desktop recovery and link state. Administrators can cancel pending recovery. Role checks, route identity, saved gateway reload and visual states have separate regression coverage. Physical network tests remain outstanding.

In 1.0.60 the device list, details, quota units and draft conflicts have browser and dispatcher coverage. Threshold jumps have simulated checks. Seven additional rows have partial evidence. A test on the desktop alone does not give the web implementation credit. Across 77 operations the web has 48 partial, 27 missing, 2 local limitations, 0 confirmed broken and 0 fully verified. Test evidence covers 30 partially and 47 remain untested. Full parity is 0% on either denominator.

**1.0.68** keeps 73 of 77 partial operations (94.8%), two missing, two local limitations, zero broken and zero fully verified. Event filter coverage brings test evidence to 63 partial and 14 untested. Strict equivalence remains 0 of 75 eligible. Synthetic tests do not confirm full live behavior.

**1.0.67** has 73 partially implemented operations out of 77 (94.8%). Two operations require a local session. Remote DHCP repair and routing reset remain missing because their new shortcuts only open the corresponding local controls. Neither shortcut can change the network. 62 rows have partial test evidence and 15 are untested. No row is designated broken or fully verified. Strict equivalence is 0 of 75 eligible operations. A partial result does not certify the full workflow.

**1.0.66** covers 69 of 77 operations at least partially, up from 53. Six have no corresponding web control. Two require a native session. No operation is marked broken or fully equivalent. Partial test evidence exists for 56 rows and 21 remain untested. The strict parity measure is 0 of 75 technically eligible operations. Functional coverage including partial implementations is 69 of 77 (89.6%). These measures answer different questions.

Only administrators can transfer backups, review maintenance, edit host preferences or control downloads. Restoring a backup defaults to preserving current access and denying new devices. Reports use the signed-in account's existing report permission for the XLSX formatter. A client-only account cannot use it. The Windows host still owns the installer path and confirmation.

| Feature Name | Desktop Location | Desktop Status | Web Location | Web Status | API Status | Test Status | Missing Functionality | Priority | Implementation Status |
|---|---|---|---|---|---|---|---|---|---|
| Connection status | Routing | Complete | Overview | Partial | Partial | Partial | Test disconnect and reconnect on two physical clients | P1 | Partial |
| Start and stop Wi-Fi hotspot | Routing | Complete | Overview | Partial | Partial | Partial | Verify physical Wi-Fi and DHCP after reconnect | P1 | Partial |
| Start and stop Ethernet ICS | Routing | Complete | Overview | Partial | Partial | Partial | Verify actual Windows forwarding and stop after link loss | P1 | Partial |
| Source selection and refresh | Routing | Complete | Routing | Partial | Partial | Partial | Write source and enumerate options | P1 | Partial |
| Output adapter and mode | Routing | Complete | Routing | Partial | Partial | Partial | Write adapter pair safely | P1 | Partial |
| Custom gateway | Routing | Complete | Routing | Partial | Partial | Partial | Validate subnets and save address | P1 | Partial |
| SSID and hotspot password | Routing | Complete | Settings | Partial | Partial | Partial | Verify protected persistence and actual hotspot startup on Windows | P1 | Partial |
| Configure DNS | Routing | Complete | Routing | Partial | Partial | Partial | Apply and restore original servers | P1 | Partial |
| Repair DHCP and sharing | Routing | Complete | Settings · Network tools | Partial | Partial | Partial | One-shot desktop authorization. Verify lease and recovery on hardware | P1 | Partial |
| Reset routing | Routing | Complete | Settings · PC review | Missing | Partial | Partial | Web opens the local setting only. Remote reset and rollback are pending | P1 | Missing |
| Session quota for hotspot | Routing | Complete | Settings | Partial | Partial | Partial | Check live Wi-Fi stop, reconfiguration and Ethernet continuity | P1 | Partial |
| Network topology | Routing | Complete | Routing map | Partial | Partial | Partial | Verify live changes across map and desktop | P2 | Partial |
| Live network monitor | Routing | Complete | Routing | Partial | Partial | Partial | Match live samples and outage history | P2 | Partial |
| WAN usage and charts | Overview | Complete | Overview | Partial | Partial | Partial | WAN, observed LAN and 24-hour fixture passed. Check physical counters | P1 | Partial |
| Connected device list | Overview | Complete | Overview | Partial | Partial | Partial | Shared interface filtering tested using synthetic IPv4 rows. Verify real discovery and web reordering | P1 | Partial |
| Quota percentage and group fallback | Overview and Devices | Complete | Overview and Devices | Partial | Partial | Partial | 1.0.62 split text, shared and unmetered cases covered. Verify live usage on physical clients | P1 | Partial |
| Per-device Internet switch | Overview | Complete | Devices | Partial | Partial | Partial | Verify live enforcement and concurrent edits after startup warnings | P1 | Partial |
| Search and status filters | Devices | Complete | Devices | Partial | Partial | Partial | Connected, offline, ON, OFF and spent filters covered in Chromium | P2 | Partial |
| Previous approvals for manual review | Devices | Complete | Devices | Partial | Partial | Partial | Check end-to-end event projection after missing approvals | P1 | Partial |
| Rename device | Devices | Complete | Devices | Partial | Partial | Partial | Compare aliases after physical rediscovery and restart | P2 | Partial |
| Remove selected and clear devices | Devices | Complete | Devices | Partial | Partial | Partial | Single deletion and role checks tested. Verify clear-all during rediscovery on an isolated host. | P1 | Partial |
| Device export and import | Devices | Complete | Devices | Partial | Partial | Partial | Preview, session-bound confirmation and raw export tested. Check maximum files on a phone. | P2 | Partial |
| Create and edit speed profiles | Profiles and groups | Complete | Devices | Partial | Partial | Partial | Concurrent edit and equivalent validation | P1 | Partial |
| Remove unused profiles | Profiles and groups | Complete | Devices | Partial | Partial | Partial | Administrator only. Verify live profile list after deletion | P2 | Partial |
| Group members and shared limits | Profiles and groups | Complete | Devices | Partial | Partial | Partial | Day-15 totals and missing member recovery covered. Draft navigation and conflicting imports tested | P1 | Partial |
| Group speed pooling and fallback | Profiles and groups | Complete | Devices | Partial | Partial | Partial | Simulated three-device duplex and fallback. Verify physical WAN throughput | P1 | Partial |
| Reset group usage | Profiles and groups | Complete | Devices | Partial | Partial | Partial | Administrator only. Verify live reset during sustained transfers | P1 | Partial |
| Delete group | Profiles and groups | Complete | Devices | Partial | Partial | Partial | Administrator only. Verify existing limits on active devices | P2 | Partial |
| Set upload and download rates | Quota and bandwidth | Complete | Devices | Partial | Partial | Partial | Conflict refresh tested. Validate throughput and LAN exclusions on hardware | P1 | Partial |
| Session daily weekly monthly quota | Quota and bandwidth | Complete | Devices | Partial | Partial | Partial | Midnight and reset collector fixture added. Compare live device usage | P1 | Partial |
| Device session reset | Quota and bandwidth | Complete | Devices | Partial | Partial | Partial | Verify live traffic at reset and active sessions | P1 | Partial |
| Reset device totals | Quota and bandwidth | Complete | Devices | Partial | Partial | Partial | Shared reset preserves approval and month in the fixture. Check active transfers. | P1 | Partial |
| Reset monthly usage | Quota and bandwidth | Complete | Devices | Partial | Partial | Partial | Replay and counter scope tested. Verify enforcement on actual clients. | P1 | Partial |
| Recover recorded monthly limits | Quota and bandwidth | Complete | Devices | Partial | Partial | Partial | Latest evidence and role controls tested. Verify recovery on a real migrated profile. | P1 | Partial |
| Global block list and edit | Website rules | Complete | Sites | Partial | Partial | Partial | WAN address filtering and application matching in engine tests. Verify live edits | P1 | Partial |
| Pause and resume all filters | Website rules | Complete | Sites | Partial | Partial | Partial | Confirm state after route restart | P1 | Partial |
| Timed days and hours | Website rules | Complete | Sites | Partial | Partial | Partial | Weekend crossover checked. Verify live clock changes | P1 | Partial |
| Per-device blocks | Website rules | Complete | Sites | Partial | Partial | Partial | Compare device scope and conflicts | P1 | Partial |
| Local DNS and adult filtering | Website rules | Complete | Sites | Partial | Partial | Partial | Check dependencies and false positives | P1 | Partial |
| QUIC and secure DNS controls | Website rules | Complete | Sites | Partial | Partial | Partial | QUIC v1 and v2 framing fixtures. Verify encrypted DNS and real traffic | P1 | Partial |
| nDPI option | Website rules | Complete | Sites | Partial | Partial | Partial | Check native and fallback paths | P1 | Partial |
| Domain icons | Website rules | Complete | Sites | Partial | Partial | Partial | Fallback initial and opt-out cancellation tested | P3 | Partial |
| Search device and date filters | Reports | Complete | Reports | Partial | Partial | Partial | Host calendar presets, missing devices and inclusive date cap tested. Compare large detail windows | P2 | Partial |
| Connection sessions | Reports | Complete | Reports | Partial | Partial | Partial | Cross-midnight scope and result selectors covered. Compare capped rows and full totals | P2 | Partial |
| Device usage and trends | Reports | Complete | Reports | Partial | Partial | Partial | Shared SQLite batch replay tested in 1.0.63. Compare historical totals across both interfaces | P1 | Partial |
| Event log | Reports | Complete | Reports | Partial | Partial | Partial | Event selector and bilingual text search tested. Verify live refresh | P2 | Partial |
| Site requests and blocked attempts | Reports | Complete | Reports | Partial | Partial | Partial | Blocked before cap, newest first and filtered exports tested. Check live traffic. | P1 | Partial |
| Site status colors and icons | Reports | Complete | Reports | Partial | Partial | Partial | Compare allowed blocked and unknown states | P3 | Partial |
| Top domains | Reports | Complete | Reports | Partial | Partial | Partial | Full date and device ranking. Localized detail search on desktop uses the latest 10,000 requests | P2 | Partial |
| Quota alerts | Reports | Complete | Reports | Partial | Partial | Partial | Verify persisted report and notification delivery across clock changes | P1 | Partial |
| Export CSV | Reports | Complete | Reports | Partial | Partial | Partial | Shares the filtered columns with XLSX. Calc passed with UTF-8 and quoted text. Verify Excel locale defaults. | P2 | Partial |
| Export workbook | Reports | Complete | Reports | Partial | Partial | Partial | Literal RTL cells and HTTPS permissions tested. Calc and 10,000 data rows passed. Verify Excel and the 4 MiB cap. | P2 | Partial |
| Delete visits by device or all | Reports | Complete | Reports | Partial | Partial | Partial | Protected preview, rollback and new-row isolation tested. Check simultaneous traffic. | P1 | Partial |
| Delete selected date range | Reports | Complete | Reports | Partial | Partial | Partial | Scoped SQLite purge and backup tested. Compare mixed report types on a real profile. | P1 | Partial |
| Version and credits | About and settings | Complete | Settings | Partial | Partial | Partial | Version and privacy panel tested. Verify external links | P3 | Partial |
| Language and direction | About and settings | Complete | Settings | Partial | Partial | Partial | Confirmed host write tested. Check mixed strings on hardware | P3 | Partial |
| Themes and appearance | About and settings | Complete | Settings | Partial | Partial | Partial | Separate browser and host selections covered | P3 | Partial |
| Startup and background | About and settings | Complete | Settings | Partial | Partial | Partial | Tray, close, recovery and consent tested. Verify real task registration on installed and portable hosts. | P2 | Partial |
| Restore routing and gateway | About and settings | Complete | Settings | Partial | Partial | Partial | Guarded preferences tested. Verify adapter recovery after a cold start. | P1 | Partial |
| Site icon privacy preference | About and settings | Complete | Settings | Partial | Partial | Partial | Explicit consent and admin checks. Test DNS privacy on an isolated host | P2 | Partial |
| Notifications | About and settings | Complete | Settings | Partial | Partial | Partial | Per-category control and desktop sync. Verify real toast delivery | P2 | Partial |
| Diagnostics and health | About and settings | Complete | Settings | Partial | Partial | Partial | Process counters and sanitized service status. Test live driver failures and sustained use | P1 | Partial |
| Backup and restore profile | About and settings | Complete | Devices | Partial | Partial | Partial | Full WPF profile apply and mock mobile upload passed separately. Verify a physical mobile browser with the installed host. | P0 | Partial |
| Retention and cleanup | About and settings | Complete | Reports | Partial | Partial | Partial | Preview and expiry guard. Test after Windows restart and clock correction. | P2 | Partial |
| Enable dashboard and choose bind IP | Web settings | Complete | - | Technical Limitation | Missing | Not Tested | Local bootstrap required when listener is off | P0 | Technical Limitation |
| Firewall and certificate export | Web settings | Complete | Settings | Partial | Partial | Partial | Public DER export. Firewall changes still need local confirmation | P0 | Partial |
| Password creation and rotation | Web settings | Complete | Settings | Partial | Partial | Partial | Queued expiry guard added. Confirm migration on a real upgrade | P0 | Partial |
| Idle timeout and maximum session age | Web settings | Complete | Settings | Partial | Partial | Partial | Verify desktop save and browser policy reload across restart | P0 | Partial |
| Remember me and session renewal | Web settings | Complete | Settings | Partial | Partial | Partial | HTTPS tab and listener restart fixtures added. Verify real mobile browser behavior | P0 | Partial |
| Manual update check | Updates | Complete | Settings | Partial | Partial | Partial | 403 and 429 cooldown, public asset and retry tested | P2 | Partial |
| Startup check and auto-download | Updates | Complete | Settings | Partial | Partial | Partial | Dependency and toggle round trip tested. Verify real startup and pending installer. | P2 | Partial |
| Download speed and progress | Updates | Complete | Settings | Partial | Partial | Partial | Speed, size and ETA tested using simulated downloads. Check a physical mobile session. | P2 | Partial |
| Pause resume cancel and discard | Updates | Complete | Settings | Partial | Partial | Partial | Partial transfer and shifted range checks. Verify simultaneous operators on a live release. | P2 | Partial |
| Install verified update | Updates | Complete | Settings | Partial | Partial | Partial | Opens the update screen on Windows. Final installation requires local confirmation and any elevation prompt. | P0 | Partial |
| Search commands and shortcuts | Application | Complete | Search · Ctrl+K | Partial | Partial | Partial | Pages, reports and devices. Add groups and site matches. Verify browser-reserved shortcuts | P3 | Partial |
| Exit and stop sharing | Application | Complete | Overview | Partial | Partial | Partial | Stopping sharing leaves application running | P1 | Partial |
| System tray and activation | Application | Complete | - | Technical Limitation | Missing | Not Tested | Native notification area is local to Windows | P4 | Technical Limitation |
