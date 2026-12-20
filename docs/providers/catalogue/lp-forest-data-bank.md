# State Forests Forest Data Bank (OGC)

The administrative division of State Forests down to forest subcompartments, with stand descriptions, ownership, habitats, protection, fire hazard, entry bans and hunting districts.

| Item | Finding |
|---|---|
| Institution | State Forests (PGL LP) |
| Area | Geodesy, environment and weather |
| Protocol | OGC WMS, WMTS, WFS 2.0 and OGC API Features (OpenAPI 3.0). |
| Authentication | None. |
| Quotas | No limits published. |
| Personal data | None expected: aggregated or non-personal data. |
| Test environment | None documented. |
| Terms and legal basis | Re-users must state the source and time and report processed use by e-mail; the open data act applies. |
| Outputs | Spatial data; legal meaning per dataset. |
| Dependencies | Set by the generic-standards ADR (XML and GML readers from the BCL; a geometry library would need an ADR). |
| Official .NET library | None; standard OGC services. |
| Proposed package | The OGC package of the generic-standards ADR, with a `Lp` preset |
| Tier | [Tier 6: generic standards](../../ROADMAP.md#tier-6-generic-standards) |
| Sources | Checked 2026-12-17: <https://www.bdl.lasy.gov.pl/portal/uslugi-ogc>, <https://www.bdl.lasy.gov.pl/portal/regulamin> |

Facts as checked on 2026-12-17. Check them again with `/verify-api` before a provider ADR relies on them.
