# GUGiK Real Estate Price Register (RCN)

Real-estate transactions with prices and basic parameters of sold parcels, buildings and premises; free since a 2025 amendment of the Geodetic and Cartographic Law. GUGiK calls the national service temporary.

| Item | Finding |
|---|---|
| Institution | Head Office of Geodesy and Cartography (GUGiK); data from county registers |
| Area | Geodesy, environment and weather |
| Protocol | OGC WMS and WFS; bulk GeoParquet and GeoPackage downloads on the geoportal. |
| Authentication | None. |
| Quotas | No limits published. |
| Personal data | Transactions without party names (not assessed). |
| Test environment | None documented. |
| Terms and legal basis | Free by law (Dz.U. 2025 poz. 1542); no licence stated on the RCN page. |
| Outputs | Spatial data; legal meaning per dataset. |
| Dependencies | Set by the generic-standards ADR (XML and GML readers from the BCL; a geometry library would need an ADR). |
| Official .NET library | None; standard OGC services. |
| Proposed package | The OGC package of the generic-standards ADR, with a `GugikRcn` preset |
| Tier | [Tier 6: generic standards](../../ROADMAP.md#tier-6-generic-standards) |
| Sources | Checked 2026-12-17: <https://www.geoportal.gov.pl/pl/dane/rejestr-cen-nieruchomosci-rcn/> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
