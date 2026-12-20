# Register of units cooperating with State Medical Rescue (RJWPRM) export

Units that cooperate with the State Medical Rescue system (fire brigades, police, water rescue, social organisations), with REGON, addresses and contact data; about 5600 units in a 13 MB XML file on 2026-12-17.

| Item | Finding |
|---|---|
| Institution | e-Health Centre (CeZ) |
| Area | Health |
| Protocol | HTTP file export (XML, XLSX) from the public site; the client must keep a cookie set by an ASP.NET redirect. No XSD. |
| Authentication | None. |
| Quotas | No limits documented. |
| Personal data | Contact phone numbers and e-mails of units: GDPR applies (legal assessment unverified). |
| Test environment | None documented. |
| Terms and legal basis | No API docs, versioning or limits published (unverified). |
| Outputs | Register data. |
| Dependencies | Set by the file-export ADR; ZIP and XML readers are in the BCL. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Cez.RescueUnits` |
| Tier | [Tier 4: file exports](../../ROADMAP.md#tier-4-file-exports) |
| Sources | Checked 2026-12-17: <https://rjwprm.ezdrowie.gov.pl/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
