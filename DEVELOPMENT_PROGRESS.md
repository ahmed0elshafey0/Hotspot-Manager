# Secure browser sessions — development checkpoint

Based on b33de2d, feature/advanced-sessions. Session options persisted in EngineSettings. LanDashboard secure browser cookies bound to client address, server expiration, explicit activity and revocation. Browser checks passed locally at six widths. Next: verify Windows HTTPS tests and dashboard session settings. Roles not yet implemented.

Monitor check 52455002171 passed core tests but WPF temporary build required x:Name on local Sparkline controls. Corrected. Next verify branch Windows workflow, older groups candidate and main release.

# Advanced monitor branch

Based on a090855. M2 interface inventory, IP change events, duplicate address alerts, monitor graphs and redacted diagnostics. Active probes default off and require an explicit click. No physical network tests. Verify Windows CI before integration.

# Advanced development — 1.0.40 candidate

Base 1.0.39 f739d25. M1 stable subset passed 52453521401. M2 groups and speed profiles, monthly shared allowances, renewal, carry, temporary additions, user interface and profile import on feature/advanced-groups. Next verify CI and 1.0.39 publication before considering an independent groups release. Not the full M2.

# Advanced groups validation

Based on 5aeee25. 52454058489 identified a dashboard variable collision. Renamed the binding, added browser group fixtures and reran local Chromium widths and login flows successfully. New shared packet counter prevents waiting for the two-second periodic UI sample before enforcing an exhausted allowance. Next gate is Windows CI for 1.0.40.

# Advanced group work in progress

feature/advanced-groups builds on f739d25. M2 started. Engine/GroupPolicies, GroupsWindow, MainWindow.Groups, metering, web group summary and tests. Test new groups and renewal before integration. Monitor active quota reconciliation and membership changes. Do not merge as 1.0.39.

# Advanced Network Management — checkpoint 1

Baseline v1.0.38 c0921c516fcbdfa0ba7f4de77ab692ec6b68aa9f. Branch feature/advanced-stability. Read the 1708-line brief in /workspace/scratch/advanced.txt before continuing. Last commit via git log -1. No changes to a live network. Keep new network controls opt-in, no separate NAT or site speeds. No main push until stable and tested. Estimate by completed scope, not time.

1. Stability & architecture (in progress, 25%). Engine/RoutePilot.Core.csproj separates backend from WPF and is used by TrafficChecks. App and EngineLease prevent duplicate hosts across sessions. Session/MainWindow, EngineSettings, EthernetAddressService, UiLanguage implement optional gateway recovery on validated Windows-only address drift. TrafficEngine, NetworkPolicy and AppDnsTracker address duplicate quota baselines, measurement clock, rate budgets, out-of-order aliases and YouTube. Tests/Program.cs and Tests/Views/Program.cs cover these. Pending CI, service host and recovery lifecycle, further enforcement and performance work. Keep ICS/WinRT in the interactive host while service support is unproven. No installed service yet.
2. Administration (0%). Groups, profiles, shared and advanced quota, IP management, monitor and diagnostics.
3. Advanced networking (0%). Optional DHCP, QoS, priority, WAN failover and topology.
4. Access (0%). Captive portal, vouchers, clients, user roles and persistent secure dashboard sessions.
5. Integration (0%). Automation, Telegram, REST, search, approvals, diagnostics and backups.
6. Reporting (0%). History status, local favicon cache, analytics, search.
7. Integration (0%). Desktop/web, localization, performance, security, tests, documentation, release verification.

97c86a1 passed core checks. Run 52453330797 hit a CS0136 test variable collision, renamed in this revision. Candidate 1.0.39 adds long-interval capture checks. Next: inspect Windows workflow for branch HEAD. Resolve failures, test upgrades from 1.0.38, and continue gradual separation. Local Linux cannot validate Windows services, UAC, NICs or WFP. No new release yet.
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
