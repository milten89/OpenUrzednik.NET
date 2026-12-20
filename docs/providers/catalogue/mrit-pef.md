# PEF electronic invoicing platform (Broker PEF API)

Structured invoices and other procurement documents between suppliers and public buyers, connected to Peppol and, since 2026, to KSeF.

| Item | Finding |
|---|---|
| Institution | Ministry of Development and Technology (MRiT); API run by Broker PEFexpert |
| Area | Finance, tax and customs |
| Protocol | REST, JSON plus UBL or CEFACT XML documents, OpenAPI 3.0. |
| Authentication | OAuth2 client credentials for an API user created in the Broker PEF web app. |
| Quotas | Documents sent on to KSeF: up to 2 MB. No rate limits published (unverified). |
| Personal data | Business documents can name contact persons (not assessed). |
| Test environment | Yes: an integration environment linked to the KSeF demo. |
| Terms and legal basis | Free (unverified). Legal basis: the 2018 act on e-invoicing in public procurement. |
| Outputs | Invoices sent have legal effect. |
| Dependencies | None expected: REST/JSON through `RestRequestExecutor`; token handling is set by the OAuth2 ADR. |
| Official .NET library | None. An official OpenAPI document is published. |
| Proposed package | `OpenUrzednik.Pef` |
| Tier | [Tier 3: SOAP and credentials](../../ROADMAP.md#tier-3-soap-and-credentials) |
| Sources | Checked 2026-12-17: <https://efaktura.gov.pl/uslugi-pef/informacje-dla-integratorow/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
