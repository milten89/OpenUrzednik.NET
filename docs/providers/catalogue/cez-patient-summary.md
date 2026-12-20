# P1 Patient Summary

A read-only summary of a patient's health (blood group, allergies, medicines, chronic diseases) as HL7 CDA or PDF.

| Item | Finding |
|---|---|
| Institution | e-Health Centre (CeZ), P1 platform |
| Area | Health |
| Protocol | REST, OpenAPI 3. |
| Authentication | Mutual TLS with a P1 certificate and OAuth2 client credentials with `private_key_jwt`. |
| Quotas | Not documented (unverified). |
| Personal data | Yes: patients' health data. |
| Test environment | Yes: the integration environment, after an application to CeZ. |
| Terms and legal basis | Only for registered healthcare providers and their software vendors. No fee mentioned (unverified). |
| Outputs | Documents in P1 have legal and medical effect. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. Set by the XAdES signing ADR (XML signatures, and AES/RSA encryption from the BCL). |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Cez.PatientSummary` |
| Tier | [Tier 8: restricted APIs](../../ROADMAP.md#tier-8-restricted-apis) |
| Sources | Checked 2026-12-17: <https://ezdrowie.gov.pl/portal/home/dla-dostawcow/interfejsy> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
