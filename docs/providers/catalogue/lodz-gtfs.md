# Łódź open data: GTFS and GTFS-RT

The city's open-data site offers static files only; the one live feed is a GTFS timetable with three GTFS-RT feeds.

| Item | Finding |
|---|---|
| Institution | City of Łódź |
| Area | Transport, post and cities |
| Protocol | GTFS ZIP and GTFS-RT files from upload folders (not a versioned API). |
| Authentication | None. |
| Quotas | No limits published. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | No licence, terms or limits found (unverified). |
| Outputs | Timetables and vehicle data; informational. |
| Dependencies | Set by the generic-standards ADR: GTFS is CSV in a ZIP (BCL); GTFS-RT is Protocol Buffers, which needs a dependency or an own decoder. |
| Official .NET library | None; standard GTFS (`GtfsRealtimeBindings` from MobilityData parses GTFS-RT, not checked). |
| Proposed package | The GTFS package of the generic-standards ADR, with a `Lodz` preset |
| Tier | [Tier 6: generic standards](../../ROADMAP.md#tier-6-generic-standards) |
| Sources | Checked 2026-12-17: <https://otwarte.miasto.lodz.pl/transport_komunikacja/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
