# GDDKiA national access point for traffic data (DATEX II)

The national access point for road traffic information: events, traffic rules, management actions, conditions, message signs, parking and alternative fuels, for navigation and media providers.

| Item | Finding |
|---|---|
| Institution | General Directorate for National Roads and Motorways (GDDKiA) |
| Area | Transport, post and cities |
| Protocol | SOAP (DATEX II pull and push), DATEX II XML 3.4 to 3.7; DATEX II Light JSON for situations. |
| Authentication | Registration of the entity and its users, then client certificates issued by the access point. |
| Quotas | Not published. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | Yes: a test platform with a test certificate after registration. |
| Terms and legal basis | Data re-use conditions on the portal; legal basis under the EU ITS rules (unverified). |
| Outputs | Informational traffic data. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. |
| Official .NET library | None as a package; an official C# sample client doesn't count as a library. |
| Proposed package | `OpenUrzednik.Gddkia.TrafficData` |
| Tier | [Tier 8: restricted APIs](../../ROADMAP.md#tier-8-restricted-apis) |
| Sources | Checked 2026-12-17: <https://kpd.gddkia.gov.pl/index.php/pl/specyfikacja-techniczna> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
