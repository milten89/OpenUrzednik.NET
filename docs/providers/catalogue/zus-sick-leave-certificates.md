# ZUS e-ZLA for medical office software

Medical office software issues and manages electronic sick-leave certificates: reserves numbers, sends signed certificates, cancels them and reads patient and payer data.

| Item | Finding |
|---|---|
| Institution | Social Insurance Institution (ZUS) |
| Area | Social insurance and labour |
| Protocol | SOAP (WSDL). |
| Authentication | A shared technical HTTP login, then a doctor's session opened with a signed login (qualified signature, ZUS certificate or personal signature). |
| Quotas | Per-user and daily call limits; repeated breaches block the user for an escalating time. |
| Personal data | Yes: patients' health data. |
| Test environment | A simulator for software producers, on request. |
| Terms and legal basis | Doctors and their software only. |
| Outputs | Certificates have legal effect. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. Set by the XAdES signing ADR (XML signatures, and AES/RSA encryption from the BCL). |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Zus.SickLeaveCertificates` |
| Tier | [Tier 8: restricted APIs](../../ROADMAP.md#tier-8-restricted-apis) |
| Sources | Checked 2026-12-17: <https://www.zus.pl/web/biuletyn-informacji-publicznej/inne/wymagania-dla-oprogramowania-interfejsowego/aplikacje-gabinetowe-e-zwolnienia-> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
