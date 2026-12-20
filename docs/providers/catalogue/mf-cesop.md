# CESOP payment data from payment service providers

Payment service providers report cross-border payments each quarter; KAS forwards them to the EU CESOP system. Goes through the JPK gateway (see [the JPK gateway file](mf-jpk-gateway.md)).

| Item | Finding |
|---|---|
| Institution | National Revenue Administration (KAS) |
| Area | Finance, tax and customs |
| Protocol | XML (PaymentData schema 4-03) sent through the JPK gateway; a web application is the manual alternative. |
| Authentication | As for the JPK gateway; representatives register separately. |
| Quotas | As for the JPK gateway; quarterly deadlines. |
| Personal data | Yes: payees, some of them natural persons. |
| Test environment | Yes: the JPK test gateway, with fictitious data only. |
| Terms and legal basis | Free. Directive 2020/284; applies from 2024-01-01. |
| Outputs | Reports have legal effect. |
| Dependencies | Set by the XAdES signing ADR (XML signatures, and AES/RSA encryption from the BCL). |
| Official .NET library | None. XSD files are published. |
| Proposed package | Part of `OpenUrzednik.MF.Jpk`, as a document type (maintainer's direction, 2026-12-20; the provider ADR records it) |
| Tier | [Tier 5: signed submissions](../../ROADMAP.md#tier-5-signed-submissions) |
| Sources | Checked 2026-12-17: <https://www.gov.pl/web/kas/dostawcy-uslug-platniczych> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
