# National Library data API (data.bn.org.pl)

Bibliographic records of BN and connected catalogues, authority records of BN and MeSH-Pol, downloadable databases and OAI-PMH harvesting.

| Item | Finding |
|---|---|
| Institution | National Library of Poland (BN) |
| Area | Education, science and culture |
| Protocol | REST, HTTP GET; JSON, XML, MARCXML or MARC 21 (ISO 2709); OAI-PMH. No OpenAPI. |
| Authentication | None. |
| Quotas | Up to 100 records per request; no rate limits published. |
| Personal data | Authority records name authors (public bibliographic data). |
| Test environment | None documented. |
| Terms and legal basis | Data released under CC0 1.0. |
| Outputs | Catalogue data. |
| Dependencies | None expected for JSON; a MARC reader would be an extra dependency (assessment). |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.BN.Catalogue` |
| Tier | [Tier 2: open REST and HTTP APIs](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| Sources | Checked 2026-12-17: <https://data.bn.org.pl/docs> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
