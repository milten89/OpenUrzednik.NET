# dane.gov.pl API (national open data portal)

Metadata of the national open-data catalogue: data providers, datasets, resources and showcases, plus row-level data of tabular resources.

| Item | Finding |
|---|---|
| Institution | Ministry of Digital Affairs (MC) |
| Area | Statistics and open data |
| Protocol | REST, HTTP GET, JSON:API, OpenAPI 3.0; version 1.4. |
| Authentication | None. |
| Quotas | No limit published. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | Each dataset carries its own re-use conditions set by its provider. |
| Outputs | Catalogue metadata; the data keep their providers' meaning. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. An official OpenAPI document is published. |
| Proposed package | `OpenUrzednik.MC.OpenData` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://api.dane.gov.pl/doc> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
