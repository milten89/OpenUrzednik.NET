# e-Doręczenia User Agent API (electronic delivery mailbox)

The mailbox interface of the public registered electronic delivery service: prepare, send, receive and manage messages of an electronic delivery address and fetch delivery evidence.

| Item | Finding |
|---|---|
| Institution | Ministry of Digital Affairs (MC); public provider Poczta Polska; docs by COI |
| Area | E-government and identity |
| Protocol | REST, JSON, OpenAPI 3.0.3. |
| Authentication | OAuth2 client credentials with a JWT client assertion signed by an X.509 key; access tokens live 5 minutes; the host clock must be in sync. |
| Quotas | Attachment size limits are in the technical design (unverified). |
| Personal data | Yes: senders, recipients and message content. |
| Test environment | Yes: an INT environment for public and non-public entities. |
| Terms and legal basis | API free (unverified); in production non-public entities need a paid qualified certificate. The Electronic Delivery Act and the service regulations apply. |
| Outputs | Delivery evidence has legal effect. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor`; token handling is set by the OAuth2 ADR. |
| Official .NET library | None. An official OpenAPI document is published. |
| Proposed package | `OpenUrzednik.MC.EDelivery` (if it is ever reconsidered) |
| Tier | [Probably not implementing](../../ROADMAP.md#probably-not-implementing) |
| Sources | Checked 2026-12-17: <https://www.gov.pl/web/e-doreczenia/interfejsy-api> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
