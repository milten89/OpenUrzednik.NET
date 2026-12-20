# KRS open API (National Court Register)

Returns the data of an entity in the National Court Register as the current or the full extract (entrepreneurs register `P` and associations register `S`), plus a bulletin of the KRS numbers that changed on a given day or hour.

| Item | Finding |
|---|---|
| Institution | Ministry of Justice (MS), Central KRS Information |
| Area | Business registers, law and justice |
| Protocol | REST, HTTP GET, JSON. No OpenAPI or WSDL is published. |
| Authentication | None. |
| Quotas | No limit or terms of use are documented (unverified whether throttling exists). |
| Personal data | Names and PESEL numbers of natural persons are masked in the answers. Board members and partners still appear by masked name. |
| Test environment | None documented. |
| Terms and legal basis | No API terms or data licence on the API page (unverified). ADR-0016 records the 2025 amendment of the KRS Act (Dz.U. 2025 poz. 1556), which adds access by administrative decision and penalties for unauthorised network access; how it applies to the open API is unverified and needs a legal check before implementation. |
| Outputs | The answers mirror the current and full extracts; whether they count as an official extract is not stated. Bulletin data start on 2021-12-08. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. Unofficial: `PolishOpenData.Krs` (not checked). |
| Proposed package | `OpenUrzednik.Krs` (fixed by ADR-0016) |
| Tier | [Tier 1: KRS and GUS BIR](../../ROADMAP.md#tier-1-krs-and-gus-bir) |
| Sources | Checked 2026-12-17: <https://prs.ms.gov.pl/krs/openApi>, <https://www.gov.pl/web/sprawiedliwosc/uzyskiwanie-informacji-z-krs> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
