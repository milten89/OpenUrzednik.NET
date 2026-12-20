# SAOS (court judgments analysis system)

Collects judgments of common courts, the Supreme Court, the Constitutional Tribunal and the National Appeals Chamber, and offers search, single-record reads and a bulk dump with incremental updates. The official court portals publish no documented API.

| Item | Finding |
|---|---|
| Institution | A consortium led by ICM, University of Warsaw (not a public body) |
| Area | Business registers, law and justice |
| Protocol | REST, HTTP GET, JSON only. No OpenAPI. |
| Authentication | None. |
| Quotas | No limit stated (unverified); the dump API is the way to download in bulk. Pages hold 10 to 100 items. |
| Personal data | Judgments are published by the courts; anonymisation is the courts' (not assessed). |
| Test environment | None documented. |
| Terms and legal basis | No data licence stated (unverified). |
| Outputs | Copies of judgments; not an official publication. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor` with source-generated JSON. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Saos` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://www.saos.org.pl/help/index.php/dokumentacja-api> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
