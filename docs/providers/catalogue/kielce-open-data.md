# Kielce open data portal API (dane.kielce.eu)

A catalogue of about 30 public API services, each with its own OpenAPI document: address points, air quality, bike counters, parcels, public transport and more; also GTFS-RT, WFS and SensorThings.

| Item | Finding |
|---|---|
| Institution | City of Kielce; ZTM Kielce |
| Area | Transport, post and cities |
| Protocol | REST, JSON, OpenAPI 3.1 per service; GTFS-RT, OGC WFS 2.0.0, OGC SensorThings 1.1. |
| Authentication | None for public services. |
| Quotas | No numeric limit; errors as `application/problem+json`. |
| Personal data | Depends on the dataset; mostly none (not assessed). |
| Test environment | None documented. |
| Terms and legal basis | Automated download and commercial re-use allowed; licence per service (CC BY 4.0 on transport and air quality). |
| Outputs | Open data; informational. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Kielce` (GTFS-RT and WFS through the tier 6 presets) |
| Tier | [Tier 7: city open-data platforms](../../ROADMAP.md#tier-7-city-open-data-platforms) |
| Sources | Checked 2026-12-17: <https://dane.kielce.eu/en/api>, <https://dane.kielce.eu/en/terms-of-use> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
