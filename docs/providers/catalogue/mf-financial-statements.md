# e-Sprawozdania Finansowe (financial statements for entities outside KRS)

CIT and PIT taxpayers that aren't in the KRS file their financial statements with the Head of KAS through this API (init, upload, finish, status).

| Item | Finding |
|---|---|
| Institution | Ministry of Finance (MF), National Revenue Administration |
| Area | Finance, tax and customs |
| Protocol | REST; XML in, JSON out; a PDF spec and XSD schemas, no OpenAPI. |
| Authentication | No API credentials: the request and the statement are signed (XAdES-BES) with a qualified signature, a trusted profile or a personal signature; the package is encrypted with AES-256 and the key with the MF certificate. |
| Quotas | Up to 50 MB per upload, 10 files per ZIP and 99 signatures per document. |
| Personal data | Signers' data; statements of sole traders. |
| Test environment | Yes: a test environment with test NIPs; certificate checks can be switched off there. |
| Terms and legal basis | Free (unverified). |
| Outputs | Filing has legal effect. |
| Dependencies | Set by the XAdES signing ADR (XML signatures, and AES/RSA encryption from the BCL). |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.MF.FinancialStatements` |
| Tier | [Tier 5: signed submissions](../../ROADMAP.md#tier-5-signed-submissions) |
| Sources | Checked 2026-12-17: <https://www.podatki.gov.pl/e-sprawozdania-finansowe/e-sprawozdania-finansowe> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
