# Register of Pharmacies export

Pharmacies and pharmacy outlets as full files generated on request.

| Item | Finding |
|---|---|
| Institution | e-Health Centre (CeZ); register kept by the State Pharmaceutical Inspection |
| Area | Health |
| Protocol | HTTP GET file export: XML, CSV or XLSX. No search API. |
| Authentication | None. |
| Quotas | No limits documented. |
| Personal data | Pharmacy managers may appear (not assessed). |
| Test environment | None documented. |
| Terms and legal basis | Licence: see the dane.gov.pl dataset (unverified). The XML and CSV links on dane.gov.pl didn't work on 2026-12-17. |
| Outputs | Register data. |
| Dependencies | Set by the file-export ADR; ZIP and XML readers are in the BCL. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Cez.Pharmacies` |
| Tier | [Tier 4: file exports](../../ROADMAP.md#tier-4-file-exports) |
| Sources | Checked 2026-12-17: <https://dane.gov.pl/pl/dataset/1925>, <https://rejestry.ezdrowie.gov.pl/registry/ra> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
