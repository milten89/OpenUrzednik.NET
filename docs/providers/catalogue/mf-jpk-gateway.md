# MF JPK gateway (e-dokumenty.mf.gov.pl)

Accepts the standard audit files (JPK_V7, JPK_KR, JPK_FA and others) and other KAS documents such as DPI and CESOP: the client zips, splits, encrypts and uploads the file to Azure Blob Storage, then the gateway checks it and issues a UPO.

| Item | Finding |
|---|---|
| Institution | Ministry of Finance (MF), its IT centre (CIRF) |
| Area | Finance, tax and customs |
| Protocol | REST (XML and JSON) plus a blob upload to a one-time SAS URL; spec version 5.8.0. One ZIP per document, split into 60 MB parts, encrypted with AES-256-CBC under a client key that RSA 2048 wraps for the MF certificate. |
| Authentication | No login: the upload metadata is signed with a qualified signature or a trusted profile signature (XAdES-BES), or carries encrypted authorisation data for some schemas. |
| Quotas | None documented. |
| Personal data | Yes: accounting and tax data, often of persons. |
| Test environment | Yes: a test gateway. |
| Terms and legal basis | Free. |
| Outputs | A UPO confirms filing and has legal effect. |
| Dependencies | Set by the XAdES signing ADR (XML signatures, and AES/RSA encryption from the BCL). The blob upload is a plain HTTP PUT (no Azure SDK expected; unverified). |
| Official .NET library | None. The spec has a short C# snippet for the upload, which doesn't count as a library. |
| Proposed package | `OpenUrzednik.MF.Jpk` |
| Tier | [Tier 5: signed submissions](../../ROADMAP.md#tier-5-signed-submissions) |
| Sources | Checked 2026-12-17: <https://www.gov.pl/web/kas/struktury-jpk>, <https://www.podatki.gov.pl/podatki-firmowe/jednolity-plik-kontrolny/jpk_vat/pliki-do-pobrania-jpk-vat> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
