# NFZ Gdzie się leczyć (where to get treatment)

Returns the places where NFZ-funded services are provided, per NFZ regional branch, as the GSL_PUB message.

| Item | Finding |
|---|---|
| Institution | National Health Fund (NFZ) |
| Area | Health |
| Protocol | SOAP through an anonymous NFZ broker; XML message GSL_PUB 1.4. |
| Authentication | None. |
| Quotas | No limits or licence documented (unverified). |
| Personal data | Provider data only. |
| Test environment | None listed. The service root answered HTTP 500 to a plain GET; the exact path is in the WSDL package (unverified). |
| Terms and legal basis | No terms documented (unverified). |
| Outputs | Informational. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. |
| Official .NET library | None. A WSDL is published. |
| Proposed package | `OpenUrzednik.Nfz.CareLocations` |
| Tier | [Tier 3: SOAP and credentials](../../ROADMAP.md#tier-3-soap-and-credentials) |
| Sources | Checked 2026-12-17: <https://www.nfz.gov.pl/dla-swiadczeniodawcy/sprawozdawczosc-elektroniczna/interfejsy-integracyjne/gsl--gdzie-sie-leczyc-/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
