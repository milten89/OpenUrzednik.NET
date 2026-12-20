# Central Job Offers Database (CBOP, ePraca)

Job offers and events of public employment offices, delivered as a generated data file per voivodeship, office or for the whole country.

| Item | Finding |
|---|---|
| Institution | Ministry of Family, Labour and Social Policy (MRPiPS) |
| Area | Social insurance and labour |
| Protocol | SOAP 1.1 (WSDL) with an MTOM attachment. |
| Authentication | A partner identifier issued to the data recipient; how to get it is unverified. |
| Quotas | Terms and limits are in the instruction (unverified). |
| Personal data | Employer contact data in offers (not assessed). |
| Test environment | None documented. |
| Terms and legal basis | Free (unverified). |
| Outputs | Informational. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. MTOM must be handled. |
| Official .NET library | None. A WSDL is published. |
| Proposed package | `OpenUrzednik.Mrpips.JobOffers` |
| Tier | [Tier 3: SOAP and credentials](../../ROADMAP.md#tier-3-soap-and-credentials) |
| Sources | Checked 2026-12-17: <https://oferty.praca.gov.pl/portal/instrukcja_pobierania_danych_z_cbop.pdf> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
