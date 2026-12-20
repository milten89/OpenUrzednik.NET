# GUS TERYT web service (territorial division register)

The official catalogues of territorial units (TERC), localities (SIMC) and streets (ULIC), statistical units, change files, address checks and search; gminas also send street and address updates through it.

| Item | Finding |
|---|---|
| Institution | Statistics Poland (GUS) |
| Area | Statistics and open data |
| Protocol | SOAP 1.1 (WCF) with WS-Addressing 1.0. |
| Authentication | Username and password (WS-Security `UserNameOverTransport`); accounts by e-mail application to GUS. |
| Quotas | No numeric limits; the rules forbid very many requests in a short time. |
| Personal data | Addresses and street names; no personal data. |
| Test environment | Yes: a test service with a public test account from the official manual; its data can differ from production. |
| Terms and legal basis | Free. Legal basis: articles 47 to 49 of the Public Statistics Act. Availability target 99%. |
| Outputs | The official register. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. |
| Official .NET library | None as a package; the manual contains a C# WCF sample, which doesn't count as a library. |
| Proposed package | `OpenUrzednik.Gus.Teryt` |
| Tier | [Tier 3: SOAP and credentials](../../ROADMAP.md#tier-3-soap-and-credentials) |
| Sources | Checked 2026-12-17: <https://api.stat.gov.pl/Home/TerytApi> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
