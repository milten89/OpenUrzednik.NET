# GUS TranStat (experimental transport statistics)

Experimental statistics of road and sea transport (traffic intensity, transport work and emissions), computed from AIS ship signals and the e-TOLL system.

| Item | Finding |
|---|---|
| Institution | Statistics Poland (GUS) |
| Area | Statistics and open data |
| Protocol | REST, HTTP GET, JSON, OpenAPI. |
| Authentication | None needed; an optional key in the `XApiKey` header (the two GUS pages describe different ways to get it). |
| Quotas | Anonymous: 5 a second and 100 per 15 minutes; with a key: 10 and 500. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | No data licence stated (unverified). The data are experimental statistics. |
| Outputs | Statistical data, no legal effect. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. An official OpenAPI document is published. |
| Proposed package | `OpenUrzednik.Gus.TranStat` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://api.stat.gov.pl/Home/TranStatApi>, <https://api-transtat.stat.gov.pl/apidocs> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
