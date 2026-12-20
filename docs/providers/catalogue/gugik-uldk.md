# GUGiK ULDK (cadastral parcel location service)

Finds cadastral parcels, buildings and administrative units by identifier or coordinates and returns their geometry and attributes. Parcel data come from county land registers, with national fallbacks.

| Item | Finding |
|---|---|
| Institution | Head Office of Geodesy and Cartography (GUGiK) |
| Area | Geodesy, environment and weather |
| Protocol | HTTP GET with key-value parameters; plain-text answers with WKB or WKT geometry. No OpenAPI. |
| Authentication | None. |
| Quotas | Without a whitelist: 200 requests a minute from 06:00 to 18:00, 40 otherwise, 10000 a day per IP. GUGiK whitelists IP addresses for free on request. |
| Personal data | Parcel identifiers and geometry; no owner data. |
| Test environment | None documented. |
| Terms and legal basis | Free, commercial use included, no licence agreement; attribution to GUGiK and ULDK required. |
| Outputs | Location data from the land registers; legal meaning not stated. |
| Dependencies | None expected: text answers parsed by hand. |
| Official .NET library | None. Unofficial: `PolishOpenData.Uldk` (not checked). |
| Proposed package | `OpenUrzednik.Gugik.Parcels` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://uldk.gugik.gov.pl/opis.html> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
