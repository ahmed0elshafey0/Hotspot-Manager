# RoutePilot audit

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
