# Rzeszów open data portal API

A custom catalogue of about 90 datasets from 25 organisations; ZTM publishes timetables as TransXChange XML and GTFS.

| Item | Finding |
|---|---|
| Institution | City of Rzeszów; ZTM Rzeszów |
| Area | Transport, post and cities |
| Protocol | REST, JSON with paging; file downloads. No OpenAPI; the API describes itself. |
| Authentication | None for reading. |
| Quotas | No limits published. |
| Personal data | Depends on the dataset; mostly none (not assessed). |
| Test environment | None documented. |
| Terms and legal basis | Licence per resource. |
| Outputs | Open data; informational. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Rzeszow` (GTFS through the tier 6 preset) |
| Tier | [Tier 7: city open-data platforms](../../ROADMAP.md#tier-7-city-open-data-platforms) |
| Sources | Checked 2026-12-17: <https://otwartedane.erzeszow.pl/v1/core/api/?view=datasets> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
