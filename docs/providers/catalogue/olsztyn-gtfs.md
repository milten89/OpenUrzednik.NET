# Olsztyn public transport (ZDZiT) GTFS and GTFS-RT

Bus and tram timetables and three live feeds: alerts, trip updates and vehicle positions.

| Item | Finding |
|---|---|
| Institution | Olsztyn Roads, Greenery and Transport Authority (ZDZiT) |
| Area | Transport, post and cities |
| Protocol | GTFS ZIP and GTFS-RT files over HTTPS. |
| Authentication | None. |
| Quotas | No limits published. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | No licence or limits found; the terms page returned 404 (unverified). |
| Outputs | Timetables and vehicle data; informational. |
| Dependencies | Set by the generic-standards ADR: GTFS is CSV in a ZIP (BCL); GTFS-RT is Protocol Buffers, which needs a dependency or an own decoder. |
| Official .NET library | None; standard GTFS (`GtfsRealtimeBindings` from MobilityData parses GTFS-RT, not checked). |
| Proposed package | The GTFS package of the generic-standards ADR, with an `Olsztyn` preset |
| Tier | [Tier 6: generic standards](../../ROADMAP.md#tier-6-generic-standards) |
| Sources | Checked 2026-12-17: <https://otwartedane.olsztyn.eu/gtfs-zdzit-olsztyn/gtfs-realtime-gtfs-static-1091398> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
