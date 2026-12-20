# Białystok city buses (BKM) GTFS

The static timetable of Białystok city buses. No GTFS-RT or documented real-time API was found.

| Item | Finding |
|---|---|
| Institution | Białystok public transport authority (ZBKM) |
| Area | Transport, post and cities |
| Protocol | GTFS ZIP over HTTPS. |
| Authentication | None. |
| Quotas | No limits published. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | No licence or terms found next to the file (unverified). |
| Outputs | Timetables and vehicle data; informational. |
| Dependencies | Set by the generic-standards ADR: GTFS is CSV in a ZIP (BCL); GTFS-RT is Protocol Buffers, which needs a dependency or an own decoder. |
| Official .NET library | None; standard GTFS. |
| Proposed package | The GTFS package of the generic-standards ADR, with a `Bialystok` preset |
| Tier | [Tier 6: generic standards](../../ROADMAP.md#tier-6-generic-standards) |
| Sources | Checked 2026-12-17: <https://komunikacja.bialystok.pl/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
