# SENT (monitoring of goods transport)

Notifications for road and rail transport of sensitive goods such as fuels and alcohol, sent through the PUESC channel or the dedicated SENT DIRECT channels.

| Item | Finding |
|---|---|
| Institution | National Revenue Administration (KAS) |
| Area | Finance, tax and customs |
| Protocol | SOAP (WSDL) on PUESC and SENT DIRECT; SENT-GEO for location data (spec not read). |
| Authentication | A free PUESC portal account (login is the user's e-mail); WS-Security UsernameToken with a non-standard password digest built from a SHA-1 hash of the password. |
| Quotas | PUESC limits apply to the PUESC channel; DIRECT limits unverified. DIRECT retries answers after 30, 300 and 600 seconds. |
| Personal data | Carrier, sender and recipient data. |
| Test environment | Yes: a SENT DIRECT test service. |
| Terms and legal basis | Free. The goods transport monitoring act applies. |
| Outputs | Notifications have legal effect. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. |
| Official .NET library | None. A WSDL is published. |
| Proposed package | `OpenUrzednik.MF.Sent` (or document types of `OpenUrzednik.MF.Puesc`; decided in the PUESC provider ADR) |
| Tier | [Tier 3: SOAP and credentials](../../ROADMAP.md#tier-3-soap-and-credentials) |
| Sources | Checked 2026-12-17: <https://puesc.gov.pl/uslugi/uslugi-sieciowe-informacje-i-specyfikacje/system-sent> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
