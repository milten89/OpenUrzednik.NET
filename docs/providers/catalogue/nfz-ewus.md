# NFZ eWUŚ (patient entitlement check)

Checks whether a person, by PESEL, is entitled to NFZ-funded care.

| Item | Finding |
|---|---|
| Institution | National Health Fund (NFZ) |
| Area | Health |
| Protocol | SOAP (Auth and ServiceBroker); version 1.16. |
| Authentication | Operator login of an NFZ-contracted provider (session id and token from the `Auth` service). A TOTP code (MFA) is required. |
| Quotas | Daily blocks lifted the next day and administrative blocks lifted only by the branch; thresholds unverified. |
| Personal data | Yes: patients' data. |
| Test environment | Yes: a test service. |
| Terms and legal basis | Only for providers with an NFZ contract and operator accounts. |
| Outputs | Reports and documents with legal effect in NFZ settlements. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. |
| Official .NET library | None. WSDL and XSD are published. |
| Proposed package | `OpenUrzednik.Nfz.Ewus` |
| Tier | [Tier 8: restricted APIs](../../ROADMAP.md#tier-8-restricted-apis) |
| Sources | Checked 2026-12-17: <https://www.nfz.gov.pl/dla-swiadczeniodawcy/ewus/tworcy-oprogramowania/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
