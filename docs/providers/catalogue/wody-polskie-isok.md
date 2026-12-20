# Wody Polskie ISOK Hydroportal (OGC)

Flood hazard and flood risk maps, flood risk assessments and plans, water management plans, drought plans and hydrographic division.

| Item | Finding |
|---|---|
| Institution | State Water Holding Polish Waters (Wody Polskie) |
| Area | Geodesy, environment and weather |
| Protocol | OGC WMS 1.3.0, WFS 2.0.0 (INSPIRE), ATOM, CSW; ArcGIS WMS. |
| Authentication | None. |
| Quotas | No limits published. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | Free for commercial and non-commercial use with the source and time stated; the Hydroportal rules call the data illustrative, not an official document. |
| Outputs | Illustrative only, not an official document. |
| Dependencies | Set by the generic-standards ADR (XML and GML readers from the BCL; a geometry library would need an ADR). |
| Official .NET library | None; standard OGC services. |
| Proposed package | The OGC package of the generic-standards ADR, with a `WodyPolskie` preset |
| Tier | [Tier 6: generic standards](../../ROADMAP.md#tier-6-generic-standards) |
| Sources | Checked 2026-12-17: <https://isok.gov.pl/inspire.html>, <https://www.isok.gov.pl/regulamin.html> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
