# ZSMOPL (monitoring of medicinal product trade)

Wholesalers, pharmacies and marketing authorisation holders report trade, stock, shortages and delivery plans of medicinal products.

| Item | Finding |
|---|---|
| Institution | e-Health Centre (CeZ) |
| Area | Health |
| Protocol | SOAP with WS-Security (signed messages; signed answers). |
| Authentication | Messages signed with the reporting entity's certificate registered in ZSMOPL. |
| Quotas | Not documented. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | Yes: an evaluation environment. |
| Terms and legal basis | Only for reporting entities. Pharmaceutical Law (articles unverified). |
| Outputs | Reports have legal effect. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. |
| Official .NET library | None. CeZ publishes a .NET Framework WCF integration guide, which doesn't count as a library. |
| Proposed package | `OpenUrzednik.Cez.Zsmopl` |
| Tier | [Tier 8: restricted APIs](../../ROADMAP.md#tier-8-restricted-apis) |
| Sources | Checked 2026-12-17: <https://ezdrowie.gov.pl/portal/home/dla-dostawcow/interfejsy> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
