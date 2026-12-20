# ZUS EWD (electronic exchange of insurance documents)

Payroll software sends insurance documents in the KEDU format and gets confirmations; the same services deliver update packages and payer data for Interaktywny Płatnik Plus.

| Item | Finding |
|---|---|
| Institution | Social Insurance Institution (ZUS) |
| Area | Social insurance and labour |
| Protocol | SOAP 1.2 (WCF-style WSDL, WS-Addressing, MTOM). |
| Authentication | No transport login: each package is signed (qualified or personal signature) and encrypted for the ZUS certificate (CMS or ASiC with CAdES, or XML encryption with XAdES). |
| Quotas | No limits published (unverified). |
| Personal data | Yes: insured persons' data. |
| Test environment | Yes: the PT2 environment. Software made available to payers must first pass ZUS acceptance tests. |
| Terms and legal basis | Free. |
| Outputs | Documents have legal effect. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. Set by the XAdES signing ADR (XML signatures, and AES/RSA encryption from the BCL). CAdES and ASiC need assessment. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Zus.Ewd` (if it is ever reconsidered) |
| Tier | [Probably not implementing](../../ROADMAP.md#probably-not-implementing) |
| Sources | Checked 2026-12-17: <https://www.zus.pl/web/biuletyn-informacji-publicznej/inne/wymagania-dla-oprogramowania-interfejsowego/dokumenty-ubezpieczeniowe> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
