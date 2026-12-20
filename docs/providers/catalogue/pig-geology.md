# PIG-PIB geological services (OGC)

Geological, hydrogeological, geophysical, mineral-resource and landslide data: boreholes, deposits, geological maps and groundwater monitoring.

| Item | Finding |
|---|---|
| Institution | Polish Geological Institute (PIG-PIB) |
| Area | Geodesy, environment and weather |
| Protocol | OGC WMS 1.3.0, WFS 2.0.0, OGC API Features, INSPIRE ATOM and CSW; an ArcGIS REST directory. |
| Authentication | None. |
| Quotas | No limits published. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | Access to geological information follows PIG-PIB director's orders 2 and 3 of 2026; free or paid use and the licence are unverified. Read the orders before commercial use. |
| Outputs | Spatial data; legal meaning per dataset. |
| Dependencies | Set by the generic-standards ADR (XML and GML readers from the BCL; a geometry library would need an ADR). |
| Official .NET library | None; standard OGC services. |
| Proposed package | The OGC package of the generic-standards ADR, with a `Pig` preset |
| Tier | [Tier 6: generic standards](../../ROADMAP.md#tier-6-generic-standards) |
| Sources | Checked 2026-12-17: <https://www.pgi.gov.pl/images/pliki/lista_zbiorow_i_uslug_pig-pib_inspire.pdf> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
