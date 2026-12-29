# RoutePilot audit

## Baseline v1.0.56

The previous release has a separate allowlist. Desktop and web share SaveDeviceAccess. Missing decisions do not authorize a device from its history. The new desktop review filter and shared quota display still need browser coverage.

SessionOptions and EngineSettings already default to 10 idle minutes. The browser already uses password-manager autocomplete, HTTPS cookies with HttpOnly, Secure and SameSite Strict, explicit persistence and /resume. Background polling should not count as user activity. The default admin password was prefilled at first enablement. API requests were validated before dispatch but could wait behind other WPF work after session revocation.

Keep ICS and firewall changes confined to controlled Windows tests. Confirm real forwarding, DHCP, shaping and blocks with physical clients before calling them verified.

## Deletion ordering

Device and bulk deletion previously removed SQLite data before persisting access revocation. A blocked access-file write could leave a missing record with old permission. TrafficEngine now saves revocation before calling SQLite and restores the prior list when the SQLite transaction fails. Injected storage and transaction failures passed in TrafficChecks. A power interruption between separate files still needs testing. This does not make the files and SQLite a single atomic transaction.
