# Szczecin public transport (ZDiTM) API

A documented transport API: stops, lines, trajectories, live vehicles, departure boards, timetable changes and ticket points, plus GTFS and GTFS-RT feeds.

| Item | Finding |
|---|---|
| Institution | Szczecin Roads and Public Transport Authority (ZDiTM) |
| Area | Transport, post and cities |
| Protocol | REST, HTTP GET, JSON (or CBOR), GeoJSON; GTFS and GTFS-RT. |
| Authentication | None. |
| Quotas | 100 requests a minute per IP; `X-RateLimit-*` headers; `429` with `Retry-After`. |
| Personal data | Depends on the dataset; mostly none (not assessed). |
| Test environment | None documented. |
| Terms and legal basis | CC0 1.0; no accuracy guarantee. |
| Outputs | Open data; informational. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Szczecin.PublicTransport` (GTFS through the tier 6 preset) |
| Tier | [Tier 7: city open-data platforms](../../ROADMAP.md#tier-7-city-open-data-platforms) |
| Sources | Checked 2026-12-17: <https://www.zditm.szczecin.pl/en/zditm/for-developers> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
