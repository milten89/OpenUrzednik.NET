# CEIDG data warehouse API v3

Data of sole traders and civil partnership partners registered in CEIDG: search by many criteria, full entries (addresses, PKD, status, bans, bankruptcies, succession management), change lists and report files.

| Item | Finding |
|---|---|
| Institution | Ministry of Development and Technology (MRiT) |
| Area | Business registers, law and justice |
| Protocol | REST, HTTP GET, JSON; reports as ZIP files; TLS 1.2. |
| Authentication | A JWT bearer token after a Biznes.gov.pl account and an approved application; how the token is issued is not public (unverified). |
| Quotas | 1000 requests per 60 minutes; change queries of up to 5 days are recommended. |
| Personal data | Yes: entries belong to natural persons (names, addresses, contact data). |
| Test environment | Yes: a test environment, but no public test token. |
| Terms and legal basis | Free according to a secondary source (unverified); API terms not found (unverified). |
| Outputs | Register data. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Ceidg` |
| Tier | [Tier 3: SOAP and credentials](../../ROADMAP.md#tier-3-soap-and-credentials) |
| Sources | Checked 2026-12-17: <https://akademia.biznes.gov.pl/hurtownia-danych/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
