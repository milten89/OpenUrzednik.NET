# GUS SDG indicators API

Data and metadata of global, national and regional Sustainable Development Goals indicators for Poland, kept as JSON files in a GUS GitHub repository.

| Item | Finding |
|---|---|
| Institution | Statistics Poland (GUS) |
| Area | Statistics and open data |
| Protocol | Static JSON files read through the GitHub contents API. |
| Authentication | None. |
| Quotas | GitHub limits: 60 requests an hour anonymous, 5000 with a GitHub token. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | No data licence stated (unverified). |
| Outputs | Statistical data. |
| Dependencies | Set by the file-export ADR; ZIP and XML readers are in the BCL. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Gus.Sdg` |
| Tier | [Tier 4: file exports](../../ROADMAP.md#tier-4-file-exports) |
| Sources | Checked 2026-12-17: <https://sdg.gov.pl/api/>, <https://api.stat.gov.pl/Home/SDGApi> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
