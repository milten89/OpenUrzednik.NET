# GDOŚ nature protection areas (OGC)

Boundaries of nature protection forms: Natura 2000 sites, national and landscape parks, reserves, protected landscape areas, natural monuments, ecological sites and corridors.

| Item | Finding |
|---|---|
| Institution | General Directorate for Environmental Protection (GDOŚ) |
| Area | Geodesy, environment and weather |
| Protocol | OGC WMS and WFS 1.0 and 2.0.0. |
| Authentication | None. |
| Quotas | No limits published. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | No fees or access constraints declared; data licence not stated (unverified). |
| Outputs | Spatial data; legal meaning per dataset. |
| Dependencies | Set by the generic-standards ADR (XML and GML readers from the BCL; a geometry library would need an ADR). |
| Official .NET library | None; standard OGC services. |
| Proposed package | The OGC package of the generic-standards ADR, with a `Gdos` preset |
| Tier | [Tier 6: generic standards](../../ROADMAP.md#tier-6-generic-standards) |
| Sources | Checked 2026-12-17: <https://sdi.gdos.gov.pl/wfs?SERVICE=WFS&REQUEST=GetCapabilities> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
