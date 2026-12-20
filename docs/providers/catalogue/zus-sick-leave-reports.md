# ZUS e-ZLA reports for payers

Lets a contribution payer download the collective sick-leave (e-ZLA) reports that ZUS generates overnight from a schedule the payer sets on PUE/eZUS, without logging in to the portal.

| Item | Finding |
|---|---|
| Institution | Social Insurance Institution (ZUS) |
| Area | Social insurance and labour |
| Protocol | SOAP 1.1 (WSDL); each report is a password-protected ZIP with an XML file. |
| Authentication | A shared technical HTTP login published by ZUS, plus the e-mail, service password and NIP the payer set in the report schedule. |
| Quotas | `dataOd` must be within the last 30 days. |
| Personal data | Yes: employees' sick-leave certificates (health-related data). |
| Test environment | None published (unverified). |
| Terms and legal basis | Free. The report XML got a new root element on 2026-02-13. |
| Outputs | Copies of certificates issued by doctors. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. Password-protected ZIP needs checking against the BCL (unverified). |
| Official .NET library | None. A WSDL is published. |
| Proposed package | `OpenUrzednik.Zus.SickLeaveReports` |
| Tier | [Tier 3: SOAP and credentials](../../ROADMAP.md#tier-3-soap-and-credentials) |
| Sources | Checked 2026-12-17: <https://www.zus.pl/web/biuletyn-informacji-publicznej/inne/wymagania-dla-oprogramowania-interfejsowego/usluga-do-pobierania-raportow-e-zla-dla-platnikow> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
