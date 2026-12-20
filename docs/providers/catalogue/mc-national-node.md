# National Electronic Identification Node (login.gov.pl)

Online services redirect users to login.gov.pl, where they pick an identification means (trusted profile, e-ID card, bank and others), and get back an encrypted SAML assertion.

| Item | Finding |
|---|---|
| Institution | Ministry of Digital Affairs (MC), run by COI |
| Area | E-government and identity |
| Protocol | SAML 2.0 (eIDAS profile): HTTP-POST, HTTP-Artifact, SOAP artifact resolve and single logout. |
| Authentication | Signed SAML messages and encrypted assertions with the service provider's keys; the system must be registered. |
| Quotas | Not stated. |
| Personal data | Yes: identity data of users. |
| Test environment | Yes: an integration node. |
| Terms and legal basis | A three-stage connection procedure; public and private entities have separate production nodes. |
| Outputs | Authentication results. |
| Dependencies | SAML and the eIDAS encryption profile need an ADR; most .NET SAML stacks don't support it (unverified). |
| Official .NET library | None. Unofficial: `OldMusicBox.EIH.Client` (not checked). |
| Proposed package | `OpenUrzednik.MC.NationalNode` (if it is ever reconsidered) |
| Tier | [Probably not implementing](../../ROADMAP.md#probably-not-implementing) |
| Sources | Checked 2026-12-17: <https://www.gov.pl/web/login/dla-integratorow> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
