# Poczta Polska shipment tracking

Events and statuses of letters, parcels and Pocztex shipments. A public variant checks one item per call; a business variant takes up to 500 items from approved IP addresses. A REST variant exists too.

| Item | Finding |
|---|---|
| Institution | Poczta Polska S.A. |
| Area | Transport, post and cities |
| Protocol | SOAP (WSDL), WS-Security UsernameToken (unverified); the REST base URL is unverified. |
| Authentication | Public: a shared account published by Poczta Polska. Business: own credentials and an IP allow-list. |
| Quotas | One item per call (public) or up to 500 (business). |
| Personal data | Shipment events; recipients aren't named (not assessed). |
| Test environment | None documented. |
| Terms and legal basis | The data may not be changed and may only inform customers about their shipments (from a search snippet, unverified). |
| Outputs | Informational. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.PP.Tracking` |
| Tier | [Tier 3: SOAP and credentials](../../ROADMAP.md#tier-3-soap-and-credentials) |
| Sources | Checked 2026-12-17: <https://www.poczta-polska.pl/dla-biznesu/wsparcie/integracje/systemy-sledzenia/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
