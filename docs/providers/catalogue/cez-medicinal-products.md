# Register of Medicinal Products (RPL) export

All medicinal products authorised in Poland, human and veterinary, and the list of pharmaceutical raw materials, as full files updated daily.

| Item | Finding |
|---|---|
| Institution | e-Health Centre (CeZ); register kept by the President of URPL |
| Area | Health |
| Protocol | HTTP GET file export: XML, CSV or XLSX. No search API. |
| Authentication | None. |
| Quotas | No limits documented; the files are large. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | CC BY 4.0 (dane.gov.pl). Legal basis: the Pharmaceutical Law and the 2019 register regulation. |
| Outputs | Register data. |
| Dependencies | Set by the file-export ADR; ZIP and XML readers are in the BCL. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Cez.MedicinalProducts` |
| Tier | [Tier 4: file exports](../../ROADMAP.md#tier-4-file-exports) |
| Sources | Checked 2026-12-17: <https://dane.gov.pl/pl/dataset/397>, <https://rejestry.ezdrowie.gov.pl/registry/rpl> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
