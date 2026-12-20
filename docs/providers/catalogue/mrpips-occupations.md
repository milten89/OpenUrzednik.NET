# Classification of occupations and specialities (KZiS) feed

The current classification of occupations used on the Polish labour market, as a flat or a hierarchical file.

| Item | Finding |
|---|---|
| Institution | Ministry of Family, Labour and Social Policy (MRPiPS) |
| Area | Social insurance and labour |
| Protocol | Static HTTP GET download, JSON or XML (the flat JSON is about 390 KB). |
| Authentication | None. |
| Quotas | No limits documented. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | No terms published; the portal footer offers its content under CC BY 3.0 PL. |
| Outputs | The official classification. |
| Dependencies | Set by the file-export ADR; ZIP and XML readers are in the BCL. |
| Official .NET library | None. |
| Proposed package | `OpenUrzednik.Mrpips.Occupations` |
| Tier | [Tier 4: file exports](../../ROADMAP.md#tier-4-file-exports) |
| Sources | Checked 2026-12-17: <https://psz.praca.gov.pl/dla-integratorow-kzis> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
