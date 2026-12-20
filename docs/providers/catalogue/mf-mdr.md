# MDR API (tax scheme reporting)

Sends tax scheme reports (MDR-1 to MDR-4), returns their status and UPO, and checks a tax scheme number.

| Item | Finding |
|---|---|
| Institution | Ministry of Finance (MF), National Revenue Administration |
| Area | Finance, tax and customs |
| Protocol | REST, multipart upload plus JSON; OpenAPI 3.0.0 and a Postman collection. |
| Authentication | No login: each XML is signed with a qualified signature (XAdES or CAdES, detached). |
| Quotas | No rate or size limits stated (unverified). |
| Personal data | Yes: taxpayers and promoters, some natural persons. |
| Test environment | Yes: a test environment. |
| Terms and legal basis | Free. Tax Ordinance, chapter 11a. |
| Outputs | A UPO confirms filing. |
| Dependencies | Set by the XAdES signing ADR (XML signatures, and AES/RSA encryption from the BCL). |
| Official .NET library | None. An official OpenAPI document is published. |
| Proposed package | `OpenUrzednik.MF.Mdr` |
| Tier | [Tier 5: signed submissions](../../ROADMAP.md#tier-5-signed-submissions) |
| Sources | Checked 2026-12-17: <https://podatki.gov.pl/mdr> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
