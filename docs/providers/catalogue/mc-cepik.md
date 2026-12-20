# CEPiK open data API (vehicles and driving licences)

Anonymised open data from the vehicle register (vehicles registered or deregistered per voivodeship and period, technical data) and monthly statistics of driving licences and entitlements.

| Item | Finding |
|---|---|
| Institution | Ministry of Digital Affairs (MC), Central Register of Vehicles and Drivers |
| Area | Transport, post and cities |
| Protocol | REST, HTTP GET, JSON, Swagger 2.0. |
| Authentication | None. |
| Quotas | Up to 500 records a page and two years per vehicle query. The API caps parallel connections: during the check it often answered `429` and some calls timed out, so plan for retries. |
| Personal data | Anonymised vehicle data; no personal data expected. |
| Test environment | None documented. |
| Terms and legal basis | Responses carry `dc:rights: brak`; no licence text found (unverified). |
| Outputs | Statistical data. Bulk CSV files on dane.gov.pl are the alternative. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. An official OpenAPI document is published. |
| Proposed package | `OpenUrzednik.Cepik` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://api.cepik.gov.pl/doc>, <https://dane.gov.pl/dataset/1558> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
