# NFZ CBWiD (applications and decisions)

Providers send applications and read NFZ decisions and consents from the central database.

| Item | Finding |
|---|---|
| Institution | National Health Fund (NFZ) |
| Area | Health |
| Protocol | SOAP; versions 1.2 and 1.3. |
| Authentication | Operator login of an NFZ-contracted provider (session id and token from the `Auth` service). |
| Quotas | Not documented (unverified). |
| Personal data | Yes: patients' data. |
| Test environment | Yes: a test service. |
| Terms and legal basis | Only for providers with an NFZ contract and operator accounts. |
| Outputs | Reports and documents with legal effect in NFZ settlements. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. |
| Official .NET library | None. WSDL and XSD are published. |
| Proposed package | `OpenUrzednik.Nfz.ApplicationsAndDecisions` |
| Tier | [Tier 8: restricted APIs](../../ROADMAP.md#tier-8-restricted-apis) |
| Sources | Checked 2026-12-17: <https://www.nfz.gov.pl/dla-swiadczeniodawcy/sprawozdawczosc-elektroniczna/interfejsy-integracyjne/cbwid/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
