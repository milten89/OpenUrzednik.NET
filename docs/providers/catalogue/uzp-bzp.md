# e-Zamówienia: Public Procurement Bulletin (BZP) API

A free read service with the national procurement notices published in the BZP. Integration APIs for publishing notices exist too, behind OAuth2 and an application to UZP.

| Item | Finding |
|---|---|
| Institution | Public Procurement Office (UZP) |
| Area | Business registers, law and justice |
| Protocol | REST over HTTPS (TLS 1.3), JSON. The notices endpoint in use comes from a live call, not from an official document (unverified). |
| Authentication | None for the read service; OAuth2 client credentials for the integration APIs. |
| Quotas | No numeric limit; overloading the system can lead to a block. |
| Personal data | Notices can name contact persons of contracting authorities (not assessed). |
| Test environment | Only for the integration APIs, after registration on the developer portal. |
| Terms and legal basis | UZP's API regulations (order 20/2022). No data licence stated (unverified). |
| Outputs | Notices as published in the BZP. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. Swagger 2.0 exists for the integration APIs only. |
| Proposed package | `OpenUrzednik.Uzp.Bzp` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://media.ezamowienia.gov.pl/pod/2023/01/Regulamin-korzystania-z-API.pdf> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
