# P1 report API

Providers order and download reports built from the data they sent to P1.

| Item | Finding |
|---|---|
| Institution | e-Health Centre (CeZ), P1 platform |
| Area | Health |
| Protocol | REST (JSON; CSV, PDF and XLSX files); a DOCX spec, no OpenAPI. |
| Authentication | Mutual TLS with a P1 certificate and OAuth2 client credentials with `private_key_jwt`. |
| Quotas | Not documented (unverified). |
| Personal data | Aggregated reports of a provider's own data (not assessed). |
| Test environment | Yes: the integration environment, after an application to CeZ. |
| Terms and legal basis | Only for registered healthcare providers and their software vendors. No fee mentioned (unverified). |
| Outputs | Documents in P1 have legal and medical effect. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. Set by the XAdES signing ADR (XML signatures, and AES/RSA encryption from the BCL). |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Cez.P1Reports` |
| Tier | [Tier 8: restricted APIs](../../ROADMAP.md#tier-8-restricted-apis) |
| Sources | Checked 2026-12-17: <https://ezdrowie.gov.pl/portal/home/dla-dostawcow/interfejsy> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
