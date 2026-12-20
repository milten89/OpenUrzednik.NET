# P1 e-Konsylium (remote consultations)

Registering facilities and staff, ordering consultations, assigning consultants, sending results and sharing record metadata.

| Item | Finding |
|---|---|
| Institution | e-Health Centre (CeZ), P1 platform |
| Area | Health |
| Protocol | REST (OpenAPI v13) plus FHIR endpoints. |
| Authentication | Mutual TLS and WS-Security X.509 signatures with certificates from the P1 certification centre, issued to registered healthcare providers. Plus a token (exact flow unverified). |
| Quotas | Not documented (unverified). |
| Personal data | Yes: patients' health data. |
| Test environment | Yes: the integration environment, after an application to CeZ. |
| Terms and legal basis | Only for registered healthcare providers and their software vendors. No fee mentioned (unverified). |
| Outputs | Documents in P1 have legal and medical effect. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. Set by the XAdES signing ADR (XML signatures, and AES/RSA encryption from the BCL). |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Cez.EConsilium` |
| Tier | [Tier 8: restricted APIs](../../ROADMAP.md#tier-8-restricted-apis) |
| Sources | Checked 2026-12-17: <https://ezdrowie.gov.pl/portal/home/dla-dostawcow/interfejsy> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
