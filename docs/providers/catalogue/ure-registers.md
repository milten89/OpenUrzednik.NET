# URE registers and licences API

Registers that URE must publish: fuel and energy licences, applications, promises, refusals and withdrawals, system operators, liquid-fuel infrastructure, small renewable installations and importers.

| Item | Finding |
|---|---|
| Institution | Energy Regulatory Office (URE) |
| Area | Geodesy, environment and weather |
| Protocol | REST, HTTP GET only, JSON (default) or XML. No OpenAPI; a PDF per resource. |
| Authentication | None. |
| Quotas | 3 requests per 10 seconds and 25 per 2 minutes from one source; abuse can block the IP. Some resources are large (about 6.5 MB) and have no paging. |
| Personal data | Licence holders can be sole traders (not assessed). |
| Test environment | None documented. |
| Terms and legal basis | Re-use allowed, commercial included; name the source, the generation date and the filters, and mark changes. Data update on working days between 23:00 and 23:59. |
| Outputs | Register data published by law. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Ure.Registers` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://api.ure.gov.pl/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
