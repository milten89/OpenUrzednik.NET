# MF e-Deklaracje gateway

Accepts tax returns and applications as XML documents in the official forms and returns a reference number; the official receipt (UPO) is then fetched by that number.

| Item | Finding |
|---|---|
| Institution | Ministry of Finance (MF), National Revenue Administration |
| Area | Finance, tax and customs |
| Protocol | SOAP 1.1 and 1.2 (WSDL `GateService`), HTTPS. |
| Authentication | No session: each document carries a qualified signature (XAdES or CAdES) or, for natural persons only, authorisation data (NIP or PESEL, name, birth date and an income figure from an earlier return). |
| Quotas | No limits stated. SHA-1 signatures are rejected since 2018-07-01. |
| Personal data | Yes: tax returns of persons. |
| Test environment | Yes: a test gateway. |
| Terms and legal basis | Free. |
| Outputs | A UPO confirms filing and has legal effect. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. Set by the XAdES signing ADR (XML signatures, and AES/RSA encryption from the BCL). |
| Official .NET library | None. The spec PDF contains the WSDL and XSD. |
| Proposed package | `OpenUrzednik.MF.EDeclarations` |
| Tier | [Tier 5: signed submissions](../../ROADMAP.md#tier-5-signed-submissions) |
| Sources | Checked 2026-12-17: <https://www.podatki.gov.pl/e-deklaracje/dokumentacja-it/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
