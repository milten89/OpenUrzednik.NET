# API_RIS (register of training institutions)

Training institutions registered with voivodeship labour offices, their courses and adult vocational preparation programmes.

| Item | Finding |
|---|---|
| Institution | Ministry of Family, Labour and Social Policy (MRPiPS) |
| Area | Social insurance and labour |
| Protocol | REST, JSON, GET and POST variants. No OpenAPI. |
| Authentication | An `ApiKey` header after a signed application. |
| Quotas | Data only between 17:00 and 07:00, at most 20 requests per cycle per entity. |
| Personal data | Institutions can be sole traders (not assessed). |
| Test environment | None published (unverified). |
| Terms and legal basis | Free; the KRAZ conditions apply. Legal basis cited in the terms is unverified. |
| Outputs | Register data. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Mrpips.TrainingInstitutions` |
| Tier | [Tier 3: SOAP and credentials](../../ROADMAP.md#tier-3-soap-and-credentials) |
| Sources | Checked 2026-12-17: <https://stor.praca.gov.pl/api/plik/informacja/instrukcja_pobierania_ris> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
