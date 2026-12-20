# Sejm API

Data on the work of the Sejm per term: MPs, clubs, committees and their sittings, interpellations, prints, legislative processes, sittings with transcripts and votes.

| Item | Finding |
|---|---|
| Institution | Chancellery of the Sejm |
| Area | Business registers, law and justice |
| Protocol | REST, HTTP GET, JSON (plus PDF, HTML and JPG resources), OpenAPI 3.0.3. |
| Authentication | None, but every client must send a stable `User-Agent` that names the app and a contact address. |
| Quotas | 60 requests a minute per client; `429` with an optional `Retry-After`. List endpoints page with `offset` and `limit` (up to 5000). |
| Personal data | Public data of MPs (names, photos, votes). |
| Test environment | None documented. |
| Terms and legal basis | No data licence on the documentation page (unverified). Clients that break the User-Agent rule can be blocked. |
| Outputs | Informational data. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. Unofficial: `PolishOpenData.Sejm`, `SejmNet` (not checked). |
| Proposed package | `OpenUrzednik.Sejm.Proceedings` (the Chancellery of the Sejm runs two APIs, so ADR-0016 gives it an institution prefix) |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://api.sejm.gov.pl/sejm.html>, <https://api.sejm.gov.pl/sejm/openapi/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
