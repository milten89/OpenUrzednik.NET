# NFZ Treatment Dates API

The first free dates and the number of people waiting for NFZ-funded services (clinics, wards, diagnostics, procedures, drug programmes), as reported by contracted providers.

| Item | Finding |
|---|---|
| Institution | National Health Fund (NFZ), head office |
| Area | Health |
| Protocol | REST, HTTP GET, JSON (default) or XML, OpenAPI; version 1.4. |
| Authentication | None. |
| Quotas | 10 requests a second per IP address. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | NFZ regulations: name the source (`api.nfz.gov.pl`), don't overload or modify the data; NFZ can block a user. No data licence stated (unverified). |
| Outputs | Informational; the dates come from providers' reports. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. An official OpenAPI document is published. |
| Proposed package | `OpenUrzednik.Nfz.TreatmentDates` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://api.nfz.gov.pl/>, <https://apinfz.nfz.gov.pl/app-itl-api-pcus/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
