# NFZ Statistics API: hospital services (JGP)

Statistics of NFZ-funded hospital services by patient group (JGP) and other hospital service catalogues, in general, billing and medical views. Built in the NFZ open-data project.

| Item | Finding |
|---|---|
| Institution | National Health Fund (NFZ), head office |
| Area | Health |
| Protocol | REST, HTTP GET, JSON (default) or XML, Swagger 2.0. |
| Authentication | None. |
| Quotas | 10 requests a second per IP address. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | NFZ regulations: name the source (`api.nfz.gov.pl`), don't overload or modify the data; NFZ can block a user. No data licence stated (unverified). |
| Outputs | Statistical data reported by contracted providers. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. An official Swagger document is published. |
| Proposed package | `OpenUrzednik.Nfz.Statistics`: one package for the four statistics apps of api.nfz.gov.pl (maintainer's direction, 2026-12-20; the provider ADR records it and how it fits ADR-0016's one package per API) |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://api.nfz.gov.pl/>, <https://api.nfz.gov.pl/app-stat-api-jgp/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
