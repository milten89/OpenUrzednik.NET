# GUS SMUP (Public Services Monitoring System)

Indicator sets on public services of gminas and powiats (education, health, local taxes, local finance, construction, geodesy), with data and description cards.

| Item | Finding |
|---|---|
| Institution | Statistics Poland (GUS) |
| Area | Statistics and open data |
| Protocol | REST, HTTP GET, JSON, Swagger 2.0. |
| Authentication | None needed; a free key in the `X-ClientId` header, issued after registration on api.stat.gov.pl, raises the limits. Key support waits for the API-key ADR. |
| Quotas | Anonymous: 5 a second, 100 per 15 minutes, 1000 per 12 hours, 10000 per 7 days; with a free key: 10, 500, 5000 and 50000. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | No data licence stated (unverified; other GUS APIs use CC BY 4.0). |
| Outputs | Statistical data, no legal effect. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. An official OpenAPI document is published. |
| Proposed package | `OpenUrzednik.Gus.Smup` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://api.stat.gov.pl/Home/SMUPApi>, <https://api.smup.gov.pl/apidocs/index.html> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
