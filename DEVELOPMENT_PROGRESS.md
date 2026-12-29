# Updater and site history for 1.0.44 on feature/advanced-updates

1.0.42 published. Verified 63,780,323 bytes and SHA-256 3c178f52fec08794d6c671d67220cf163ab1336eed6816cbc795f74566e86ef1. Main checks 52483351552 and 52483351610 passed.
1.0.43 candidate f070356, Windows 52483724173. Confirm before promotion.
1.0.44 includes history 65b7584 plus optional startup download, protected pending receipt, offline hash verification, clickable notice under brand, adaptive size and speed, whole-second ETA. Manual install only. Validate combined branch before publishing. No real network or installer launch tests on user devices.

# Site request history on feature/advanced-history

Based on f070356, which resolves the WPF Application ambiguity in 43. Status colors, filters, event IP migration and CSV. Preserve legacy grid order. Browser test covers 1,000 rows and combined filters. Verify Windows before release.

# Access control work on feature/advanced-roles

- 1.0.41 published. Windows 52481947979 and release 52481947871 passed. Downloaded 63,793,647 bytes. Verified tag, SHA256SUMS and SHA-256 526eac88cffa54b6768fdc59eb447d9544550670757b5a9c0b912500198fd3fc.
- 1.0.42 7532730 passed Windows 52482158504 and advanced main. Verify runs 52483351552 and 52483351610 and installer before promoting 43.
- 1.0.43 adds optional accounts, server authorization, client isolation, revocation, audit events, browser session binding, web group/profile editing with stale-write rejection. Corrected double read of test response. Local Chromium simulated HTTPS passed for all roles, group submission, logout, reload and remember me. Layout passed at 320, 360, 390, 768, 1366 and 1920. Next verify updated Windows CI before release.



Base c0921c5 (1.0.38). Work from the original 1708-line Arabic brief in /workspace/scratch/advanced.txt. Do not change real networks during tests. No standalone NAT or site speeds. Feature branches only until all relevant Windows checks pass. The main push publishes automatically. Check origin/main, latest release, tags and concurrent work before moving main. Commit author Ahmed Elshafey.

## Checkpoint on feature/advanced-sessions

- 1.0.39 f739d25 published and verified. Core assembly and engine ownership guard, gateway recovery opt-in, quota accounting, timing and DNS. Windows run 52453521401. Simulation of four flows over 60 seconds admitted 6,003,750 bytes against 6,000,000 requested. This measures the policy algorithm only.
- 1.0.40 a090855 published and verified. GroupsWindow, GroupPolicies, MainWindow.Groups, shared counter in L2 monitor, full backup and status in dashboard. Windows run 52454576567. Group movement, rollover, profiles, concurrency and editor tested.
- 1.0.41 b33de2d on main, Windows branch check 52455189465 passed. MonitorWindow, NetworkHealth and InterfaceInventory, IP events and alarms. Passive by default. Explicit ICMP and DNS checks stop with the window. Outage history is scoped to observed sessions. Confirm main runs 52481947979 and 52481947871 and verify installer against manifest.
- 1.0.42 5b05d25 session implementation in EngineSettings, LanDashboard, MainWindow.Web, XAML, dashboard.html and WebChecks. Windows 52455539464 passed HTTPS cookie and CSRF checks, activity and expiry, 96 WPF cases and upgrade preserving 5 fixture files. Local Chromium with simulated HTTPS verified reload, tab reopen, full browser restart, remember username, logout and password masking. Current revision adds docs. Next check branch CI and publish independently if no newer changes.

## Seven workstreams

Estimates are scope estimates, not hardware validation. No live network, service deployment or user device reboot tested.

1. Stability & architecture ~30%. Continue safe hybrid service design, lifecycle, diagnostics and IPC. WinRT and ICS still use the interactive user. No service is installed. Further regression and benchmarking needed.
2. Administration ~50%. Monthly groups, caps, carry, extra, IP inventory and monitoring implemented. Remaining custom cycles, expiry/throttle, schedules and filtering in profiles, history and diagnostics.
3. Advanced networking 0%. DHCP coexistence, optional QoS and priority, WAN failover and topology. Do not compete with Windows DHCP.
4. Access ~35%. Sessions and scoped accounts implemented. Portal and vouchers pending.
5. Integration ~5%. Backups now cover groups. Automation, Telegram, API, search, approvals and recovery pending.
6. Reports ~15%. Status and IP history implemented. Favicon cache and analytics pending.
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
