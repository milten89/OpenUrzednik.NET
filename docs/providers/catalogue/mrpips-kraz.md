# API_KRAZ (register of employment agencies)

Active and suspended employment agencies from the national register kept by voivodeship labour offices, with addresses, legal form, KRS and certificates.

| Item | Finding |
|---|---|
| Institution | Ministry of Family, Labour and Social Policy (MRPiPS) |
| Area | Social insurance and labour |
| Protocol | REST, JSON, GET and POST variants. No OpenAPI; a PDF instruction. |
| Authentication | An `ApiKey` header; the key follows a signed application that names the client's IP address. |
| Quotas | Data only between 17:00 and 07:00 (state as of 16:00), and at most 20 requests per cycle per entity. |
| Personal data | Agencies can be sole traders (not assessed). |
| Test environment | None published (unverified). |
| Terms and legal basis | Free. Data may not be modified or published when outdated; the ministry monitors use. Legal basis: the 2025 Labour Market Act. |
| Outputs | Register data. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Mrpips.EmploymentAgencies` |
| Tier | [Tier 3: SOAP and credentials](../../ROADMAP.md#tier-3-soap-and-credentials) |
| Sources | Checked 2026-12-17: <https://stor.praca.gov.pl/api/plik/informacja/instrukcja_pobierania_kraz> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
