# Register of illegal gambling domains

Internet domains that offer gambling against the Gambling Act; operators must block them. Registered receivers can also get change notifications.

| Item | Finding |
|---|---|
| Institution | Ministry of Finance (MF) |
| Area | Finance, tax and customs |
| Protocol | HTTP GET returning XML; push notifications by HTTP POST to registered receivers. |
| Authentication | None. |
| Quotas | No limits published; a web application firewall blocked repeated automated requests during the check. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | Version 1.1 of the spec calls the `www` address a test address (unverified). |
| Terms and legal basis | No terms or licence found. Duties of operators and payment providers not read in the act (unverified). |
| Outputs | Register data. |
| Dependencies | Set by the file-export ADR; ZIP and XML readers are in the BCL. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.MF.GamblingDomains` |
| Tier | [Tier 4: file exports](../../ROADMAP.md#tier-4-file-exports) |
| Sources | Checked 2026-12-17: <https://hazard.mf.gov.pl/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
