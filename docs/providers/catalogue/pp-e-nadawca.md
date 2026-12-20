# Poczta Polska Elektroniczny Nadawca WebAPI

Prepares domestic and international shipments: labels, dispatch books, courier orders, returns, complaints, post office lookups and electronic return receipts.

| Item | Finding |
|---|---|
| Institution | Poczta Polska S.A. |
| Area | Transport, post and cities |
| Protocol | SOAP 1.1 (WSDL), TLS 1.2 or newer; spec WebAPI w97. |
| Authentication | HTTP Basic with an e-Nadawca account; business use under an agreement with Poczta Polska. |
| Quotas | No limits published; some operations can be restricted by IP. |
| Personal data | Yes: sender and recipient names and addresses; kept 410 days by Poczta Polska. |
| Test environment | Yes: an integration environment; accounts through the account manager. |
| Terms and legal basis | API free; postal services priced by agreement (unverified). |
| Outputs | Shipments created through the API are real orders. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. |
| Official .NET library | None as a package; official C# and VB sample projects don't count as a library. |
| Proposed package | `OpenUrzednik.PP.ENadawca` |
| Tier | [Tier 3: SOAP and credentials](../../ROADMAP.md#tier-3-soap-and-credentials) |
| Sources | Checked 2026-12-17: <https://e-nadawca.poczta-polska.pl/?action=GetAbout> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
