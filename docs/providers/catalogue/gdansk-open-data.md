# Otwarty Gdańsk (CKAN) and ZTM Gdańsk data

The city's CKAN catalogue, with ZTM data as its main part: GTFS, GTFS-RT, live GPS positions, estimated departures, stop displays and free parking places.

| Item | Finding |
|---|---|
| Institution | City of Gdańsk; ZTM Gdańsk and city units |
| Area | Transport, post and cities |
| Protocol | CKAN 2.10 Action API (JSON, DataStore); custom real-time JSON; GTFS and GTFS-RT. |
| Authentication | None for reading. |
| Quotas | No limits published. |
| Personal data | Depends on the dataset; mostly none (not assessed). |
| Test environment | None documented. |
| Terms and legal basis | ZTM and parking datasets under CC BY plus a data use regulation in each dataset. |
| Outputs | Open data; informational. |
| Dependencies | Set by the generic-standards ADR (CKAN is JSON; GTFS-RT needs a Protocol Buffers decoder). |
| Official .NET library | None; a standard CKAN Action API. |
| Proposed package | The CKAN package of the generic-standards ADR, with a `Gdansk` preset and a GTFS preset; the custom real-time JSON would be a possible later city package |
| Tier | [Tier 6: generic standards](../../ROADMAP.md#tier-6-generic-standards) |
| Sources | Checked 2026-12-17: <https://ckan.multimediagdansk.pl/api/3/action/status_show> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
