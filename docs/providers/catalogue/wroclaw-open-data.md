# Wrocław open data portal API

A custom catalogue of about 30 datasets, including GTFS timetables and a vehicle-location snapshot refreshed every 10 minutes (not a real-time feed).

| Item | Finding |
|---|---|
| Institution | City of Wrocław; run by its IT services centre (CUI) |
| Area | Transport, post and cities |
| Protocol | REST, JSON with paging; file downloads. No API docs or OpenAPI. |
| Authentication | None for reading. |
| Quotas | No limits published. |
| Personal data | Depends on the dataset; mostly none (not assessed). |
| Test environment | None documented. |
| Terms and legal basis | Licence per dataset (CC0 1.0 on the GTFS timetable); some datasets have none. |
| Outputs | Open data; informational. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Wroclaw` (GTFS through the tier 6 preset) |
| Tier | [Tier 7: city open-data platforms](../../ROADMAP.md#tier-7-city-open-data-platforms) |
| Sources | Checked 2026-12-17: <https://open-data.cui.wroclaw.pl/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
