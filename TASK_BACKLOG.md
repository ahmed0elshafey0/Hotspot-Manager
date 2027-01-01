# DHCP and DNS review · 1.0.77

Verify physical DHCP recovery, lease acquisition, mobile import/export, native capture and driver performance, accessibility, route recovery and upgrade/rollback. Keep remote routing reset disabled until independently validated.

# Report cancellation after 1.0.75

1.0.76 covers obsolete report and export cancellation. The plan still tracks ongoing source review, physical phone import and export, native Windows accessibility and capture/driver resource checks, routing recovery, and the final upgrade and rollback review. Remote DHCP repair and routing reset depend on verified recovery.

# Resource shutdown review after 1.0.74

The 1.0.75 source review covers DNS, classifier shutdown order, dashboard disposal and monitor resources. Native driver shutdown, physical Windows recovery and physical mobile tests remain open. Remote DHCP repair and routing reset remain local operations.

# Software follow-up after 1.0.73

1.0.74 covers shared Excel text handling and browser keyboard focus for device details. Keep physical mobile, native capture and recovery, native assistive tech and final regression open. Remote repair and reset depend on verified recovery. Continue code review when a concrete software issue appears.

# Software follow-up after 1.0.72

1.0.73 adds report pagination focus and accessible names, settings search focus, detached icon cleanup and a NuGet advisory scan. Keep the physical mobile, native capture, assistive technology and final regression items open.

# Verified 1.0.72 · docs/verified-72

[Release v1.0.72](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.72), main and audit/regression-72 matched [de693dbd8ce2acb532ef32bc2e2756a5ef64e0bf](https://github.com/ahmed0elshafey0/Hotspot-Manager/commit/de693dbd8ce2acb532ef32bc2e2756a5ef64e0bf). [Branch Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52951335911), [main Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52951838047) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52951837936) passed, including the Windows checks for duplicate HTTPS binding, network review authentication and synthetic overview commands.

Downloaded Setup_1.0.72.exe measured 62,159,554 bytes. SHA-256 db5477a041a06bb8dfc59e1e75745d7df44f00fb36a5debd1c42cd80e41eef40 matched SHA256SUMS.txt and the GitHub asset digest. A post-release simulated API 403 resolved the real public 1.0.72 page, installer size and identical digest. No local installation.

# 1.0.72 acceptance review

17 of 22 closed. Five areas reviewed in automation. The older entries below describe earlier milestones.

1. Rehearse draft recovery on physical mobile and Windows. Keep remote repair and reset disabled until isolated failure recovery is proven.
2. Compare busy blocked and mixed periods on physical mobile with Excel and CSV. The 10,000-row regression now covers a hidden older block.
3. Verify native driver resource release on hardware after the simulated cancellation and lifecycle checks.
4. Run Narrator, keyboard, physical touch and Windows high contrast after the automated language and theme matrix.
5. Complete isolated power, crash, cable, real traffic and installed migration tests. Leave scheduling unchanged.

## Needs Real Testing

Use an isolated Windows lab. Check cable loss and reconnection, sleep and hibernate, reboot and process termination with active ICS, adapter replacement, partial DHCP and reset failures and rollback. Compare Npcap and WFP handle counts and WAN rates with independent measurements under simultaneous client load. Collect a redacted crash dump if a crash recurs. Check an installed upgrade and downgrade with drivers and a disposable migrated profile. Verify physical phone uploads, large exports, keyboard focus, Narrator, Windows high contrast and touch in both directions and four themes.

# Verified 1.0.71 · docs/verified-71

[Release v1.0.71](https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/tag/v1.0.71) and main matched afe636a5e8ce2146b5bae1d09a088efa8805f3b4 from audit/import-drafts-71. [Branch Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52946341994), [main Windows](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52946915060) and [publication](https://github.com/ahmed0elshafey0/Hotspot-Manager/actions/runs/52946914986) succeeded. Downloaded Setup_1.0.71.exe was 62,129,182 bytes. SHA-256 304679fcdeb49ce5e30e715d0a173a773cff2ed762a521501d87e63c7f6f0518 matched SHA256SUMS.txt and GitHub's asset digest. No local installation.

# 1.0.71 review

17 of 22 complete. Detached drafts, independent backup byte boundaries and report detail limits have automated coverage. Continue with physical mobile import recovery, large report responsiveness, safe local route recovery, native capture cleanup and assistive technology. The entries below retain earlier milestones.

# Audit tasks

Count only completed items with evidence. Split tasks as evidence emerges. Each feature requires shared logic, desktop and web behavior, live synchronization, authorization, regression checks and matrix updates. Avoid changes to working behavior outside each fix.

- [x] P0 Remove the prefilled Wi-Fi hotspot secret on fresh setup and routing reset. Preserve protected custom credentials.
- [x] P0 Remove shared default credential, enforce consistent new password rules, preserve existing custom login.
- [x] P0 Revalidate queued dashboard commands against live session and host state.
- [x] P0 Test removal with failed access writes and failed SQLite transactions.
- [x] P0 Check stale copies and recovery after interrupted imports.
- [x] P0 Verify route startup, adapter changes, DHCP, gateway and firewall cleanup without modifying a live user's network.
- [x] P1 Match device permission review and shared quota indicators on both surfaces.
- [x] P1 Refresh the browser access switch when device data changes.
- [x] P1 Synchronize remaining device policy and connection changes without overwriting edits.
- [x] P1 Verify metering, calendar boundaries, shared quotas, alerts and crash recovery. Threshold and jump tests added in 1.0.60. 1.0.63 covers interrupted file promotion, report replay, rollback and leap-year renewal. 1.0.64 covers reconnects and SQLite rollback of usage batches with session deltas. 1.0.65 verified the collector across midnight and reset with pending data, day-15 reconciliation and replay.
- [x] P1 Validate WAN shaping, concurrent clients, upload and download accuracy. 1.0.65 verified concurrent and simulated duplex budgets. Hardware measurements remain in final regression.
- [x] P1 Review DNS, TLS, QUIC, IPv6, application matching and timed rules, including false positives. 1.0.65 covers private DNS answers, synthetic packets and scoped rule boundaries. Live encrypted traffic remains unverified.
- [x] P1 Share session policy editing and invalidate sessions on save.
- [x] P1 Verify tab reopen, persistence across restart and concurrent account changes on both surfaces. 1.0.65 covers HTTPS tab and listener restart, settings reload, account conflicts and queue expiry. Check physical Windows restart in final regression.
- [ ] P2 Fill device management, profile, group and desktop settings gaps. 1.0.66 implements device and profile transfer, review, deletion, both resets and startup preferences. 1.0.67 adds hotspot credentials, Wi-Fi-only limits, public certificate download, health and local network review. Full profile dispatch, foreign-session rejection, held-file rollback and mock mobile upload passed. 1.0.68 guards active DNS drafts and adds open-editor and routing revision checks. 90e0549 preserves missing member selections during refresh. Run 52927962656 covers group navigation conflicts. Check physical mobile recovery after detached conflicts. Remote DHCP repair and reset remain open.
- [ ] P2 Match report scopes, export formats, icons, status and history controls. 1.0.66 adds scoped queries, chronology, hourly rows, filtered XLSX and history tools. 1.0.67 verifies the leading rank beyond the detail cap and shared ranking exports. 1.0.68 adds date shortcuts, category filters, cross-midnight sessions and exact exports. Chromium and Calc round trips passed. 90e0549 covers the 367-date inclusive boundary and workbook row cap. Run 52927962656 covers the workbook byte limit. Compare busy filtered periods and exports on physical mobile browsers.
- [x] P2 Audit retention, query cost, backups, orphaned import folders, migrations and data minimization. SQLite fixtures, scoped deletion and timing results are in TEST_REPORT.md.
- [x] P2 Verify updater resume, integrity, setup, upgrade and uninstall. Hosted no-driver fixture 52780359260. Physical rollback and Windows elevation remain in final testing.
- [ ] P2 Audit source files, resource disposal, dependencies and long-run performance. 1.0.66 updates the vulnerable SQLite dependency. 1.0.67 bounds classifier I/O and tests cancellation. Run 52841008451 sampled 1,543 state reads over two minutes. 1.0.68 checks process exit and pipe handles. Two-hour run 52899110901 measured 9,030 simulated capture cycles. Continue source and dependency review and verify native driver shutdown on hardware.
- [ ] P3 Verify responsive layout, keyboard, empty and error states, RTL and themes. Six viewport widths and both directions passed Chromium. 1.0.67 adds Ctrl+K search. Check high contrast, screen readers, keyboard focus, groups and site matches and physical touch devices.
- [x] P4 Evaluate missing functionality and service isolation, migration and cross-platform feasibility. See AUDIT_REPORT.md for the boundary and migration decision.
- [ ] Final regression and evidence review, document hardware limitations and retire schedule when done.
