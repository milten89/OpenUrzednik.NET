# e-Doręczenia Search Engine API (electronic address search)

Searches the database of electronic delivery addresses: finds a recipient's address from their data, confirms an address holder, or looks up many recipients. Only a system with its own mailbox can call it.

| Item | Finding |
|---|---|
| Institution | Ministry of Digital Affairs (MC); proxy run by Poczta Polska |
| Area | E-government and identity |
| Protocol | REST, JSON, POST, OpenAPI 3 (versions 2 to 4). |
| Authentication | The same token as the UA API. |
| Quotas | `limit` of 1 to 50 or 1 to 1000 depending on version and entity. |
| Personal data | Yes: names and addresses of address holders (scope limited by rules). |
| Test environment | Yes: an INT environment. |
| Terms and legal basis | As for the UA API. |
| Outputs | Address data used for legal delivery. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor`; token handling is set by the OAuth2 ADR. |
| Official .NET library | None. Official OpenAPI documents are published. |
| Proposed package | `OpenUrzednik.MC.EDeliverySearch` (if it is ever reconsidered) |
| Tier | [Probably not implementing](../../ROADMAP.md#probably-not-implementing) |
| Sources | Checked 2026-12-17: <https://www.gov.pl/web/e-doreczenia/interfejsy-api> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
