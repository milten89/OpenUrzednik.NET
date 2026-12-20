# Register of Healthcare Providers (RPWDL) export

Healthcare providers and the practices of physicians, nurses, physiotherapists and laboratory diagnosticians, as on-demand exports.

| Item | Finding |
|---|---|
| Institution | e-Health Centre (CeZ); register kept by voivodes and professional chambers |
| Area | Health |
| Protocol | HTTP GET file export: ZIP with CSV or XML. No search API. |
| Authentication | None. |
| Quotas | No limits documented. |
| Personal data | Practices are run by named professionals (not assessed). |
| Test environment | None documented. |
| Terms and legal basis | Terms as listed for the dane.gov.pl dataset (unverified). Legal basis: the Medical Activity Act (unverified). |
| Outputs | Register data. |
| Dependencies | Set by the file-export ADR; ZIP and XML readers are in the BCL. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Cez.HealthcareProviders` |
| Tier | [Tier 4: file exports](../../ROADMAP.md#tier-4-file-exports) |
| Sources | Checked 2026-12-17: <https://dane.gov.pl/pl/dataset/728> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
