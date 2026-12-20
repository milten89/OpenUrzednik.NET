# Zielona Góra city buses (MZK) GTFS

The static timetable from the operator's developer page. No GTFS-RT or API.

| Item | Finding |
|---|---|
| Institution | MZK Zielona Góra Sp. z o.o. |
| Area | Transport, post and cities |
| Protocol | GTFS ZIP over HTTPS. |
| Authentication | None. |
| Quotas | No limits published. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | Free to use without formalities; cite the source and update date and mark changes; MZK can withdraw the data or change the format without notice. |
| Outputs | Timetables and vehicle data; informational. |
| Dependencies | Set by the generic-standards ADR: GTFS is CSV in a ZIP (BCL); GTFS-RT is Protocol Buffers, which needs a dependency or an own decoder. |
| Official .NET library | None; standard GTFS. |
| Proposed package | The GTFS package of the generic-standards ADR, with a `ZielonaGora` preset |
| Tier | [Tier 6: generic standards](../../ROADMAP.md#tier-6-generic-standards) |
| Sources | Checked 2026-12-17: <https://mzk.zgora.pl/dla-deweloperow> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
