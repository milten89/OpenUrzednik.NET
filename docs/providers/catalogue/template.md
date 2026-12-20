# <API name in English> (<Polish name or acronym, if users know it>)

<One paragraph in our own words: what the API returns or accepts, and for whom.>

| Item | Finding |
|---|---|
| Institution | <Institution in English (acronym)> |
| Area | <An area of the catalogue README's index> |
| Protocol | <REST, SOAP, file export or a standard; HTTP methods; formats; whether OpenAPI, WSDL or XSD is published> |
| Authentication | <None, API key, session, OAuth2, client certificate or signature; how to get credentials> |
| Quotas | <Limits per time and per IP or client; what happens when you exceed them; retry advice> |
| Personal data | <Personal data in requests and answers, and what the provider must mask (first assessment)> |
| Test environment | <A test environment and test credentials, or "None documented."> |
| Terms and legal basis | <Terms of use, licence, attribution; the law behind the API and any limit on automated access> |
| Outputs | <The legal meaning of an answer; batch limits and partial results> |
| Dependencies | <Extra dependencies a provider would need, or the cross-cutting ADR that decides them (first assessment)> |
| Official .NET library | <"None." or the official library, which puts the API out of scope; unofficial packages marked "(not checked)"> |
| Proposed package | <`OpenUrzednik.<Institution>.<Api>` or `OpenUrzednik.<Register>` (ADR-0016)> |
| Tier | <A link to the tier, or to Probably not implementing, in ../../ROADMAP.md> |
| Sources | Checked <yyyy-MM-dd>: <official URLs> |

Facts as checked on <yyyy-MM-dd>. Check them again with `/verify-api` before a provider ADR relies on them.

<!-- Mark a fact you couldn't confirm in an official source with "(unverified)". -->
