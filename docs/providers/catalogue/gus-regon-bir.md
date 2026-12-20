# GUS BIR (REGON register web service)

Searches the REGON register by REGON, NIP or KRS and returns full and summary reports on entities and their local units: name, address, legal form, PKD codes and key dates.

| Item | Finding |
|---|---|
| Institution | Statistics Poland (GUS), run by its IT centre |
| Area | Business registers, law and justice |
| Protocol | SOAP 1.2 with WS-Addressing and MTOM (a WCF service); the reports are XML strings inside the SOAP answer. |
| Authentication | A 20-character user key; `Zaloguj` returns a session id sent in the `sid` HTTP header. A session ends after `Wyloguj` or 60 minutes and only works from the IP address that opened it. |
| Quotas | Per app instance: 3 to 4 requests a second, 120 to 200 a minute and 6000 to 10000 an hour depending on the time of day. Every identifier in a batch search counts as a query, and so do logins. Going over the limits doesn't block access at once; GUS notifies the user. |
| Personal data | Entries of sole traders hold their names and business addresses; phone and fax are hidden for persons registered in CEIDG. |
| Test environment | Yes: a test service with a public test key; its database is an old copy (mostly as of 2014-11-08) with anonymised surnames and addresses. |
| Terms and legal basis | Free. Production keys come by e-mail application to GUS. The rules forbid scanning identifiers in sequence to copy the register. |
| Outputs | Batch searches take up to 20 identifiers (ADR-0016); partial results need checking in the provider ADR. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. |
| Official .NET library | None. Unofficial: `REGON`, `Gus.Regon.BIR11.Proxy`, `SolidCompany.Interop.Gus` (not checked). |
| Proposed package | `OpenUrzednik.Gus.Regon` (fixed by ADR-0016) |
| Tier | [Tier 1: KRS and GUS BIR](../../ROADMAP.md#tier-1-krs-and-gus-bir) |
| Sources | Checked 2026-12-17: <https://api.stat.gov.pl/Home/RegonApi>, <https://wyszukiwarkaregon.stat.gov.pl/wsBIR/wsdl/UslugaBIRzewnPubl-ver11-prod.wsdl> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
