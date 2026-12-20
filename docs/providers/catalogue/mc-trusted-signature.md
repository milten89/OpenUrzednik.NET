# Trusted profile signing service (TpSigning5)

An external system uploads an XML document, sends the user to sign it with a trusted signature or a qualified certificate, then downloads the signed document; it can also verify signed documents.

| Item | Finding |
|---|---|
| Institution | Ministry of Digital Affairs (MC), run by COI |
| Area | E-government and identity |
| Protocol | SOAP (WSDL) plus a browser redirect. |
| Authentication | WS-Security signatures with the system's client certificate; the system must be registered and granted rights. |
| Quotas | XML documents up to 5 MB. |
| Personal data | Yes: signers' identity. |
| Test environment | Yes: an integration environment. |
| Terms and legal basis | Connection conditions for service providers apply. |
| Outputs | Signed documents with legal effect. |
| Dependencies | Set by the SOAP ADR; no WCF package is intended. |
| Official .NET library | None. Unofficial: `OldMusicBox.ePUAP.Client` (not checked). |
| Proposed package | `OpenUrzednik.MC.TrustedSignature` |
| Tier | [Tier 8: restricted APIs](../../ROADMAP.md#tier-8-restricted-apis) |
| Sources | Checked 2026-12-17: <https://archiwum_mc.bip.gov.pl/interoperacyjnosc-mc/wezel-krajowy-dokumentacja-dotyczaca-integracji-z-wezlem-krajowym.html> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
