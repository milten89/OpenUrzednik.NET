# NFZ SIMP (prevention programmes)

Checks patient eligibility and registers examinations and results in NFZ prevention programmes (cervical, breast and colorectal cancer, cardiovascular).

| Item | Finding |
|---|---|
| Institution | National Health Fund (NFZ) |
| Area | Health |
| Protocol | SOAP (WSDL) and REST (OpenAPI 3). |
| Authentication | A SIMP user account; REST returns a JWT bearer token (SOAP details unverified). |
| Quotas | Not documented (unverified). |
| Personal data | Yes: patients' data. |
| Test environment | None listed (unverified). |
| Terms and legal basis | Only for providers with an NFZ contract and operator accounts. |
| Outputs | Reports and documents with legal effect in NFZ settlements. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. |
| Official .NET library | None. WSDL and XSD are published. |
| Proposed package | `OpenUrzednik.Nfz.Prevention` |
| Tier | [Tier 8: restricted APIs](../../ROADMAP.md#tier-8-restricted-apis) |
| Sources | Checked 2026-12-17: <https://www.nfz.gov.pl/dla-swiadczeniodawcy/sprawozdawczosc-elektroniczna/interfejsy-integracyjne/simp/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
