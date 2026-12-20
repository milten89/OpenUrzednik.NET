# GUS STRATEG

Indicators that monitor the goals of Polish and EU strategy and programming documents, used for cohesion policy, in Polish and English.

| Item | Finding |
|---|---|
| Institution | Statistics Poland (GUS) |
| Area | Statistics and open data |
| Protocol | REST, HTTP GET, JSON, OpenAPI 3. |
| Authentication | None needed; a free key in the `X-API-KEY` header from strateg.stat.gov.pl raises the limits. |
| Quotas | Anonymous: 5 a second and 100 per 15 minutes; with a key: 10 and 500. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | No data licence stated (unverified). |
| Outputs | Statistical data, no legal effect. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. An official OpenAPI document is published. |
| Proposed package | `OpenUrzednik.Gus.Strateg` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://api.stat.gov.pl/Home/StrategApi>, <https://strateg.stat.gov.pl/apidocs/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
