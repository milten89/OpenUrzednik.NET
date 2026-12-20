# RSPO API (register of schools and educational institutions)

Data of schools and educational institutions from the education information system: type, public status, stage, pupil category, links between units and TERYT location.

| Item | Finding |
|---|---|
| Institution | Education IT Centre (CIE) |
| Area | Education, science and culture |
| Protocol | REST, HTTP GET, JSON, OpenAPI 3.1. |
| Authentication | HTTP Basic with credentials granted after an e-mail application (decision within 14 days). |
| Quotas | CIE may set limits; credentials must not be shared. |
| Personal data | Institution data; heads of schools may appear (not assessed). |
| Test environment | None documented. |
| Terms and legal basis | Free; regulations in force from 2026-01-14. Legal basis: the Education Information System Act. |
| Outputs | Register data. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. An official OpenAPI document is published. |
| Proposed package | `OpenUrzednik.Rspo` |
| Tier | [Tier 3: SOAP and credentials](../../ROADMAP.md#tier-3-soap-and-credentials) |
| Sources | Checked 2026-12-17: <https://api.rspo.gov.pl/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
