# KSID drone information system API (public statistics)

Yearly statistics of drone operators, pilots, missions and STS declarations from the national drone information system. The same gateway documents register endpoints for registered clients only.

| Item | Finding |
|---|---|
| Institution | Civil Aviation Authority (ULC); the gateway carries the name of the Polish Air Navigation Services Agency (PAŻP, unverified as operator) |
| Area | Transport, post and cities |
| Protocol | REST, JSON, OpenAPI 3.0.1; versioned through the `Accept` header. |
| Authentication | None for statistics; OAuth2 client credentials for the register endpoints. |
| Quotas | No limits published. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | dane.gov.pl lists the dataset under CC0 1.0, updated daily. |
| Outputs | Statistical data. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. An official OpenAPI document is published. |
| Proposed package | `OpenUrzednik.Ulc.Drones` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://dane.gov.pl/pl/dataset/4874>, <https://api.drony.gov.pl/v3/api-docs> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
