# GIOŚ air quality API

Air-quality stations and sensors, current and archival measurements, the air-quality index, limit exceedances, annual statistics and concentration-map data.

| Item | Finding |
|---|---|
| Institution | Chief Inspectorate of Environmental Protection (GIOŚ) |
| Area | Geodesy, environment and weather |
| Protocol | REST, HTTP GET, JSON and JSON-LD, OpenAPI 3; the unversioned paths were withdrawn on 2025-06-30. |
| Authentication | None. |
| Quotas | 1500 requests a minute for current data and the index; 2 a minute for archives, aggregates, exceedances, maps, metadata and statistics. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | The portal regulations apply; re-users must name the source. |
| Outputs | Measurements aren't verified in real time and can change. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. An official OpenAPI document is published. Unofficial: `GiosAirPollutionClient`, written for the withdrawn API (unverified). |
| Proposed package | `OpenUrzednik.Gios.AirQuality` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://powietrze.gios.gov.pl/pjp/content/api>, <https://api.gios.gov.pl/pjp-api/swagger-ui/index.html> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
