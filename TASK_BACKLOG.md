# Audit tasks

Count only completed items with evidence. Split tasks as evidence emerges. Each feature requires shared logic, desktop and web behavior, live synchronization, authorization, regression checks and matrix updates. Avoid changes to working behavior outside each fix.

- [ ] P0 Remove shared default credential, enforce consistent new password rules, preserve existing custom login.
- [ ] P0 Revalidate queued dashboard commands against live session and host state.
- [ ] P0 Check permission storage failures, stale copies and recovery after interrupted imports.
- [ ] P0 Verify route startup, adapter changes, DHCP, gateway and firewall cleanup without modifying a live user's network.
- [ ] P1 Match device permission review and shared quota indicators on both surfaces.
- [ ] P1 Synchronize device policy and connection changes without overwriting edits.
- [ ] P1 Verify metering, calendar boundaries, shared quotas, alerts and crash recovery.
- [ ] P1 Validate WAN shaping, concurrent clients, upload and download accuracy.
- [ ] P1 Review DNS, TLS, QUIC, IPv6, application matching and timed rules, including false positives.
- [ ] P1 Cover session policy editing, session lifetime and concurrent accounts on both surfaces.
- [ ] P2 Fill device management, profile, group and desktop settings gaps.
- [ ] P2 Match report scopes, export formats, icons, status and history controls.
- [ ] P2 Audit retention, query cost, backups, migrations and data minimization.
- [ ] P2 Verify updater resume, integrity, setup, upgrade and uninstall.
- [ ] P2 Audit source files, resource disposal, dependencies and long-run performance.
- [ ] P3 Verify responsive layout, keyboard, empty and error states, RTL and themes.
- [ ] P4 Evaluate missing functionality and service isolation, migration and cross-platform feasibility.
- [ ] Final regression and evidence review, document hardware limitations and retire schedule when done.
