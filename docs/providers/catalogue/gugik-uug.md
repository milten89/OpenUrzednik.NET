# GUGiK UUG (universal geocoding service)

Geocodes address points, streets, localities, national-road kilometre markers, level crossings and geographical names, and does reverse geocoding and address dictionaries.

| Item | Finding |
|---|---|
| Institution | Head Office of Geodesy and Cartography (GUGiK) |
| Area | Geodesy, environment and weather |
| Protocol | HTTP GET with key-value parameters, JSON. No OpenAPI. |
| Authentication | None. |
| Quotas | No limits or keys published. |
| Personal data | Addresses only; no personal data. |
| Test environment | None documented. |
| Terms and legal basis | No terms published on the service page (unverified). |
| Outputs | Location data. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. Unofficial: `PolishOpenData.Uug` (not checked). |
| Proposed package | `OpenUrzednik.Gugik.Geocoding` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://services.gugik.gov.pl/uug/opis.html> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
