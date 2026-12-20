# Trezor API (state budget execution)

Publishes the budget act, the financial plans and the Rb-27, Rb-28 and Rb-50 reports of state budget units, with the budget classification dictionaries.

| Item | Finding |
|---|---|
| Institution | Ministry of Finance (MF), State Budget Department |
| Area | Finance, tax and customs |
| Protocol | REST, HTTP GET only, JSON, OpenAPI 3.0.1; paging is required on data endpoints. |
| Authentication | None. |
| Quotas | 200 requests a minute and 5000 an hour per IP address. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | No data licence stated in the API (unverified). |
| Outputs | Statistical and budget data, no legal effect stated. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. An official OpenAPI document is published. |
| Proposed package | `OpenUrzednik.MF.StateBudget` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://trezor-api.mf.gov.pl/dev/index.html> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
