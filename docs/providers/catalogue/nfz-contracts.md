# NFZ Contracts API

Contracts of the NFZ regional branches with healthcare providers: providers, agreements, plans and monthly plans, plus dictionaries of service types, contract products and orthopaedic supplies.

| Item | Finding |
|---|---|
| Institution | National Health Fund (NFZ), head office |
| Area | Health |
| Protocol | REST, HTTP GET, JSON (default) or XML, OpenAPI; version 1.2. |
| Authentication | None in practice: the spec declares an `ApiKey` header, but calls without a key succeeded on 2026-12-17, and no way to get a key is documented. |
| Quotas | 10 requests a second per IP address. |
| Personal data | Provider names and addresses; no patient data. |
| Test environment | None documented. |
| Terms and legal basis | NFZ regulations: name the source (`api.nfz.gov.pl`), don't overload or modify the data; NFZ can block a user. No data licence stated (unverified). |
| Outputs | Informational. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. An official OpenAPI document is published. |
| Proposed package | `OpenUrzednik.Nfz.Contracts` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://api.nfz.gov.pl/app-umw-api/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
