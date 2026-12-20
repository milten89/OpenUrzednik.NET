# DPI (DAC7) reports of digital platform operators

Digital platform operators register (DPI-FR) and send yearly reports on reportable sellers (DPI-IS) under the DAC7 directive. Goes through the JPK gateway (see [the JPK gateway file](mf-jpk-gateway.md)).

| Item | Finding |
|---|---|
| Institution | National Revenue Administration (KAS) |
| Area | Finance, tax and customs |
| Protocol | XML documents (XSD) sent through the JPK gateway; a web wizard is the manual alternative. |
| Authentication | As for the JPK gateway: a qualified or trusted profile signature (XAdES); authorisation data are allowed for DPI-IS. |
| Quotas | As for the JPK gateway. The pages cite JPK specs 4.3.1, 5.2.0 and the current 5.8.0 without reconciling them (unverified which applies). |
| Personal data | Yes: data of sellers, many of them natural persons. |
| Test environment | Yes: the JPK test gateway, with fictitious data only. |
| Terms and legal basis | Free. Directive 2021/514. |
| Outputs | Reports have legal effect; files with business-rule errors are rejected. |
| Dependencies | Set by the XAdES signing ADR (XML signatures, and AES/RSA encryption from the BCL). |
| Official .NET library | None. XSD files are published. |
| Proposed package | Part of `OpenUrzednik.MF.Jpk`, as a document type (maintainer's direction, 2026-12-20; the provider ADR records it) |
| Tier | [Tier 5: signed submissions](../../ROADMAP.md#tier-5-signed-submissions) |
| Sources | Checked 2026-12-17: <https://www.gov.pl/web/kas/struktury-dpi-dla-operatorow-platform> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
