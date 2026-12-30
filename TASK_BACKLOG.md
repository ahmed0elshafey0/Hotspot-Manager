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
- [ ] P1 Verify metering, calendar boundaries, shared quotas, alerts and crash recovery. Threshold and jump tests added in 1.0.60. 1.0.63 covers interrupted file promotion, report replay, rollback and leap-year renewal. 1.0.64 covers reconnects and SQLite rollback of usage batches with session deltas. Next verify the collector across midnight and manual resets.
- [ ] P1 Validate WAN shaping, concurrent clients, upload and download accuracy.
- [ ] P1 Review DNS, TLS, QUIC, IPv6, application matching and timed rules, including false positives.
- [x] P1 Share session policy editing and invalidate sessions on save.
- [ ] P1 Verify tab reopen, persistence across restart and concurrent account changes on both surfaces.
- [ ] P2 Fill device management, profile, group and desktop settings gaps.
- [ ] P2 Match report scopes, export formats, icons, status and history controls.
- [ ] P2 Audit retention, query cost, backups, orphaned import folders, migrations and data minimization.
- [ ] P2 Verify updater resume, integrity, setup, upgrade and uninstall.
- [ ] P2 Audit source files, resource disposal, dependencies and long-run performance.
- [ ] P3 Verify responsive layout, keyboard, empty and error states, RTL and themes.
- [ ] P4 Evaluate missing functionality and service isolation, migration and cross-platform feasibility.
- [ ] Final regression and evidence review, document hardware limitations and retire schedule when done.
