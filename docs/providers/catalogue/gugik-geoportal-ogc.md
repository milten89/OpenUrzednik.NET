# GUGiK Geoportal OGC services

Map images and vector features from the national geodetic and cartographic resource: administrative boundaries, addresses and streets, geographical names, orthophotos, terrain model, topographic data and national integrations of county and gmina services.

| Item | Finding |
|---|---|
| Institution | Head Office of Geodesy and Cartography (GUGiK) |
| Area | Geodesy, environment and weather |
| Protocol | OGC WMS, WMTS and WFS, including INSPIRE view and download services; production only. |
| Authentication | None. |
| Quotas | No limits published on the service lists. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | Geoportal rules from 2024-07-08: republishing allowed with attribution; data outside the national resource are illustrative. Fees per service in each `GetCapabilities` (unverified per service). |
| Outputs | Spatial data; legal meaning per dataset. |
| Dependencies | Set by the generic-standards ADR (XML and GML readers from the BCL; a geometry library would need an ADR). |
| Official .NET library | None; standard OGC services. |
| Proposed package | The OGC package of the generic-standards ADR, with a `Gugik` preset |
| Tier | [Tier 6: generic standards](../../ROADMAP.md#tier-6-generic-standards) |
| Sources | Checked 2026-12-17: <https://www.geoportal.gov.pl/pl/usluga/uslugi-przegladania-wms-i-wmts/>, <https://www.geoportal.gov.pl/pl/o-geoportalu/regulamin/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
