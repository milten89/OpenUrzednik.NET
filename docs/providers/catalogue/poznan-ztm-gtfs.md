# Poznań public transport (ZTM) GTFS and GTFS-RT

Static timetables per validity period, GTFS-RT feeds, a vehicle dictionary and parking data. No query API.

| Item | Finding |
|---|---|
| Institution | Poznań Public Transport Authority (ZTM) |
| Area | Transport, post and cities |
| Protocol | GTFS ZIP and GTFS-RT files over HTTPS. |
| Authentication | None. |
| Quotas | No limits published. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | Cite the source and update date and mark processing; don't use city logos or PEKA user credentials; ZTM can change formats and block misuse. Licence name not stated. |
| Outputs | Timetables and vehicle data; informational. |
| Dependencies | Set by the generic-standards ADR: GTFS is CSV in a ZIP (BCL); GTFS-RT is Protocol Buffers, which needs a dependency or an own decoder. |
| Official .NET library | None; standard GTFS (`GtfsRealtimeBindings` from MobilityData parses GTFS-RT, not checked). |
| Proposed package | The GTFS package of the generic-standards ADR, with a `Poznan` preset |
| Tier | [Tier 6: generic standards](../../ROADMAP.md#tier-6-generic-standards) |
| Sources | Checked 2026-12-17: <https://www.ztm.poznan.pl/otwarte-dane/dla-deweloperow/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
