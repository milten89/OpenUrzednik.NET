# Kraków public transport (ZTP) GTFS and GTFS-RT

Timetables of Kraków buses, trams and agglomeration lines and live vehicle positions, trip updates and alerts, split into three groups.

| Item | Finding |
|---|---|
| Institution | Kraków Public Transport Authority (ZTP) |
| Area | Transport, post and cities |
| Protocol | GTFS ZIPs and GTFS-RT Protocol Buffers files over HTTPS. |
| Authentication | None. |
| Quotas | No limits published; poll no more often than the files change (unverified). |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | CC BY 4.0. Maintenance of the source system can leave groups without live data. |
| Outputs | Timetables and vehicle data; informational. |
| Dependencies | Set by the generic-standards ADR: GTFS is CSV in a ZIP (BCL); GTFS-RT is Protocol Buffers, which needs a dependency or an own decoder. |
| Official .NET library | None; standard GTFS (`GtfsRealtimeBindings` from MobilityData parses GTFS-RT, not checked). |
| Proposed package | The GTFS package of the generic-standards ADR, with a `KrakowZtp` preset |
| Tier | [Tier 6: generic standards](../../ROADMAP.md#tier-6-generic-standards) |
| Sources | Checked 2026-12-17: <https://gtfs.ztp.krakow.pl/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
