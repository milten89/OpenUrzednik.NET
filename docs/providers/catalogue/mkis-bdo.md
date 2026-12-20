# BDO waste register API

The waste records module of the national waste register: waste transfer cards, record cards, register search and dictionaries.

| Item | Finding |
|---|---|
| Institution | Ministry of Climate and Environment; run by IOŚ-PIB |
| Area | Geodesy, environment and weather |
| Protocol | REST, JSON, OpenAPI 3.0.1. |
| Authentication | A ClientId and ClientSecret created in the BDO web app; a call per place of business returns a JWT bearer token. |
| Quotas | No limits published (unverified); cache the waste code list. |
| Personal data | Company data; cards name drivers or contact persons (not assessed). |
| Test environment | Yes: a test environment (how to get test keys is unverified). |
| Terms and legal basis | Use is voluntary and free. |
| Outputs | Cards created through the API are legal waste records. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. An official OpenAPI document is published. |
| Proposed package | `OpenUrzednik.Bdo` |
| Tier | [Tier 3: SOAP and credentials](../../ROADMAP.md#tier-3-soap-and-credentials) |
| Sources | Checked 2026-12-17: <https://bdo.mos.gov.pl/integracja-z-bdo-api/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
