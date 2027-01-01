# DHCP and DNS review · 1.0.77

SharedAccess repair now rejects unverifiable sharing, avoids recursive stops and attempts to restore a previously running service after restart errors. The process timeout or OS failures can still prevent recovery. DNS observer tasks retire when rules change, the clock jumps or the window exits. DHCP messages are published only after a complete options list.

# Report cancellation after 1.0.75

Previously a discarded report or workbook retained its fetch and workbook computation. It now carries an abort signal and checks request identity before updating or downloading. The server checks for disconnection before each row of validation and generation; already-started report queries retain the existing before/after session validation.

# Resource shutdown review after 1.0.74

Concurrent DNS stop callers could see an initially completed task while a first caller was disposing resources. The DNS stop task now has one owner; the TCP handler disposes its socket and linked token before releasing a slot. Capture stops accepting packets before draining helpers. Dashboard disposal is shared between callers and tries a bounded host stop before service and certificate disposal. Real Windows crash attribution still requires host evidence.

# Software follow-up after 1.0.73

The workbook writer now encodes XML-forbidden control characters as SpreadsheetML escapes and escapes the underscore in literal escape-like text. It preserves valid surrogate pairs and substitutes a replacement character for malformed UTF-16. Device details now focus the Back button and restore focus to the original trigger, with search as the fallback when the device is removed.

# Software follow-up after 1.0.72

A report page change replaced the focused arrow button. The new page restores focus to the same action when available and falls back to the other arrow at either end. Site icons now share an observer and disconnect removed rows, dropping queued references when the last matching row leaves.

# Verified 1.0.72 · docs/verified-72

[Release v1.0.72](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.72), main and audit/regression-72 matched [de693dbd8ce2acb532ef32bc2e2756a5ef64e0bf](https://github.com/ahmed0elshafey0/Hotspot-Manager/commit/de693dbd8ce2acb532ef32bc2e2756a5ef64e0bf). [Branch Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52951335911), [main Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52951838047) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52951837936) passed, including the Windows checks for duplicate HTTPS binding, network review authentication and synthetic overview commands.

Downloaded Setup_1.0.72.exe measured 62,159,554 bytes. SHA-256 db5477a041a06bb8dfc59e1e75745d7df44f00fb36a5debd1c42cd80e41eef40 matched SHA256SUMS.txt and the GitHub asset digest. A post-release simulated API 403 resolved the real public 1.0.72 page, installer size and identical digest. No local installation.

# 1.0.72 review

A quota-exhausted GitHub API can prevent discovery of a valid upgrade. Cache checked metadata for one minute, respect retry headers and bind the public release page to the expected installer, size and GitHub digest. The HTML fallback depends on GitHub markup and may omit notes. Fail closed if metadata is unavailable. Manifest and binary hash checks remain mandatory.

Revalidate the route token across modal confirmations, including adapter identity, operational state, IPv4 and gateway. Preserve resume intent after partial stop failure. Restrict network review to authenticated administrators. Simulated contention and rollback do not establish native recovery. Both actions stay local.

Cancel icon workers on opt-out and shutdown. Clean unique temporary files and cancel pending update checks. The NuGet vulnerable-package review including transitive dependencies reported no known findings. Reuse [the existing two-hour capture baseline](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52899110901) and Tests/Evidence/capture-52899110901.csv (9,030 simulated cycles). This is historical evidence. Native drivers remain unmeasured.

# Verified 1.0.71 · docs/verified-71

[Release v1.0.71](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.71) and main matched afe636a5e8ce2146b5bae1d09a088efa8805f3b4 from audit/import-drafts-71. [Branch Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52946341994), [main Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52946915060) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52946914986) succeeded. Downloaded Setup_1.0.71.exe was 62,129,182 bytes. SHA-256 304679fcdeb49ce5e30e715d0a173a773cff2ed762a521501d87e63c7f6f0518 matched SHA256SUMS.txt and GitHub's asset digest. No local installation.

# 1.0.71 review

An unloaded dirty group editor survives navigation. Both transfer stages now reject it before writing, consume conflicted previews and require fresh review. Editor unload stops its timer. Import expiration, dashboard replacement and shutdown detach the preview handler. Capture closes the bandwidth timer before callback detachment and releases the callback lock before stopping the device. The [two-hour trace](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52899110901) ends at 9,030 synthetic cycles and 956 handles. It cannot establish native stop latency. NuGet reported no known vulnerable direct or transitive packages for HotspotManager at review time.

Network review requires administrator reauthentication, consent, a current token incorporating adapter IDs, and idle route state. It only opens the local panel. The token cannot guarantee adapter identity during a later OS operation. Remote mutation still needs serialized execution, identity and permission checks at each effect, failure injection and recovery of partial state. No service or adapter change was attempted on the development PC.

# P2 findings after 1.0.69

Rebuilding the group editor on navigation silently dropped unsaved settings. Desktop now retains at most one detached dirty editor per window. Its dispatcher timer stops on unload. A conflicting configuration or cycle revision requires manual review before editing can resume. The browser compares only editable fields and membership. Cancelling a switch retains the existing form. No draft data is stored in browser persistence.

Kestrel counts HTTP/1.1 chunk framing in the transport budget. Workbook requests with no declared length now have a separate bounded framing allowance. The decoded JSON is checked against 4 MiB before parsing. The same test should be evaluated separately for larger backup uploads.

# P2 · Capture lifetime

- Engine/L2HotspotTrafficMonitor.cs allowed a delayed adapter retry to resume after Stop. A generation invalidates old attempts. Adapter preparation, activation and shutdown share a lifecycle lock. Validation precedes changes to mode and session quota.
- Timer disposal permitted an already running callback to touch retired state. Shutdown now waits for the active timer, detaches the device under the packet callback lock and joins SharpPcap outside that lock. Source checks reject late packets and stop notifications. Final pending bytes remain drainable. Each cleanup action is isolated so an exception stopping capture cannot skip device disposal. A failed adapter open retains the WFP session for the existing retry and rollback path.
- Tests/CaptureFixture.cs uses a simulated ICaptureDevice with real .NET timer and OS wait handle. Tests/CaptureLifecycleChecks.cs checks failure paths, restart, late events, concurrent stops and a quota callback interrupted by stop. The host application posts UI work asynchronously. Physical Npcap stop latency, WFP behavior and faults in network drivers require a Windows test machine.

# P2 · Post-release findings at 90e0549

- Web/dashboard.html removed missing MACs from the unsaved membership set whenever a refreshed device snapshot no longer listed them. GroupsEditor.xaml.cs also omitted missing rows while retaining their MACs. Both editors now display unavailable selections and require explicit removal or a refreshed device before save. A known offline device still has a normal row. A changed group policy revision still prevents a stale web save.
- Services/DatabaseService.cs and MainWindow.Web.cs used the same span number with different endpoints. A request for dates 366 days apart was permitted while empty hour generation stopped at 366 inclusive days. Both now share the existing API limit of 367 calendar dates inclusive. Rows beyond that endpoint remain rejected by the API.
- The distinction between a filtered export and all database history remains important. No automatic increase in the remote request or response caps was introduced. Test fixtures in Tests/Views cover the row limit and failure recovery.

# 1.0.68 findings

- P2 · Services/DatabaseService.cs and MainWindow.Reports.cs. Selecting only rows starting during the period excluded a prior-day connection from the table while duration still included it. Select overlapping sessions and retain original session values. Reject reversed desktop date ranges before export. In MainWindow.xaml.cs only actual report tab changes reset the report selection.
- P2 · MainWindow.Web.cs, Services/LanDashboard.cs, Services/ReportNumbers.cs, Web/dashboard.html and Services/ReportWorkbook.cs. Browser numbers above the safe integer limit were rounded before export. Encode only unsafe Int64 values as decimal text on report responses, use integer sums in the browser and preserve XML whitespace. CSV protects formula prefixes and retains quoted newlines. Metadata is exportable but cannot cause hidden matches. A vanished selected device invalidates results. Stale workbook responses are discarded.
- P2 · MainWindow.DeviceTransfers.cs. Profile application reloads the two DNS text fields. Reject web profile operations during a local DNS draft. Tests also cover a reverted password edit and opening the group editor between preview and apply.
- P2 · Engine/NativeClassifier.cs. Requesting child termination did not itself wait for exit. Bound that wait on the background worker and release both owned pipes. Preserve asynchronous disposal on the packet path. No conclusion about a Windows kernel crash or a physical adapter follows from these tests.

# P2 follow-up on audit/resources-68

- P2 rollback. Tests/Views/DeviceSyncChecks.cs denied replacement of the fixture settings and quota files. Both successful retries and failed saves preserved expected runtime state and disk contents. The first failure was in the fixture's exception filter.
- P2 resources. Tests/Views/ResourceChecks.cs sampled process handles, GDI and USER counts and memory on a disposable Windows runner. No monotonic increase was observed over two minutes. This cannot establish multi-hour service stability or detect a driver fault. No network adapter, service or firewall was changed. See TEST_REPORT.md for exact data.
- P2 profile. Browser transfer uses the original file and a server preview ticket so large counters survive JSON import. Cross-session preview rejection and re-confirmation after access changes were checked separately. Continue actual mobile and native-device verification in an isolated environment.

# 1.0.67 findings

- P1. Hotspot configuration and session-limit edits were missing from the dashboard. Commits 15579f5 and b4a8cb0 share validation, use current-user DPAPI, require an administrator password, and reject stale route tokens and desktop drafts. No saved password is included in dashboard state. Zero disables the Wi-Fi session limit only. Recheck the current limit and monitor when dispatching a queued stop. See MainWindow.HotspotSettings.cs, MainWindow.Session.cs, MainWindow.Web.cs, MainWindow.xaml.cs, Services/LanDashboard.cs and Web/dashboard.html.
- P2. 467a0a7 unifies domain ranks in Services/DatabaseService.cs. MainWindow.Reports.cs uses the whole reporting period for unfiltered domain counts when the 10,000-row page is full. The export uses the visible ranking. Text filters remain bounded and show this scope. Test 10,003 rows in Tests/Views/StorageChecks.cs.
- P2. 70dc631 shares health sampling between WPF and the admin dashboard, coalesces quick checks and limits the network diagnostics returned by that command. The certificate endpoint sends only a public X.509 certificate. Compare its SHA-256 fingerprint with the PC through an independent channel. No trust settings change. Network review commands navigate to existing controls after authentication. They cannot confirm the local action or alter sharing. See MainWindow.Maintenance.cs and MainWindow.Web.cs.
- P3. f227397 fixes the settings tab indices after Notifications moved the Web and Privacy entries. Ctrl+K in Web/dashboard.html supports pages, reports and devices. Client accounts have no global lookup.
- P2. 3357fa1 bounds classifier input writes as well as reads, cancels stalled pipes, completes the queue and drains a single background worker without blocking the capture thread. Tests/Program.cs uses isolated child processes and a missing-helper fixture. No hardware fault or kernel crash was reproduced.

# 1.0.66 audit findings

- High priority dependency. NuGet reported GHSA-2m69-gcr7-jv3q on SQLitePCLRaw.lib.e_sqlite3 2.1.6. Microsoft.Data.Sqlite 8.0.34 now resolves native 2.1.13. The repeat transitive scan reported no known advisories from the configured feed. Migration tests and native publishing remain release gates.
- Access and loss prevention. Web imports must preserve current approvals by default. Only a reviewed trusted file can grant new approvals. Credentials, web accounts, Wi-Fi password and local bindings stay on the host. MainWindow.DeviceTransfers rejects stale state, competing desktop drafts, active sharing and replay. JSON backup downloads stay binary in the browser to avoid rounding 64-bit counters. The desktop's traditional trusted-file approval prompt remains explicit.
- Counter integrity. Backups previously could reuse session usage across sessions. New exports include the accounting session key. Legacy backups lacking it cannot prove the session and start session usage at zero. Full-month group contributions matching old calendar counters follow the import. Custom cycle totals and separately reset contributions cannot be inferred from calendar totals.
- Database and privacy. A scoped request used to fetch several unrelated reports. MainWindow.Web now selects the requested category. History changes use a bounded review, administrator reauthentication and a transaction. Range deletion keeps a local snapshot. Existing snapshots may still contain older history. No automatic removal of user backups was introduced. Receipt-less or ambiguous staging directories remain for manual review.
- Site requests. The SQL query already used descending time. WPF could retain a prior status ordering. MainWindow.Reports now selects the full UTC instant and ID on entry and explicit refresh. Blocked is the strongest label for correlated signals within one attempt, with no sort priority over a later request.
- Resource audit. Kestrel limits, an exclusive transfer gate, dispatcher validation, expiring reviews and bounded report output limit pressure. Full registry serialization and import still touch the UI thread. Benchmark large real profiles and monitor handle counts before moving I/O away from the single writer.

## P4 feasibility and sequencing

Keep the Windows desktop host as the current owner. The web UI is already a practical cross-platform client. WPF, Npcap, WFP, ICS COM, WinRT hotspot controls and Task Scheduler require Windows. Replacing the host on a different OS would require tested implementations for each OS and a new installer. Quota, grouping and report tests are reusable.

For a future opt-in service, first move typed snapshot reads and policy edits behind a serialized in-process interface. Keep the existing EngineLease exclusive across desktop and service. Separate interactive tray, account sign-in, Wi-Fi credential protection and installer prompts from the traffic writer. A Windows service must establish a restricted local IPC channel with explicit authorization per command. Do not assume a service identity can read user-scoped DPAPI values or control a WinRT hotspot in session zero.

Test migration on disposable profiles by stopping the writer, flushing reports, recovering pending journals and copying one consistent SQLite and meter snapshot. Validate device approvals, quota periods, groups, session counters and schema before switching owners. On failure release the lease and restore the original writer and verified snapshot. Require kill/restart, double-start and rollback tests before offering a service. No service or schema cutover ships in this release.

The six missing web controls have separate prerequisites. Protect credential edits without echoing secrets, scope total session quotas to hotspot mode, require confirmation and rollback for DHCP repair and routing reset, protect local certificate and firewall administration, then add web command search. The initial listener and tray activation remain local.

# 1.0.65 audit findings

- P1. One drain timestamp assigned earlier traffic to the next day. A UTC hour can contain a local date boundary. Split client counters by local date and UTC hour under the capture lock, store a sample time in each new report row, and continue reading older rows without that field. Finish the old cycle before carry. Compare non-first group seeds with the same time bounds in SQLite and memory. Reset and rollover now use the paired meter save.
- P1. Two places calculated post-quota speed. Use one limit calculation and preserve a lower individual cap. Real throughput also depends on capture, timer latency, TCP and WFP packet drops.
- P1. Global website targets could retain a private DNS answer even though scoped DNS learning excluded it. Reuse the public destination filter for caches and target installation. Local DNS name policy still applies. Shared public CDN addresses can affect unrelated hosts.
- P1. A second account editor could undo a disable. Require an account revision and recheck session validity on the desktop dispatcher before password or account persistence. Stale forms reload the list without resubmission. A listener restart deliberately invalidates sessions.
- P2. Missing web controls now reuse group and Windows preference logic. A reset changes the group revision. Removing a group drops its archived cycles and keeps device policies. Assigned profiles cannot be deleted. Only administrators can reset, delete or change host preferences. Icon fetching requires confirmation when enabled.

Outstanding risks include packet loss before checkpoint publication, real capture overhead, shared IP filtering, unsupported encrypted names and the lack of full physical restart and upgrade evidence.

# RoutePilot audit

## 1.0.64 findings

- P1. Windows could reject the local address supplied to arp.exe. AdapterNeighbors reads the IP Helper IPv4 table using the interface index and checks all configured IPv4 networks. Neighbor cache entries may outlast connectivity. Filtering does not change access permissions.
- P1. Session bytes used to commit before the saved report checkpoint. PendingReports now includes optional session deltas keyed by session ID and MAC. A legacy batch has already charged the session. Failed session lookups still report an error and can leave a session short. Samples lost before the checkpoint remain outside crash recovery.
- P3. Pixel widths could survive a resize and grouped grids could leave unused space after a tab switch. The regression check compares the occupied width with the viewport. Long free-form cell text can use ellipsis and a tooltip. Replacement collections now carry forward WPF sorting until the view is hidden.

## 1.0.63 findings

- P1. A process stop after saving engine counters could leave quota data behind. MeterCheckpoint stages two snapshots before a directory rename. Startup completes remaining moves under the single-instance lease before loading either store. Unpublished files are ignored and replaced on the next save.
- P1. Usage reports previously lived in memory for up to ten seconds. The saved quota snapshot now carries the pending rows. One writer has one outstanding batch. SQLite records its ID with its rows in one transaction. Replaying the same saved batch after a restart has no effect. This assumes the matching database and state files. It cannot repair unrelated historical backups.
- Open. Session rows still update independently. Samples lost before publication, disk failure, power loss and hardware throughput remain outside these test results. Check UI latency on slower disks because both staged files are flushed.

## 1.0.60 findings

- P0. New and reset hotspot selections included a common prefilled password. MainWindow.xaml.cs now uses an empty password and checks for blank input. The existing DPAPI load path remains intact. Users who kept the old shared value should replace it. The application does not rotate saved credentials automatically.
- P1. Device updates refreshed a subset of browser fields and could overwrite a newer policy. MainWindow.Web.cs, Services/DeviceEdits.cs and Services/LanDashboard.cs check a per-device revision and local unsaved edits on the dispatcher. Policy revisions protect groups and profiles. Missing devices and outdated edits return 409. Previously open browser tabs must reload after the upgrade. Role checks run before conflict checks. A desktop group editor blocks remote group saves until closed.
- P1. A simulated 409 revealed an empty follow-up body. The endpoint requires a state action. The browser now requests the state once and retains the pending values.
- P1. Web/dashboard.html updates existing cards and open details using device keys, preserves edits, removes deleted devices and skips overlapping polls. The visible Devices panel requests a compact snapshot every three seconds after the previous request completes. This skips unrelated report, website and network queries. The 30-day detail report loads when opened. Live values refresh separately. Conflicts require manual review. Drafts last for the current page only.
- P1. A large transfer could generate a late near-limit warning after exhaustion. Engine/QuotaWarnings.cs and MainWindow.xaml.cs now separate 80% and 90% warnings from the monitor's exhaustion event. Equivalent limits keep the previous warning state. Limits that would truncate to zero bytes are rejected.
- P1. Unitless stored quotas were enforced as GB while warning calculations and editor defaults could use MB. QuotaState.UnitFor matches existing enforcement for stored limits and defaults a new editor to MB.
- UI. The 8-pixel strip placed the caption above it. MainWindow.xaml, GroupsEditor and dashboard meters use a centered 30-pixel track. Green #176648 below 50%, orange #C3782D below 80%, then red #AE445A. The no-limit monthly fallback remains.
- Remaining risk. Verify a crash between separate engine, calendar and report writes. Physical throughput, reboot, packet filtering and update behavior require isolated Windows hardware. No claim of a complete code audit.

## Baseline v1.0.56

The previous release has a separate allowlist. Desktop and web share SaveDeviceAccess. Missing decisions do not authorize a device from its history. The new desktop review filter and shared quota display still need browser coverage.

SessionOptions and EngineSettings already default to 10 idle minutes. The browser already uses password-manager autocomplete, HTTPS cookies with HttpOnly, Secure and SameSite Strict, explicit persistence and /resume. Background polling should not count as user activity. The default admin password was prefilled at first enablement. API requests were validated before dispatch but could wait behind other WPF work after session revocation.

Keep ICS and firewall changes confined to controlled Windows tests. Confirm real forwarding, DHCP, shaping and blocks with physical clients before calling them verified.

## Deletion ordering

Device and bulk deletion previously removed SQLite data before persisting access revocation. A blocked access-file write could leave a missing record with old permission. TrafficEngine now saves revocation before calling SQLite and restores the prior list when the SQLite transaction fails. Injected storage and transaction failures passed in TrafficChecks. A power interruption between separate files still needs testing. This does not make the files and SQLite a single atomic transaction.

## Web access in 1.0.57

The dashboard now requires a locally chosen first password. A saved factory password leaves the listener offline until an administrator replaces it. Other saved custom credentials remain usable. A live-session check runs again on the desktop dispatcher before the requested device action or client query.

The admin session editor and local settings use SessionOptions. Idle timeout defaults to 10 minutes. Saving through the dashboard requires the current password. Unsaved local policy edits prevent a remote overwrite. Successful changes end all sessions. Check real browser restart and unattended cookie expiration next.

The dashboard now shows previous approvals for manual review and distinguishes group allowances from individual quotas. Polling can lag a desktop action. Verify full event propagation with two independent clients before marking parity complete.

## Access recovery after 1.0.57

A malformed or locked access file could leave permissions from the older traffic snapshot active. Both interfaces now see denied access in that case. An independent-access marker distinguishes saved modern snapshots from legacy migration. A valid empty list is authoritative. Before the first marked save, an unmarked old snapshot whose independent list has already disappeared remains indistinguishable from a legacy install. Keep backups and review old permissions manually.

## Interrupted import recovery

Device imports now capture the previous quota, traffic and access files under the app data folder. Full profile imports include engine settings. The pending folder is published after flushed copies and a matching pending receipt. SQLite records completion in the same transaction as the device rows and website rules. Startup checks this before creating the window or offering either interface. Uncommitted changes are rolled back. Missing original files return to absent. A committed import retains its permissions even if cleanup was interrupted. A mismatched receipt prevents startup and leaves evidence for recovery. Back up the application data directory before investigating any mismatch.

The journal protects against process interruption. It does not guarantee durability against physical disk failure. Incomplete staging or retired folders can survive a crash and may contain policy data. Review conservative cleanup with the retention task. The web does not yet accept import files.

## Saved routes and connection status in 1.0.59

Windows can keep an ICS pair configured after losing a link. RoutePilot now checks live interface IDs and link state in the background when reporting the pair. Cleanup still queries the configured pair so a disconnected cable does not prevent stopping sharing. The indicator does not guarantee Internet reachability.

Delayed automatic startup previously showed Off in the UI. Desktop and web now distinguish retry waits from an active start. Cancelling a wait saves ResumeSharing=false without changing the user's long-term restore preference. A stale browser action could previously target an identically named replacement adapter. Start, stop and cancellation now check a route token in addition to existing role and operation checks. Reload old browser tabs after updating. Status polling on other dashboard tabs updates the header without rerendering forms.
