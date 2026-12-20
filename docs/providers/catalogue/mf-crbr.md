# CRBR browse API (Central Register of Beneficial Owners)

Searches the register of beneficial owners by company or person criteria and returns company data, beneficial owners and the people who filed the entries.

| Item | Finding |
|---|---|
| Institution | Ministry of Finance (MF) |
| Area | Business registers, law and justice |
| Protocol | SOAP 1.2, XML, UTF-8 (WSDL); one operation. |
| Authentication | None: the specification calls the service public. |
| Quotas | No limits documented (unverified). |
| Personal data | Yes: beneficial owners are natural persons; GDPR and the AML act apply to re-use (unverified). |
| Test environment | None documented. |
| Terms and legal basis | Register set up by the 2018 AML act. No fee mentioned (unverified). |
| Outputs | Register data as filed; legal meaning of an answer not stated. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. |
| Official .NET library | None. A WSDL is published. |
| Proposed package | `OpenUrzednik.MF.BeneficialOwners` |
| Tier | [Tier 3: SOAP and credentials](../../ROADMAP.md#tier-3-soap-and-credentials) |
| Sources | Checked 2026-12-17: <https://www.gov.pl/web/finanse/do-pobrania>, <https://www.gov.pl/web/finanse/centralny-rejestr-beneficjentow-rzeczywistych> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
