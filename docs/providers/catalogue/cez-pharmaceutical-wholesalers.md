# Register of Pharmaceutical Wholesalers export

Pharmaceutical wholesalers with identifier, name, status, type and address, as full exports.

| Item | Finding |
|---|---|
| Institution | e-Health Centre (CeZ); register kept by the Chief Pharmaceutical Inspector |
| Area | Health |
| Protocol | HTTP GET file export: XML, CSV or XLSX. No search API. |
| Authentication | None. |
| Quotas | No limits documented. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | Licence: see the dane.gov.pl dataset (unverified). |
| Outputs | Register data. |
| Dependencies | Set by the file-export ADR; ZIP and XML readers are in the BCL. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Cez.PharmaceuticalWholesalers` |
| Tier | [Tier 4: file exports](../../ROADMAP.md#tier-4-file-exports) |
| Sources | Checked 2026-12-17: <https://dane.gov.pl/pl/dataset/2134>, <https://rejestry.ezdrowie.gov.pl/registry/rhf> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
