# GUGiK NMT (terrain height service)

Terrain height from the national digital terrain model: a point, a list of points, the minimum and maximum in a polygon, and earthwork volume against a reference level.

| Item | Finding |
|---|---|
| Institution | Head Office of Geodesy and Cartography (GUGiK) |
| Area | Geodesy, environment and weather |
| Protocol | HTTP GET with key-value parameters; text or JSON. No OpenAPI. |
| Authentication | None. |
| Quotas | No limits published. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | No terms published on the service page (unverified). |
| Outputs | Model values; legal meaning not stated. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Gugik.Elevation` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://services.gugik.gov.pl/nmt/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
