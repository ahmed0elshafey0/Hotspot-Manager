# RoutePilot audit

## Baseline v1.0.56

The previous release has a separate allowlist. Desktop and web share SaveDeviceAccess. Missing decisions do not authorize a device from its history. The new desktop review filter and shared quota display still need browser coverage.

SessionOptions and EngineSettings already default to 10 idle minutes. The browser already uses password-manager autocomplete, HTTPS cookies with HttpOnly, Secure and SameSite Strict, explicit persistence and /resume. Background polling should not count as user activity. The default admin password was prefilled at first enablement. API requests were validated before dispatch but could wait behind other WPF work after session revocation.

Keep ICS and firewall changes confined to controlled Windows tests. Confirm real forwarding, DHCP, shaping and blocks with physical clients before calling them verified.
