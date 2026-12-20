# CERT Polska warning list (dangerous domains)

Phishing and fraud domains that CERT Polska keeps 24/7 and that telecom operators must block.

| Item | Finding |
|---|---|
| Institution | NASK PIB, CERT Polska |
| Area | E-government and identity |
| Protocol | Static files over HTTPS in TXT, CSV, JSON, XML, hosts, Adblock, MikroTik and DNS RPZ formats; XSD and JSON Schema published. |
| Authentication | None. |
| Quotas | Refresh blocklists every 5 minutes; the files hold the last 6 months. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | Free for any use, commercial included; you may not suggest a partnership with NASK. Legal basis: articles 20 and 21 of the 2023 act on combating abuse in electronic communications. |
| Outputs | Domains on the list are blocked by operators; holders can object through UKE. |
| Dependencies | Set by the file-export ADR; ZIP and XML readers are in the BCL. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Nask.WarningList` |
| Tier | [Tier 4: file exports](../../ROADMAP.md#tier-4-file-exports) |
| Sources | Checked 2026-12-17: <https://cert.pl/lista-ostrzezen/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
