# RAD-on open data API (POL-on and PBN)

Public data on higher education and science: institutions, fields of study, fees, doctoral schools, academic staff, degree procedures, projects, publications, patents and evaluations.

| Item | Finding |
|---|---|
| Institution | National Information Processing Institute (OPI PIB) |
| Area | Education, science and culture |
| Protocol | REST, HTTP GET, JSON, an OpenAPI 3.0 document per service. |
| Authentication | None. |
| Quotas | No limits published. |
| Personal data | Names of academic staff and degree candidates (public by law, not assessed further). |
| Test environment | None documented. |
| Terms and legal basis | Free download and re-use; which licence applies is unverified. |
| Outputs | Register data. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. Official OpenAPI documents are published. |
| Proposed package | `OpenUrzednik.Opi.Radon` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://radon.nauka.gov.pl/opendata/polon/metadata> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
