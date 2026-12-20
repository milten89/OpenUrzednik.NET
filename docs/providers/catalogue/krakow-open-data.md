# Kraków open data portal and API gateway

About 140 datasets, each with its own API behind a gateway, OData-style query parameters and an OpenAPI document.

| Item | Finding |
|---|---|
| Institution | City of Kraków |
| Area | Transport, post and cities |
| Protocol | REST, JSON, OpenAPI 3.0.1 per dataset, marked `PREVIEW`. |
| Authentication | None in practice; each OpenAPI declares an `apikey` header (when it is enforced is unverified). |
| Quotas | No limits published; some backends answered `SUSPENDED` after a few calls. |
| Personal data | Depends on the dataset; mostly none (not assessed). |
| Test environment | None documented. |
| Terms and legal basis | Free re-use; name the source and the time of retrieval; use must not disrupt access for others. |
| Outputs | Open data; informational. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Krakow` |
| Tier | [Tier 7: city open-data platforms](../../ROADMAP.md#tier-7-city-open-data-platforms) |
| Sources | Checked 2026-12-17: <https://otwartedane.um.krakow.pl/zbiory-danych> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
