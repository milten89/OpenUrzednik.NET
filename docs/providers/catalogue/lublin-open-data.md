# Otwarte Dane Lublin (CKAN)

A CKAN catalogue of about 200 datasets (city data and some GUS data), mostly CSV, many loaded into the DataStore for row queries.

| Item | Finding |
|---|---|
| Institution | City of Lublin |
| Area | Transport, post and cities |
| Protocol | CKAN 2.12 Action API, DataStore API and DCAT; WMS and WFS resources. |
| Authentication | None for reading. |
| Quotas | No limits published. |
| Personal data | Depends on the dataset; mostly none (not assessed). |
| Test environment | None documented. |
| Terms and legal basis | CC BY on every dataset; no terms page (404). The TLS certificate had expired on 2026-12-14, so certificate-checking clients failed on 2026-12-17. |
| Outputs | Open data; informational. |
| Dependencies | Set by the generic-standards ADR (CKAN is JSON; GTFS-RT needs a Protocol Buffers decoder). |
| Official .NET library | None; a standard CKAN Action API. |
| Proposed package | The CKAN package of the generic-standards ADR, with a `Lublin` preset |
| Tier | [Tier 6: generic standards](../../ROADMAP.md#tier-6-generic-standards) |
| Sources | Checked 2026-12-17: <https://otwartedane.lublin.eu/api/3/action/status_show> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
