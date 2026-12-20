# e-TOLL interfaces for operators and partners

Machine interfaces exist only for entities admitted by KAS: on-board unit and location system operators, fleet card issuers and e-ticket partners. Their specifications are public; there is no open API.

| Item | Finding |
|---|---|
| Institution | National Revenue Administration (KAS), e-TOLL system |
| Area | Transport, post and cities |
| Protocol | REST/JSON (OpenAPI fragments), sFTP and VPN. |
| Authentication | A client TLS certificate from the e-TOLL CA and an IP whitelist; OAuth2 for operator feedback; VPN and an API key for card issuers and partners. |
| Quotas | One location package a minute; 20 requests a second over VPN for card issuers. |
| Personal data | Yes: vehicle locations. |
| Test environment | Integration tests as part of admission. |
| Terms and legal basis | Admission, a contract with KAS and, for card issuers, a security deposit. |
| Outputs | Location data used for toll billing. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.MF.ETollOperators` |
| Tier | [Tier 8: restricted APIs](../../ROADMAP.md#tier-8-restricted-apis) |
| Sources | Checked 2026-12-17: <https://etoll.gov.pl/en/obu-and-zsl-operators/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
