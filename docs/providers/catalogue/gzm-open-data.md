# GZM Metropolis open data (CKAN) and transport GTFS-RT

A CKAN catalogue of about 1300 datasets from the metropolis and its 41 municipalities, plus GTFS timetables and a GTFS-RT feed of metropolitan transport.

| Item | Finding |
|---|---|
| Institution | Upper Silesian-Zagłębie Metropolis (GZM); transport by its ZTM |
| Area | Transport, post and cities |
| Protocol | CKAN 2.11 Action API (JSON, DataStore, DCAT); GTFS and GTFS-RT. |
| Authentication | None for reading. |
| Quotas | No limits published. |
| Personal data | Depends on the dataset; mostly none (not assessed). |
| Test environment | None documented. |
| Terms and legal basis | Transport datasets under CC BY. |
| Outputs | Open data; informational. |
| Dependencies | Set by the generic-standards ADR (CKAN is JSON; GTFS-RT needs a Protocol Buffers decoder). |
| Official .NET library | None; a standard CKAN Action API. |
| Proposed package | The CKAN package of the generic-standards ADR, with a `Gzm` preset and a GTFS preset |
| Tier | [Tier 6: generic standards](../../ROADMAP.md#tier-6-generic-standards) |
| Sources | Checked 2026-12-17: <https://otwartedane.metropoliagzm.pl/api/3/action/status_show> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
