# Desktop and web coverage

This is a first-pass inventory of user operations, grouped by purpose. Add newly discovered operations before counting them. Desktop status refers to implementation presence. A web operation earns Complete only after shared logic, equivalent results, authorization, synchronization and regression checks all pass. Partial includes existing workflows without complete evidence. Missing means no corresponding control was found. Test status is independent. Local Windows tray integration and initial listener activation need a local session. The other gaps remain in scope, including administration after bootstrap.

Evidence sources are MainWindow.xaml and partial classes, GroupsEditor, Web/dashboard.html, Services/LanDashboard.cs, MainWindow.Web.cs and Tests/Views. API names are /api actions or session routes. The browser also manages accounts and revocation. Those web-only operations are outside the desktop denominator.

In 1.0.58 both surfaces use the same approval failure flag. Browser checks cover warning visibility and clearing. Storage tests cover local rollback only. The web still lacks both import controls.

In 1.0.59 the dashboard uses the desktop recovery and link state. Administrators can cancel pending recovery. Role checks, route identity, saved gateway reload and visual states have separate regression coverage. Physical network tests remain outstanding.

In 1.0.60 the device list, details, quota units and draft conflicts have browser and dispatcher coverage. Threshold jumps have simulated checks. Seven additional rows have partial evidence. A test on the desktop alone does not give the web implementation credit. Across 77 operations the web has 48 partial, 27 missing, 2 local limitations, 0 confirmed broken and 0 fully verified. Test evidence covers 30 partially and 47 remain untested. Full parity is 0% on either denominator.

**1.0.65**  14 of 22 audit tasks closed (63.6%). Eight remain open, including the broader P2 parity task. The matrix has 77 desktop operations, 53 partial web implementations, 22 missing, 2 native limitations, 0 confirmed broken and 0 fully verified. Test evidence is partial for 40 rows and missing for 37. Full web parity is 0%. The five additions are group reset, group deletion, profile deletion, icon preferences and notifications. Web-only account management stays outside the denominator.

| Feature Name | Desktop Location | Desktop Status | Web Location | Web Status | API Status | Test Status | Missing Functionality | Priority | Implementation Status |
|---|---|---|---|---|---|---|---|---|---|
| Connection status | Routing | Complete | Overview | Partial | Partial | Partial | Test disconnect and reconnect on two physical clients | P1 | Partial |
| Start and stop Wi-Fi hotspot | Routing | Complete | Overview | Partial | Partial | Partial | Verify physical Wi-Fi and DHCP after reconnect | P1 | Partial |
| Start and stop Ethernet ICS | Routing | Complete | Overview | Partial | Partial | Partial | Verify actual Windows forwarding and stop after link loss | P1 | Partial |
| Source selection and refresh | Routing | Complete | Routing | Partial | Partial | Not Tested | Write source and enumerate options | P1 | Partial |
| Output adapter and mode | Routing | Complete | Routing | Partial | Partial | Not Tested | Write adapter pair safely | P1 | Partial |
| Custom gateway | Routing | Complete | Routing | Partial | Partial | Not Tested | Validate subnets and save address | P1 | Partial |
| SSID and hotspot password | Routing | Complete | - | Missing | Missing | Partial | Desktop default and protected reload tested. Web still needs protected editing | P1 | Missing |
| Configure DNS | Routing | Complete | Routing | Partial | Partial | Not Tested | Apply and restore original servers | P1 | Partial |
| Repair DHCP and sharing | Routing | Complete | - | Missing | Missing | Not Tested | Guard active connections and confirm | P1 | Missing |
| Reset routing | Routing | Complete | - | Missing | Missing | Not Tested | Remote disconnection warning and rollback | P1 | Missing |
| Session quota for hotspot | Routing | Complete | - | Missing | Missing | Not Tested | Set or disable total allowance | P1 | Missing |
| Network topology | Routing | Complete | Routing map | Partial | Partial | Partial | Verify live changes across map and desktop | P2 | Partial |
| Live network monitor | Routing | Complete | Routing | Partial | Partial | Not Tested | Match live samples and outage history | P2 | Partial |
| WAN usage and charts | Overview | Complete | Overview | Partial | Partial | Not Tested | Compare WAN and LAN fixture results | P1 | Partial |
| Connected device list | Overview | Complete | Overview | Partial | Partial | Partial | Shared interface filtering tested using synthetic IPv4 rows. Verify real discovery and web reordering | P1 | Partial |
| Quota percentage and group fallback | Overview and Devices | Complete | Overview and Devices | Partial | Partial | Partial | 1.0.62 split text, shared and unmetered cases covered. Verify live usage on physical clients | P1 | Partial |
| Per-device Internet switch | Overview | Complete | Devices | Partial | Partial | Partial | Verify live enforcement and concurrent edits after startup warnings | P1 | Partial |
| Search and status filters | Devices | Complete | Devices | Partial | Partial | Partial | Unknown visibility persists locally. Match remaining desktop filters | P2 | Partial |
| Previous approvals for manual review | Devices | Complete | Devices | Partial | Partial | Partial | Check end-to-end event projection after missing approvals | P1 | Partial |
| Rename device | Devices | Complete | Devices | Partial | Partial | Partial | Compare aliases after physical rediscovery and restart | P2 | Partial |
| Remove selected and clear devices | Devices | Complete | - | Missing | Missing | Partial | Delete without restoring stale access | P1 | Missing |
| Device export and import | Devices | Complete | - | Missing | Missing | Partial | Desktop rollback tested. Web needs protected upload and merge | P2 | Missing |
| Create and edit speed profiles | Profiles and groups | Complete | Devices | Partial | Partial | Partial | Concurrent edit and equivalent validation | P1 | Partial |
| Remove unused profiles | Profiles and groups | Complete | Devices | Partial | Partial | Partial | Administrator only. Verify live profile list after deletion | P2 | Partial |
| Group members and shared limits | Profiles and groups | Complete | Devices | Partial | Partial | Partial | Day-15 buffered and committed totals in collector fixture. Verify live member changes | P1 | Partial |
| Group speed pooling and fallback | Profiles and groups | Complete | Devices | Partial | Partial | Partial | Simulated three-device duplex and fallback. Verify physical WAN throughput | P1 | Partial |
| Reset group usage | Profiles and groups | Complete | Devices | Partial | Partial | Partial | Administrator only. Verify live reset during sustained transfers | P1 | Partial |
| Delete group | Profiles and groups | Complete | Devices | Partial | Partial | Partial | Administrator only. Verify existing limits on active devices | P2 | Partial |
| Set upload and download rates | Quota and bandwidth | Complete | Devices | Partial | Partial | Partial | Conflict refresh tested. Validate throughput and LAN exclusions on hardware | P1 | Partial |
| Session daily weekly monthly quota | Quota and bandwidth | Complete | Devices | Partial | Partial | Partial | Midnight and reset collector fixture added. Compare live device usage | P1 | Partial |
| Device session reset | Quota and bandwidth | Complete | Devices | Partial | Partial | Partial | Verify live traffic at reset and active sessions | P1 | Partial |
| Reset device totals | Quota and bandwidth | Complete | - | Missing | Missing | Not Tested | Preview and verify scope | P1 | Missing |
| Reset monthly usage | Quota and bandwidth | Complete | - | Missing | Missing | Not Tested | Verify reset boundaries | P1 | Missing |
| Recover recorded monthly limits | Quota and bandwidth | Complete | - | Missing | Missing | Not Tested | Preview before applying | P1 | Missing |
| Global block list and edit | Website rules | Complete | Sites | Partial | Partial | Partial | WAN address filtering and application matching in engine tests. Verify live edits | P1 | Partial |
| Pause and resume all filters | Website rules | Complete | Sites | Partial | Partial | Not Tested | Confirm state after route restart | P1 | Partial |
| Timed days and hours | Website rules | Complete | Sites | Partial | Partial | Partial | Weekend crossover checked. Verify live clock changes | P1 | Partial |
| Per-device blocks | Website rules | Complete | Sites | Partial | Partial | Partial | Compare device scope and conflicts | P1 | Partial |
| Local DNS and adult filtering | Website rules | Complete | Sites | Partial | Partial | Not Tested | Check dependencies and false positives | P1 | Partial |
| QUIC and secure DNS controls | Website rules | Complete | Sites | Partial | Partial | Partial | QUIC v1 and v2 framing fixtures. Verify encrypted DNS and real traffic | P1 | Partial |
| nDPI option | Website rules | Complete | Sites | Partial | Partial | Not Tested | Check native and fallback paths | P1 | Partial |
| Domain icons | Website rules | Complete | Sites | Partial | Partial | Not Tested | Check missing icons and privacy preference | P3 | Partial |
| Search device and date filters | Reports | Complete | Reports | Partial | Partial | Partial | Compare quick ranges and limits | P2 | Partial |
| Connection sessions | Reports | Complete | Reports | Partial | Partial | Partial | Session batch and reconnect attribution checked. Compare row limits and duration totals | P2 | Partial |
| Device usage and trends | Reports | Complete | Reports | Partial | Partial | Partial | Shared SQLite batch replay tested in 1.0.63. Compare historical totals across both interfaces | P1 | Partial |
| Event log | Reports | Complete | Reports | Partial | Partial | Not Tested | Match category filters | P2 | Partial |
| Site requests and blocked attempts | Reports | Complete | Reports | Partial | Partial | Not Tested | Validate detection and deduplication | P1 | Partial |
| Site status colors and icons | Reports | Complete | Reports | Partial | Partial | Partial | Compare allowed blocked and unknown states | P3 | Partial |
| Top domains | Reports | Complete | Reports | Partial | Partial | Not Tested | Compare ranking and intervals | P2 | Partial |
| Quota alerts | Reports | Complete | Reports | Partial | Partial | Partial | Verify persisted report and notification delivery across clock changes | P1 | Partial |
| Export CSV | Reports | Complete | Reports | Partial | Partial | Not Tested | Compare rows and spreadsheet safety | P2 | Partial |
| Export workbook | Reports | Complete | - | Missing | Missing | Not Tested | Provide equivalent XLSX | P2 | Missing |
| Delete visits by device or all | Reports | Complete | - | Missing | Missing | Not Tested | Authorize and preview deletion | P1 | Missing |
| Delete selected date range | Reports | Complete | - | Missing | Missing | Not Tested | Safeguard backup and scope | P1 | Missing |
| Version and credits | About and settings | Complete | Settings | Partial | Partial | Not Tested | Developer links and privacy text | P3 | Partial |
| Language and direction | About and settings | Complete | Settings | Partial | Partial | Partial | Desktop preference write and mixed strings | P3 | Partial |
| Themes and appearance | About and settings | Complete | Settings | Partial | Partial | Partial | Browser-specific selection versus host setting | P3 | Partial |
| Startup and background | About and settings | Complete | - | Missing | Missing | Not Tested | Persist startup choices safely | P2 | Missing |
| Restore routing and gateway | About and settings | Complete | Overview | Partial | Partial | Partial | Admin can cancel retry. Persistent restore and gateway preferences are still local | P1 | Partial |
| Site icon privacy preference | About and settings | Complete | Settings | Partial | Partial | Partial | Explicit consent and admin checks. Test DNS privacy on an isolated host | P2 | Partial |
| Notifications | About and settings | Complete | Settings | Partial | Partial | Partial | Per-category control and desktop sync. Verify real toast delivery | P2 | Partial |
| Diagnostics and health | About and settings | Complete | Routing | Partial | Partial | Not Tested | Sanitized diagnostics and error history | P1 | Partial |
| Backup and restore profile | About and settings | Complete | - | Missing | Missing | Partial | Local import recovery tested. Web needs protected transfer and validation | P0 | Missing |
| Retention and cleanup | About and settings | Complete | - | Missing | Missing | Not Tested | Preview and validate cleanup | P2 | Missing |
| Enable dashboard and choose bind IP | Web settings | Complete | - | Technical Limitation | Missing | Not Tested | Local bootstrap required when listener is off | P0 | Technical Limitation |
| Firewall and certificate export | Web settings | Complete | - | Missing | Missing | Not Tested | Prevent remote exposure and preserve local trust | P0 | Missing |
| Password creation and rotation | Web settings | Complete | Settings | Partial | Partial | Partial | Queued expiry guard added. Confirm migration on a real upgrade | P0 | Partial |
| Idle timeout and maximum session age | Web settings | Complete | Settings | Partial | Partial | Partial | Verify desktop save and browser policy reload across restart | P0 | Partial |
| Remember me and session renewal | Web settings | Complete | Settings | Partial | Partial | Partial | HTTPS tab and listener restart fixtures added. Verify real mobile browser behavior | P0 | Partial |
| Manual update check | Updates | Complete | - | Missing | Missing | Not Tested | Expose release metadata to admin | P2 | Missing |
| Startup check and auto-download | Updates | Complete | - | Missing | Missing | Not Tested | Persist preferences | P2 | Missing |
| Download speed and progress | Updates | Complete | - | Missing | Missing | Not Tested | Share transfer state | P2 | Missing |
| Pause resume cancel and discard | Updates | Complete | - | Missing | Missing | Not Tested | Serialize commands against desktop actions | P2 | Missing |
| Install verified update | Updates | Complete | - | Missing | Missing | Not Tested | Require local Windows elevation when prompted | P0 | Missing |
| Search commands and shortcuts | Application | Complete | - | Missing | Missing | Not Tested | Cross-section web lookup | P3 | Missing |
| Exit and stop sharing | Application | Complete | Overview | Partial | Partial | Not Tested | Stopping sharing leaves application running | P1 | Partial |
| System tray and activation | Application | Complete | - | Technical Limitation | Missing | Not Tested | Native notification area is local to Windows | P4 | Technical Limitation |
