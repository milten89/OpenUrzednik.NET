# PUESC web service channel (customs and excise)

A generic channel through which an external system sends XML documents to KAS customs and excise systems and fetches their answers; an e-mail channel exists too.

| Item | Finding |
|---|---|
| Institution | National Revenue Administration (KAS), Ministry of Finance |
| Area | Finance, tax and customs |
| Protocol | SOAP with WS-Addressing and WS-Security (WSDL). |
| Authentication | A free PUESC portal account (login is the user's e-mail); WS-Security UsernameToken with a non-standard password digest built from a SHA-1 hash of the password. |
| Quotas | One XML document and one attachment per request, 15 MB each; `GetDocuments` returns up to 100 messages over at most 10 days. Concurrent-call limits apply globally, per system and per user. |
| Personal data | Depends on the document type (customs declarations name people and companies). |
| Test environment | Yes: test web services and a test portal. |
| Terms and legal basis | Free. |
| Outputs | Documents sent have legal effect in customs and excise procedures. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. The custom password digest needs a hand-written header. |
| Official .NET library | None. WSDL and XSD packages are published. |
| Proposed package | `OpenUrzednik.MF.Puesc` |
| Tier | [Tier 3: SOAP and credentials](../../ROADMAP.md#tier-3-soap-and-credentials) |
| Sources | Checked 2026-12-17: <https://puesc.gov.pl/en/uslugi/uslugi-sieciowe-informacje-i-specyfikacje> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
