# Warsaw open data API (api.um.warszawa.pl)

City datasets through one API: ZTM timetables, stops and lines, live bus and tram positions updated every minute, road works, education, environment, spatial layers and events. The city has announced a new portal.

| Item | Finding |
|---|---|
| Institution | City of Warsaw |
| Area | Transport, post and cities |
| Protocol | REST, HTTP GET, JSON, CKAN-style actions. No OpenAPI. |
| Authentication | A free API key in the `apikey` query parameter after registration. |
| Quotas | No limits published. |
| Personal data | Depends on the dataset; mostly none (not assessed). |
| Test environment | None documented. |
| Terms and legal basis | City documents free to re-use; name the city and the date of retrieval. |
| Outputs | Open data; informational. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Warsaw` (needs the API-key ADR) |
| Tier | [Tier 7: city open-data platforms](../../ROADMAP.md#tier-7-city-open-data-platforms) |
| Sources | Checked 2026-12-17: <https://api.um.warszawa.pl/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
