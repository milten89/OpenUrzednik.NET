# Gdynia open data (CKAN) and ZDiZ real-time API

The city's CKAN catalogue of about 250 datasets and a real-time API with vehicle positions, arrival predictions, traffic data, parking, message boards and weather stations.

| Item | Finding |
|---|---|
| Institution | City of Gdynia; ZDiZ and ZKM Gdynia |
| Area | Transport, post and cities |
| Protocol | CKAN 2.6 Action API; REST JSON, DATEX II XML, GTFS and GTFS-RT. |
| Authentication | None for reading. |
| Quotas | No limits published. |
| Personal data | Depends on the dataset; mostly none (not assessed). |
| Test environment | None documented. |
| Terms and legal basis | CC BY on the datasets checked; no other terms (unverified). |
| Outputs | Open data; informational. |
| Dependencies | Set by the generic-standards ADR (CKAN is JSON; GTFS-RT needs a Protocol Buffers decoder). |
| Official .NET library | None; a standard CKAN Action API. |
| Proposed package | The CKAN package of the generic-standards ADR, with a `Gdynia` preset and a GTFS preset; the traffic JSON and DATEX II would be a possible later city package |
| Tier | [Tier 6: generic standards](../../ROADMAP.md#tier-6-generic-standards) |
| Sources | Checked 2026-12-17: <https://otwartedane.gdynia.pl/api/3/action/status_show> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
