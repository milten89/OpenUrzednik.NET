# IMGW-PIB public data API (weather, hydrology, warnings)

Current observations from synoptic, hydrological and meteorological stations, weather and hydrological warnings, and a list of file products such as numerical model output.

| Item | Finding |
|---|---|
| Institution | Institute of Meteorology and Water Management (IMGW-PIB) |
| Area | Geodesy, environment and weather |
| Protocol | REST, HTTP GET, JSON (default), XML, CSV or HTML. No OpenAPI. |
| Authentication | None. |
| Quotas | No limits or keys documented. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | Free for private non-commercial use and for high-value datasets; some commercial uses need an agreement. Attribution to IMGW-PIB required, and processed data must be marked. |
| Outputs | Some data may be unverified; IMGW-PIB accepts no liability. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. Unofficial: `ImgwApi` (not checked). |
| Proposed package | `OpenUrzednik.Imgw` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://danepubliczne.imgw.pl/apiinfo> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
