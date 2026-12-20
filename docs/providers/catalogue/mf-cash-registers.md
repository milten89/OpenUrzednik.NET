# CRK online cash register protocol

Online cash registers send receipts, invoices, daily reports and events to the central repository in real time; only fiscal devices of approved producers can connect.

| Item | Finding |
|---|---|
| Institution | Ministry of Finance (MF), Central Cash Register Repository |
| Area | Finance, tax and customs |
| Protocol | REST over HTTPS with signed and encrypted commands; Azure Event Hub for documents. |
| Authentication | Mutual TLS with the device certificate; a SAS token for the Event Hub. |
| Quotas | Not stated (unverified). |
| Personal data | Sales data. |
| Test environment | Yes: test services, test CA certificates and a SoapUI project. |
| Terms and legal basis | Fiscal devices only. VAT Act article 111. |
| Outputs | Fiscal records with legal effect. |
| Dependencies | Event Hub transport needs an assessment (the Azure SDK would be a dependency). |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.MF.CashRegisters` |
| Tier | [Tier 8: restricted APIs](../../ROADMAP.md#tier-8-restricted-apis) |
| Sources | Checked 2026-12-17: <https://podatki.gov.pl/podatki-firmowe/vat/kasy-rejestrujace/kasy-online/dokumentacja> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
