# GUS BDL (Local Data Bank)

The largest GUS database of statistics on territorial units, from voivodeships down to gminas and statistical localities: variables in a subject tree, values per year and unit, and dictionaries, in Polish and English.

| Item | Finding |
|---|---|
| Institution | Statistics Poland (GUS) |
| Area | Statistics and open data |
| Protocol | REST, HTTP GET, JSON, XML or JSON:API, Swagger 2.0. |
| Authentication | None needed; a free key in the `X-ClientId` header, issued after registration on api.stat.gov.pl, raises the limits. Key support waits for the API-key ADR. |
| Quotas | Anonymous: 5 a second, 100 per 15 minutes, 1000 per 12 hours, 10000 per 7 days; with a free key: 10, 500, 5000 and 50000. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | Data licence CC BY 4.0. |
| Outputs | Statistical data, no legal effect. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. An official OpenAPI document is published. Unofficial: `PolishOpenData.Bdl` (not checked). |
| Proposed package | `OpenUrzednik.Gus.Bdl` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://api.stat.gov.pl/Home/BdlApi>, <https://bdl.stat.gov.pl/api/v1/swagger/index.html> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
