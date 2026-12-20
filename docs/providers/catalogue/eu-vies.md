# VIES (EU VAT number check)

Checks whether an EU VAT number is valid on the day of the request; for Polish VAT-UE numbers (`PL` plus the NIP) it is the official check, because Poland runs no API of its own for it.

| Item | Finding |
|---|---|
| Institution | European Commission, DG TAXUD (an EU service, not a Polish one) |
| Area | Finance, tax and customs |
| Protocol | REST/JSON (Swagger 2.0) and SOAP (WSDL, `checkVat`, `checkVatApprox`). |
| Authentication | None. |
| Quotas | No numeric limits published; errors such as `MS_MAX_CONCURRENT_REQ` and `MS_UNAVAILABLE` ask the caller to retry later (from third-party docs, unverified). |
| Personal data | An answer can contain the name and address of a sole trader. |
| Test environment | Yes: a REST test operation (`check-vat-test-service`). |
| Terms and legal basis | No terms read: the technical page is a JavaScript app that could not be read. |
| Outputs | A result is valid only for the day of the request, and VIES keeps no history (unverified). |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. Unofficial: `Nager.EuropeanCommissionVies`, `ViesApi`, `vies-dotnet-api` (not checked). |
| Proposed package | `OpenUrzednik.EU.Vies` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://ec.europa.eu/taxation_customs/vies/checkVatService.wsdl>, <https://ec.europa.eu/assets/taxud/vow-information/swagger_publicVAT.yaml> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
