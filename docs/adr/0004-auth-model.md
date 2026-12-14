# ADR 0004: JWT auth with PBKDF2 password hashes and roles

Status: accepted

## Context

The operator workflow (alert acknowledgement, ingestion, exports) needs
role separation to be credible: viewers read, operators acknowledge,
admins manage. A full identity provider is out of scope for the demo.

## Decision

Config-driven users (`Auth:Users[]`) with PBKDF2-HMAC-SHA256 password
hashes (`pbkdf2-sha256$iterations$salt$hash`, 210000 iterations) and roles
Viewer/Operator/Admin. Login issues a short-lived JWT signed with
`Auth:SigningKey` from configuration/secret storage. Auth can be disabled
for local demos; when enabled, write endpoints require the matching role.
Published demo credentials exist only for the synthetic deployment.

## Consequences

No user database or registration flow; rotating users means changing
configuration. The signing key must be a real secret in any deployment.
This is demo-grade identity, clearly documented as such, not a substitute
for an IdP with MFA, lockout and audit-grade account management.
