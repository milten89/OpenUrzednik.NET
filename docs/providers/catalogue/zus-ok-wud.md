# ZUS OK-WUD (data requests of authorised institutions)

Institutions entitled by law (bailiffs, tax offices, courts, banks and about 70 others) send data requests to ZUS and download the answers.

| Item | Finding |
|---|---|
| Institution | Social Insurance Institution (ZUS) |
| Area | Social insurance and labour |
| Protocol | SOAP 1.2; the WSDL is published inside a DOCX. |
| Authentication | WS-Security with a certificate from ZUS, HTTP Basic from ZUS and a session opened with a qualified signature. |
| Quotas | No limits published. |
| Personal data | Yes: insured persons' data. |
| Test environment | None published. |
| Terms and legal basis | Only for authorised institutions. |
| Outputs | Official answers with legal effect. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. Set by the XAdES signing ADR (XML signatures, and AES/RSA encryption from the BCL). |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Zus.OkWud` |
| Tier | [Tier 8: restricted APIs](../../ROADMAP.md#tier-8-restricted-apis) |
| Sources | Checked 2026-12-17: <https://www.zus.pl/web/biuletyn-informacji-publicznej/inne/wymagania-dla-oprogramowania-interfejsowego> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
