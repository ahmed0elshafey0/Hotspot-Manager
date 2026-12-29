# RoutePilot · verified v1.0.46

Last implementation commit 2b18fe291b671ea262678569a0d4f733760e3f36 on main and feature/advanced-icons. Base c0921c5 (v1.0.38). Latest checkpoint branch docs/advanced-1046. Full Arabic requirements at /workspace/scratch/advanced.txt. User's follow-up for whole-second ETA, adaptive rates and a persistent verified update notice shipped in 1.0.44. Arabic summary in /workspace/RoutePilot-Advanced-AR.md.

## Published upgrades

- v1.0.39 f739d25 · 63,773,219 bytes · SHA-256 e03b2b1be907e9575b7f6f84b9877c021eff25eea503a8d8ef5bb8c4a3370ce8 · Windows 52453521401
- v1.0.40 a090855 · 63,771,083 bytes · SHA-256 8fc33ac3a1b40316a0decbfec046089495fc1d5902c4e3f09d77089c6b3e66dd · Windows 52454576567
- v1.0.41 b33de2d · 63,793,647 bytes · SHA-256 526eac88cffa54b6768fdc59eb447d9544550670757b5a9c0b912500198fd3fc · Windows 52481947979
- v1.0.42 7532730 · 63,780,323 bytes · SHA-256 3c178f52fec08794d6c671d67220cf163ab1336eed6816cbc795f74566e86ef1 · Windows 52483351552
- v1.0.43 f070356 · 63,818,580 bytes · SHA-256 23cf3665bb0ec0b9b39e8108b120b48be88eee640fab86477d8fa2cefec5cf38 · Windows 52483724173
- v1.0.44 741546b · 63,804,508 bytes · SHA-256 c313142d2d22bed701ae62e429a6077cc78f8e457982e9efb0de54175a893329 · Windows 52484728552
- v1.0.45 4748c99 · 63,801,713 bytes · SHA-256 38149a5bb986e74cee1dc3cb82559bad25f81b495452fbcdb187c7a4ec1e79fe · Windows 52486562206
- v1.0.46 2b18fe2 · 63,841,388 bytes · SHA-256 d8a641117ce7c4987fc65f7b7aa1f1991da95243d348ea5e644541392615ca8f · Windows 52486751071

The installer and manifest were downloaded from the public latest release at each step. Checked tag commit, bilingual notes, byte count and SHA-256. Main CI and publication runs for 44 were 52486037136 / 52486037088, for 45 were 52487313305 / 52487313349 and for 46 were 52488369655 / 52488369645. All passed. Superseded branch dispatches without jobs are not release evidence.

## Implementation and tests

- 39 and 40. Engine/RoutePilot.Core, ownership lease, opt-in gateway recovery, accounting timing, safer DNS chains, GroupPolicies and GroupsWindow, shared monthly allowances and backups. Simulated four flows over 60 seconds admitted 6,003,750 bytes against a 6,000,000-byte target.
- 41 and 42. MonitorWindow, InterfaceInventory, NetworkHealth, IP changes and alarms. Optional checks stop with the window. LanDashboard, MainWindow.Web, EngineSettings and Web/dashboard.html support session cookies, optional persistence, activity and expiry.
- 43. DashboardAccount, DashboardAccounts and DashboardPolicyEdit. Existing admin, optional operator, viewer and isolated client. Credential changes revoke sessions. Stale group writes are rejected. Original failed double-read fixture and ambiguous WPF Application reference corrected.
- 44. DatabaseService and MainWindow.Reports preserve historical IP when observed. Status colors distinguish DNS and rule evidence. Theme checks updated for named colors. MainWindow.Updates and GitHubUpdateService use opt-in startup downloads and a protected receipt. Tests cover units, 25-hour ETA, offline restore, SHA-256 mismatch, notice and About navigation. Confirmation remains mandatory before stopping sharing for installation.
- 45. MonitorWindow, MainWindow.Monitor, TopologyWindow, MainWindow.Search, SearchWindow and web Routing. No probing for logical map. Ctrl+K searches recent domains and configuration. Windows search, selection, filters and zoom passed.
- 46. Services/SiteIcons, Controls/SiteIcon, WPF domain templates, web and IconChecks. Direct HTTPS disabled by default. No icon aggregators. IPv4 pinning, no redirects and bounded PNG or PNG-in-ICO. Tested 32 concurrent requests, cached restarts and stale fallback with synthetic images. Local Chromium checked CSP, lazy images, deduplication and globe fallback without browser requests to external hosts.
- Cumulative Windows branch 52486751071 passed 96 WPF cases, loopback HTTPS, auth boundaries and installer fixture preserving five files. Real launch and driver hooks excluded. Chromium simulated browser restart, logout and multiple roles. Layout checked at 320, 360, 390, 768, 1366 and 1920 with both languages and four themes. Three local synthetic runs at 1366px with 500 devices and 1,000 rows measured median initial device DOM and draft edit 360.1ms, report paging and search 399.6ms, map and filter 187.1ms. These are browser measurements on this runner.

## Next actions

No implementation left running at this checkpoint. Fetch origin/main and inspect latest tags, GitHub Actions and active jobs. Start a new feature branch from the actual main head. Next focus on the independent Windows host boundary, beginning with read-only capability tests for service versus interactive sessions on an isolated Windows VM. Preserve the single engine guard. Keep all optional network changes off, do not change a real network, add per-device approval and custom quota cycles in separate tested increments. No independent NAT or per-site speed limits. Use the authorized author Ahmed Elshafey. Main publishes automatically. Require passing Windows checks on the exact candidate, verify current main before promotion and verify the public installer after publication. No force pushes.

## Seven workstreams

Estimates are scope estimates, not hardware validation. No live network, service deployment or user device reboot tested.

1. Stability & architecture ~30%. Continue safe hybrid service design, lifecycle, diagnostics and IPC. WinRT and ICS still use the interactive user. No service is installed. Further regression and benchmarking needed.
2. Administration ~50%. Monthly groups, caps, carry, extra, IP inventory and monitoring implemented. Remaining custom cycles, expiry/throttle, schedules and filtering in profiles, history and diagnostics.
3. Advanced networking ~15%. Passive logical map. DHCP coexistence, optional QoS and priority, WAN failover and optional discovery pending. Do not compete with Windows DHCP.
4. Access ~35%. Sessions and scoped accounts implemented. Portal and vouchers pending.
5. Integration ~15%. Backups include groups. Ctrl+K in MainWindow.Search and SearchWindow indexes devices, rules, settings and the latest 1,000 request domains. Automation, Telegram, API, approvals and recovery pending.
6. Reports ~35%. Status and IP history implemented. Opt-in icon cache verified with synthetic fixtures. Analytics pending.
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
