# Physical phone import and detached Windows drafts

Status: pending on physical hardware. Baseline: RoutePilot v1.0.72 at `de693db`. Use a disposable Windows installation and a physical phone on an isolated LAN. Keep Windows sharing and RoutePilot capture stopped throughout this test. The phone must be able to reach the HTTPS dashboard over the lab LAN independently of ICS. Use the RoutePilot certificate setup on the lab phone and a disposable administrator login.

## Prepare the lab data

1. In RoutePilot, save one group and one linked speed profile. Use at least one known lab device with Internet permission ON.
2. In the phone dashboard, open **Devices → Import and export devices or profile**. Export JSON once for **Devices only** and once for **Full profile without credentials**. Keep both exports on the phone for the native file picker. Save a separate baseline for before/after comparison.
3. If testing the new-device access rule, prepare a valid export containing an extra lab-only device. Use the same imported file throughout each case. Compare device names, limits, counters and permission state before and after each refused import.

## Exercise each conflict

Repeat the sequence with each combination of import type (devices or full profile) and desktop draft (group name or speed profile name).

1. Close the desktop group editor with no draft. On the phone, select the JSON and tap **Preview**. Verify the summary and device list appear. Leave **Restore ON/OFF from file** unchecked.
2. On Windows, open **Devices → Profiles & groups**, change the name to a unique marker without saving, then leave the tab so the draft is detached.
3. On the phone, approve the displayed preview and submit with the current test password within five minutes. Expect a conflict message and a fresh preview requirement. Check that the app did not alter the baseline and did not display an import success.
4. Try a new preview while the draft is still detached. Expect refusal. Return to **Profiles & groups** and verify the exact draft marker is still present, then deliberately undo the edit and leave the editor.
5. With no open editor, select the same file if necessary, preview again, and confirm with fresh consent and the test password. Verify that the import succeeds. Check the new device is OFF and existing Internet permission is preserved. For a full profile, also check that the local dashboard login and adapter bindings still work as configured.
6. Separately, preview with no edits, save a different value for an existing lab device on Windows, then apply the older preview on the phone. Expect rejection and verify the newly saved value is still present.

## Record evidence

Record the version and commit, Windows build, phone OS and browser versions, import type, draft type, expected and observed UI, and whether persisted data and the draft were preserved. Record a result per combination and for the stale-preview check. Note certificate or file-picker issues separately from import failures. Redact passwords, client identifiers and local addresses before sharing results. Keep original JSON exports in the lab.

Related automated evidence: `Tests/Views/DeviceTransferChecks.cs` covers detached drafts, stale previews, session binding and permissions. `Tests/Views/BrowserChecks.cs` covers the simulated phone upload and review interface.
