# ELI API (Journal of Laws and Monitor Polski)

Legal acts published in Dziennik Ustaw and Monitor Polski, identified by the European Legislation Identifier: metadata, status, references between acts, structure and texts in HTML and PDF. It covers the acts of ISAP, which has no API of its own (unverified).

| Item | Finding |
|---|---|
| Institution | Chancellery of the Sejm |
| Area | Business registers, law and justice |
| Protocol | REST, HTTP GET, JSON, OpenAPI 3.0.3; mirrored at `eli.gov.pl/api`. |
| Authentication | None. |
| Quotas | None stated; the Sejm API's 60 requests a minute on the same host is a safe assumption (unverified). |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | No data licence stated (unverified). Official texts of acts are free of copyright under Polish copyright law (unverified against the API docs). |
| Outputs | Texts from the official journals; whether the API copy has legal force is not stated. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. Unofficial: `PolishOpenData.Eli` (not checked). |
| Proposed package | `OpenUrzednik.Sejm.Eli` (the Chancellery of the Sejm runs two APIs, so ADR-0016 gives it an institution prefix) |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://api.sejm.gov.pl/eli.html>, <https://api.sejm.gov.pl/eli/openapi/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
