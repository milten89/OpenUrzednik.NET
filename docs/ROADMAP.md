# Provider roadmap

This roadmap sets the order in which OpenUrzednik.NET adds providers for Polish public APIs, and the architecture decisions each step needs first. It has no dates: each release's milestone decides what ships. The [public API catalogue](providers/catalogue/README.md) has one file per candidate API with the facts behind its tier.

## How to use it

- The tiers run in order. The maintainer creates an epic when a tier starts; until then the plan lives here, not in issues.
- Each provider still gets its own provider ADR that answers the readiness checklist of [ADR-0016](adr/0016-next-providers-and-package-naming.md). Check the catalogue facts again with `/verify-api` before the ADR relies on them.
- Accept a cross-cutting ADR before the first provider that needs it.
- Inside a tier the order of the list is a suggestion. Tier 8 has no order.
- [Probably not implementing](#probably-not-implementing) holds APIs we don't plan now; they have catalogue files, but no tier.
- The order weighs value to users, effort, and the prerequisites already in place. A REST/JSON API without authentication fits the shared HTTP layer that NBP and the White List use ([ADR-0019](adr/0019-shared-http-layer-tested-through-test-host.md)), so it needs no new decision.
- To change the order or move an API, open a PR that edits this file and the API's catalogue file. Propose a new API with the provider proposal issue form; it gets a catalogue file when someone checks it.

## Scope rules

The maintainer set these on 2026-12-20:

- **Out of scope:** an API that already has an official .NET library. Today that is KSeF (`ksef-client-csharp`). Official C# samples or guides don't count as a library, so GUS TERYT, GDDKiA KPD, Poczta Polska e-Nadawca and CeZ ZSMOPL stay in scope.
- **Restricted APIs** (P1 health services, ZUS OK-WUD, e-TOLL, CRK, NFZ operator services, and anything else that needs certificates of registered entities, authorised institutions, contracted operators or device certificates) form the last tier, with no order inside it. One starts only when someone with access asks for it and can provide a test environment.
- **Generic standards** (GTFS and GTFS-RT transit feeds, CKAN portals, OGC map services) get one package per standard, with presets per city or institution. This needs a new ADR that supersedes ADR-0016 and restates its whole decision, allowing one package per standard next to one package per API (a released ADR is never amended, [ADR-0022](adr/0022-record-architecture-decisions-frozen-at-release.md)).
- **No dates:** the roadmap gives an order and prerequisites only.

## Cross-cutting ADRs

None of these exists yet. Write each one before the first tier that needs it, with `/adr`. Authentication gets one ADR per mechanism; the first of them also sets what they all share: how a client takes credentials (options and DI), how they stay out of logs and telemetry ([ADR-0025](adr/0025-telemetry-abstractions-with-metrics.md)), and the error a rejected credential returns.

| ADR | First needed by | What it decides |
|---|---|---|
| SOAP without WCF | Tier 1 (GUS BIR); then tiers 3, 5 and 8 | How a provider builds and reads SOAP 1.1 and 1.2 messages without the WCF client packages, which are NuGet dependencies on .NET ([ADR-0024](adr/0024-dependency-policy-with-a-7z-reader.md)): WS-Addressing, MTOM (GUS BIR, CBOP), WS-Security UsernameToken (TERYT, and PUESC with its own password digest), how SOAP faults map to the error model ([ADR-0031](adr/0031-result-pattern-and-error-details-without-the-obsolete-http-members.md)), possibly a SOAP transport package next to `OpenUrzednik.Transport.Http`, and trimming and Native AOT ([ADR-0014](adr/0014-trimming-and-native-aot.md)). |
| Authentication: sessions | Tier 1 (GUS BIR); then tiers 3 and 8 | Logging in, session lifetime and logging in again (GUS BIR: 60 minutes, bound to one IP address), sessions exchanged for a JWT (BDO), and login with a second factor (NFZ operator services). |
| Authentication: API keys | Tier 3; then tier 7 (tier 2's optional GUS keys can wait for it) | Static keys and passwords sent with each request: key headers and query parameters (GUS, KRAZ, RIS, Warsaw) and HTTP Basic (RSPO, Poczta Polska e-Nadawca, ZUS e-ZLA reports). |
| Authentication: OAuth2 | Tier 3 (PEF; CEIDG's tokens, once it is known how CEIDG issues them); then tier 8 | Client credentials, caching and refreshing tokens, and JWT client assertions (`private_key_jwt` on P1). |
| Authentication: mTLS | Tier 8 | Client certificates through the `HttpClient` handler and the DI packages (P1, CRK, e-TOLL, GDDKiA KPD, ZSMOPL). |
| Generalized file-export providers | Tier 4 | How the White List flat-file pipeline ([ADR-0027](adr/0027-white-list-flat-file-storage-and-lookup.md): download, cache, refresh) extends to APIs that publish only full files: base package or variant package (ADR-0016), streaming parsers for large XML and CSV files, cookies and redirects, refresh schedules, and how a file's date travels with its data. Write it after the flat-file epic [#385](https://github.com/milten89/OpenUrzednik.NET/issues/385) ships. |
| XAdES signing | Tier 5; also several tier 8 APIs | XAdES-BES signatures and the AES and RSA encryption that the JPK gateway and e-Sprawozdania require; whether the library signs with a certificate the caller supplies or only accepts signed documents; external signers (qualified signature cards, the trusted profile); and the `System.Security.Cryptography.Xml` dependency, which is a separate package on .NET (unverified). |
| Generic standard packages (supersedes ADR-0016) | Tier 6 | A new record that supersedes ADR-0016 and restates its whole decision, adding one package per standard (GTFS, GTFS-RT, CKAN, OGC) with presets per city or institution: package and preset names, telemetry names per preset, Protocol Buffers decoding for GTFS-RT (a dependency or our own decoder), and which OGC services to cover (WFS and OGC API Features return data; WMS and WMTS return images). |

## Tier 0: shipped and in progress

| Provider | Package | State |
|---|---|---|
| NBP exchange rates and gold prices | [`OpenUrzednik.Nbp`](../src/OpenUrzednik.Nbp/README.md) | Released in 1.0; the reference provider (ADR-0016) |
| MF VAT White List | [`OpenUrzednik.MF.WhiteList`](../src/OpenUrzednik.MF.WhiteList/README.md) | Released in 1.1 ([ADR-0032](adr/0032-mf-white-list-provider-with-the-2027-cost-rule.md)) |
| MF VAT White List flat file | [`OpenUrzednik.MF.WhiteList.FlatFile`](../src/OpenUrzednik.MF.WhiteList.FlatFile/README.md), with `.DependencyInjection` and `.Hosting` | Ships in 2.0, previews on nuget.org until then; epic [#385](https://github.com/milten89/OpenUrzednik.NET/issues/385) ([ADR-0027](adr/0027-white-list-flat-file-storage-and-lookup.md)) |

## Tier 1: KRS and GUS BIR

Epic [#440](https://github.com/milten89/OpenUrzednik.NET/issues/440); provider ADR issues [#213](https://github.com/milten89/OpenUrzednik.NET/issues/213) (KRS) and [#214](https://github.com/milten89/OpenUrzednik.NET/issues/214) (GUS BIR).

| API | Institution | Protocol and authentication |
|---|---|---|
| [KRS open API](providers/catalogue/ms-krs.md) | Ministry of Justice (MS), Central KRS Information | REST, none |
| [REGON BIR1](providers/catalogue/gus-regon-bir.md) | Statistics Poland (GUS), run by its IT centre | SOAP, key and session |

**Needs first:** for KRS, a legal check of the 2025 amendment of the KRS Act, which ADR-0016 flags. For GUS BIR, the SOAP ADR and the session ADR.

**Why here:** ADR-0016 chose these two, and their issues are open. Together with the White List they cover the company checks most business apps need. GUS BIR also forces the SOAP and session decisions that tiers 3, 5 and 8 reuse.

## Tier 2: open REST and HTTP APIs

| API | Institution | Protocol and authentication |
|---|---|---|
| [VIES](providers/catalogue/eu-vies.md) | European Commission, DG TAXUD (an EU service, not a Polish one) | REST and SOAP, none |
| [Trezor](providers/catalogue/mf-trezor.md) | Ministry of Finance (MF), State Budget Department | REST, none |
| [Sejm API](providers/catalogue/sejm-api.md) | Chancellery of the Sejm | REST, none (User-Agent) |
| [ELI API](providers/catalogue/sejm-eli.md) | Chancellery of the Sejm | REST, none |
| [SAOS](providers/catalogue/saos.md) | A consortium led by ICM, University of Warsaw (not a public body) | REST, none |
| [e-Zamówienia BZP](providers/catalogue/uzp-bzp.md) | Public Procurement Office (UZP) | REST, none |
| [BDL](providers/catalogue/gus-bdl.md) | Statistics Poland (GUS) | REST, none (optional key) |
| [DBW](providers/catalogue/gus-dbw.md) | Statistics Poland (GUS) | REST, none (optional key) |
| [SDP](providers/catalogue/gus-sdp.md) | Statistics Poland (GUS) | REST, none (optional key) |
| [SMUP](providers/catalogue/gus-smup.md) | Statistics Poland (GUS) | REST, none (optional key) |
| [STRATEG](providers/catalogue/gus-strateg.md) | Statistics Poland (GUS) | REST, none (optional key) |
| [TranStat](providers/catalogue/gus-transtat.md) | Statistics Poland (GUS) | REST, none (optional key) |
| [dane.gov.pl](providers/catalogue/mc-dane-gov-pl.md) | Ministry of Digital Affairs (MC) | REST, none |
| [CEPiK](providers/catalogue/mc-cepik.md) | Ministry of Digital Affairs (MC), Central Register of Vehicles and Drivers | REST, none |
| [NFZ treatment dates](providers/catalogue/nfz-treatment-dates.md) | National Health Fund (NFZ), head office | REST, none |
| [NFZ contracts](providers/catalogue/nfz-contracts.md) | National Health Fund (NFZ), head office | REST, none |
| [NFZ statistics: hospital services](providers/catalogue/nfz-statistics-jgp.md) | National Health Fund (NFZ), head office | REST, none |
| [NFZ statistics: pharmacy reimbursement](providers/catalogue/nfz-statistics-pharmacy.md) | National Health Fund (NFZ), head office | REST, none |
| [NFZ statistics: chemotherapy](providers/catalogue/nfz-statistics-chemotherapy.md) | National Health Fund (NFZ), head office | REST, none |
| [NFZ statistics: drug programmes](providers/catalogue/nfz-statistics-drug-programmes.md) | National Health Fund (NFZ), head office | REST, none |
| [ULDK](providers/catalogue/gugik-uldk.md) | Head Office of Geodesy and Cartography (GUGiK) | HTTP GET, none |
| [UUG](providers/catalogue/gugik-uug.md) | Head Office of Geodesy and Cartography (GUGiK) | HTTP GET, none |
| [NMT heights](providers/catalogue/gugik-nmt.md) | Head Office of Geodesy and Cartography (GUGiK) | HTTP GET, none |
| [GIOŚ air quality](providers/catalogue/gios-air-quality.md) | Chief Inspectorate of Environmental Protection (GIOŚ) | REST, none |
| [IMGW-PIB public data](providers/catalogue/imgw-public-data.md) | Institute of Meteorology and Water Management (IMGW-PIB) | REST, none |
| [URE registers](providers/catalogue/ure-registers.md) | Energy Regulatory Office (URE) | REST, none |
| [RAD-on](providers/catalogue/opi-radon.md) | National Information Processing Institute (OPI PIB) | REST, none |
| [data.bn.org.pl](providers/catalogue/bn-catalogue.md) | National Library of Poland (BN) | REST and OAI-PMH, none |
| [KSID drones](providers/catalogue/ulc-drones.md) | Civil Aviation Authority (ULC); the gateway carries the name of the Polish Air Navigation Services Agency (PAŻP, unverified as operator) | REST, none |

**Needs first:** no new ADR. The GUS APIs work without a key; their optional keys, which raise the limits, can wait for the API-key ADR of tier 3. The four statistics apps of api.nfz.gov.pl go into one package, `OpenUrzednik.Nfz.Statistics` (maintainer's direction, 2026-12-20); its provider ADR records how that fits ADR-0016's one package per API. The Sejm API requires a `User-Agent` that names the app, so its client needs an option for it.

**Why here:** these APIs have the shape of NBP: GET requests that return JSON or text, no credentials, and often an OpenAPI document. They give the most value for the least work. Suggested first picks: ELI and the Sejm API (law), VIES (EU VAT numbers), GUS BDL (local statistics), ULDK and UUG (parcels and addresses), NFZ treatment dates and GIOŚ air quality.

## Tier 3: SOAP and credentials

| API | Institution | Protocol and authentication |
|---|---|---|
| [CRBR browse API](providers/catalogue/mf-crbr.md) | Ministry of Finance (MF) | SOAP, none |
| [NFZ GSL](providers/catalogue/nfz-care-locations.md) | National Health Fund (NFZ) | SOAP, none |
| [TERYT ws1](providers/catalogue/gus-teryt.md) | Statistics Poland (GUS) | SOAP, username |
| [PP tracking](providers/catalogue/pp-tracking.md) | Poczta Polska S.A. | SOAP, public account |
| [PP e-Nadawca](providers/catalogue/pp-e-nadawca.md) | Poczta Polska S.A. | SOAP, Basic |
| [CBOP job offers](providers/catalogue/mrpips-job-offers.md) | Ministry of Family, Labour and Social Policy (MRPiPS) | SOAP, partner id |
| [PUESC SEAP](providers/catalogue/mf-puesc.md) | National Revenue Administration (KAS), Ministry of Finance | SOAP, PUESC account |
| [SENT](providers/catalogue/mf-sent.md) | National Revenue Administration (KAS) | SOAP, PUESC account |
| [ZUS e-ZLA payer reports](providers/catalogue/zus-sick-leave-reports.md) | Social Insurance Institution (ZUS) | SOAP, Basic and service password |
| [CEIDG](providers/catalogue/mrit-ceidg.md) | Ministry of Development and Technology (MRiT) | REST, JWT |
| [RSPO](providers/catalogue/cie-rspo.md) | Education IT Centre (CIE) | REST, Basic |
| [KRAZ](providers/catalogue/mrpips-kraz.md) | Ministry of Family, Labour and Social Policy (MRPiPS) | REST, API key |
| [RIS](providers/catalogue/mrpips-ris.md) | Ministry of Family, Labour and Social Policy (MRPiPS) | REST, API key |
| [BDO](providers/catalogue/mkis-bdo.md) | Ministry of Climate and Environment; run by IOŚ-PIB | REST, client secret and JWT |
| [PEF](providers/catalogue/mrit-pef.md) | Ministry of Development and Technology (MRiT); API run by Broker PEFexpert | REST, OAuth2 |

**Needs first:** the SOAP and session ADRs from tier 1; the API-key ADR and the OAuth2 ADR before the first provider that uses each.

**Why here:** the business registers here (CEIDG, CRBR, TERYT) complete the company and address checks of KRS and REGON, and most of the prerequisites come from tier 1. Suggested order: public SOAP without credentials (CRBR, NFZ GSL), then services with shared or public test accounts (TERYT, Poczta Polska tracking), then the APIs that need your own credentials. Whether SENT gets its own package or becomes document types of the PUESC package is decided in the PUESC provider ADR.

## Tier 4: file exports

| API | Institution | Protocol and authentication |
|---|---|---|
| [RPL](providers/catalogue/cez-medicinal-products.md) | e-Health Centre (CeZ); register kept by the President of URPL | File export, none |
| [RPWDL](providers/catalogue/cez-healthcare-providers.md) | e-Health Centre (CeZ); register kept by voivodes and professional chambers | File export, none |
| [Pharmacies register](providers/catalogue/cez-pharmacies.md) | e-Health Centre (CeZ); register kept by the State Pharmaceutical Inspection | File export, none |
| [Wholesalers register](providers/catalogue/cez-pharmaceutical-wholesalers.md) | e-Health Centre (CeZ); register kept by the Chief Pharmaceutical Inspector | File export, none |
| [RJWPRM](providers/catalogue/cez-rescue-units.md) | e-Health Centre (CeZ) | File export, none |
| [CERT Polska warning list](providers/catalogue/nask-warning-list.md) | NASK PIB, CERT Polska | File export, none |
| [KZiS](providers/catalogue/mrpips-occupations.md) | Ministry of Family, Labour and Social Policy (MRPiPS) | File export, none |
| [Gambling domains register](providers/catalogue/mf-gambling-domains.md) | Ministry of Finance (MF) | File export, none |
| [SDG indicators](providers/catalogue/gus-sdg.md) | Statistics Poland (GUS) | File export, none |

**Needs first:** the file-export ADR, after the flat-file epic ships.

**Why here:** these registers publish only full files, so a client downloads, caches and refreshes them like the White List flat file. Reusing what the flat file teaches costs less than designing this pipeline twice.

## Tier 5: signed submissions

| API | Institution | Protocol and authentication |
|---|---|---|
| [e-Deklaracje](providers/catalogue/mf-e-declarations.md) | Ministry of Finance (MF), National Revenue Administration | SOAP, signature |
| [JPK gateway](providers/catalogue/mf-jpk-gateway.md) | Ministry of Finance (MF), its IT centre (CIRF) | REST and blob upload, signature |
| [DPI (DAC7)](providers/catalogue/mf-dpi-dac7.md) | National Revenue Administration (KAS) | JPK gateway, signature |
| [CESOP](providers/catalogue/mf-cesop.md) | National Revenue Administration (KAS) | JPK gateway, signature |
| [e-Sprawozdania](providers/catalogue/mf-financial-statements.md) | Ministry of Finance (MF), National Revenue Administration | REST, signature |
| [MDR](providers/catalogue/mf-mdr.md) | Ministry of Finance (MF), National Revenue Administration | REST, signature |

**Needs first:** the XAdES signing ADR; the SOAP ADR for e-Deklaracje. DPI and CESOP are document types of `OpenUrzednik.MF.Jpk`, not packages of their own (maintainer's direction, 2026-12-20).

**Why here:** accounting and payroll software gains a lot from these, so the maintainer put them right after the file exports, ahead of the generic standards and city platforms. They take the most work of the open tiers: signatures, encryption, and calls with legal effect (each filing earns an official receipt). All of them have test environments.

## Tier 6: generic standards

| API | Institution | Protocol and authentication |
|---|---|---|
| [Geoportal OGC services](providers/catalogue/gugik-geoportal-ogc.md) | Head Office of Geodesy and Cartography (GUGiK) | OGC, none |
| [RCN](providers/catalogue/gugik-rcn.md) | Head Office of Geodesy and Cartography (GUGiK); data from county registers | OGC, none |
| [GDOŚ nature protection](providers/catalogue/gdos-nature-protection.md) | General Directorate for Environmental Protection (GDOŚ) | OGC, none |
| [PIG-PIB geology](providers/catalogue/pig-geology.md) | Polish Geological Institute (PIG-PIB) | OGC, none |
| [ISOK Hydroportal](providers/catalogue/wody-polskie-isok.md) | State Water Holding Polish Waters (Wody Polskie) | OGC, none |
| [Forest Data Bank](providers/catalogue/lp-forest-data-bank.md) | State Forests (PGL LP) | OGC, none |
| [BKM Białystok](providers/catalogue/bialystok-gtfs.md) | Białystok public transport authority (ZBKM) | GTFS, none |
| [MZK Zielona Góra](providers/catalogue/zielona-gora-gtfs.md) | MZK Zielona Góra Sp. z o.o. | GTFS, none |
| [ZTP Kraków](providers/catalogue/krakow-ztp-gtfs.md) | Kraków Public Transport Authority (ZTP) | GTFS and GTFS-RT, none |
| [ZTM Poznań](providers/catalogue/poznan-ztm-gtfs.md) | Poznań Public Transport Authority (ZTM) | GTFS and GTFS-RT, none |
| [ZDZiT Olsztyn](providers/catalogue/olsztyn-gtfs.md) | Olsztyn Roads, Greenery and Transport Authority (ZDZiT) | GTFS and GTFS-RT, none |
| [Łódź GTFS](providers/catalogue/lodz-gtfs.md) | City of Łódź | GTFS and GTFS-RT, none |
| [GZM open data](providers/catalogue/gzm-open-data.md) | Upper Silesian-Zagłębie Metropolis (GZM); transport by its ZTM | CKAN and GTFS-RT, none |
| [Otwarty Gdańsk](providers/catalogue/gdansk-open-data.md) | City of Gdańsk; ZTM Gdańsk and city units | CKAN and GTFS-RT, none |
| [Gdynia open data](providers/catalogue/gdynia-open-data.md) | City of Gdynia; ZDiZ and ZKM Gdynia | CKAN and GTFS-RT, none |
| [Otwarte Dane Lublin](providers/catalogue/lublin-open-data.md) | City of Lublin | CKAN, none |

**Needs first:** the generic-standards ADR, which supersedes ADR-0016, and its dependency decision for GTFS-RT.

**Why here:** one package per standard serves many cities and institutions, but the preset model needs design work first. The city platforms of tier 7 take their transit data from these presets.

## Tier 7: city open-data platforms

| API | Institution | Protocol and authentication |
|---|---|---|
| [Warsaw API](providers/catalogue/warsaw-open-data.md) | City of Warsaw | REST, API key |
| [dane.kielce.eu](providers/catalogue/kielce-open-data.md) | City of Kielce; ZTM Kielce | REST, none |
| [Kraków open data](providers/catalogue/krakow-open-data.md) | City of Kraków | REST, none |
| [Rzeszów open data](providers/catalogue/rzeszow-open-data.md) | City of Rzeszów; ZTM Rzeszów | REST, none |
| [Wrocław open data](providers/catalogue/wroclaw-open-data.md) | City of Wrocław; run by its IT services centre (CUI) | REST, none |
| [ZDiTM Szczecin](providers/catalogue/szczecin-zditm.md) | Szczecin Roads and Public Transport Authority (ZDiTM) | REST, none |

**Needs first:** tier 6, so the transit feeds come through its presets; for Warsaw, the API-key ADR.

**Why here:** each package serves one city. After tier 6 covers transit, what remains is city-specific data with a smaller audience.

## Tier 8: restricted APIs

| API | Institution | Protocol and authentication |
|---|---|---|
| [P1 e-Recepta](providers/catalogue/cez-e-prescription.md) | e-Health Centre (CeZ), P1 platform | SOAP, P1 certificates |
| [P1 e-Skierowanie](providers/catalogue/cez-e-referral.md) | e-Health Centre (CeZ), P1 platform | SOAP, P1 certificates |
| [P1 EDM and medical events](providers/catalogue/cez-edm.md) | e-Health Centre (CeZ), P1 platform | SOAP and FHIR, P1 certificates |
| [P1 e-Rejestracja](providers/catalogue/cez-e-registration.md) | e-Health Centre (CeZ), P1 platform | SOAP, P1 certificates |
| [P1 e-Konsylium](providers/catalogue/cez-e-consilium.md) | e-Health Centre (CeZ), P1 platform | REST, P1 certificates |
| [P1 occupational medicine](providers/catalogue/cez-occupational-medicine.md) | e-Health Centre (CeZ), P1 platform | SOAP, P1 certificates |
| [P1 Patient Summary](providers/catalogue/cez-patient-summary.md) | e-Health Centre (CeZ), P1 platform | REST, P1 certificates |
| [P1 e-Deklaracja POZ](providers/catalogue/cez-primary-care-declarations.md) | e-Health Centre (CeZ), P1 platform | SOAP, P1 certificates |
| [P1 patient consents](providers/catalogue/cez-patient-consents.md) | e-Health Centre (CeZ), P1 platform | SOAP, P1 certificates |
| [P1 SMS authorisation](providers/catalogue/cez-sms-access.md) | e-Health Centre (CeZ), P1 platform | SOAP, P1 certificates |
| [P1 reports](providers/catalogue/cez-p1-reports.md) | e-Health Centre (CeZ), P1 platform | REST, P1 certificates |
| [ZSMOPL](providers/catalogue/cez-zsmopl.md) | e-Health Centre (CeZ) | SOAP, entity certificate |
| [eWUŚ](providers/catalogue/nfz-ewus.md) | National Health Fund (NFZ) | SOAP, NFZ operator |
| [DiLO](providers/catalogue/nfz-dilo.md) | National Health Fund (NFZ) | SOAP, NFZ operator |
| [AP-KOLCE](providers/catalogue/nfz-waiting-lists.md) | National Health Fund (NFZ) | SOAP, NFZ operator |
| [eZWM](providers/catalogue/nfz-medical-devices.md) | National Health Fund (NFZ) | SOAP, NFZ operator |
| [CBWiD](providers/catalogue/nfz-applications-decisions.md) | National Health Fund (NFZ) | SOAP, NFZ operator |
| [RE register](providers/catalogue/nfz-joint-replacement-register.md) | National Health Fund (NFZ) | SOAP, NFZ operator |
| [Stroke surveys](providers/catalogue/nfz-stroke-surveys.md) | National Health Fund (NFZ) | SOAP, NFZ operator |
| [SIMP](providers/catalogue/nfz-prevention.md) | National Health Fund (NFZ) | SOAP and REST, NFZ account |
| [NFZ branch services](providers/catalogue/nfz-branch-services.md) | National Health Fund (NFZ) | SOAP, NFZ operator |
| [ZUS OK-WUD](providers/catalogue/zus-ok-wud.md) | Social Insurance Institution (ZUS) | SOAP, ZUS certificate |
| [ZUS e-ZLA for doctors](providers/catalogue/zus-sick-leave-certificates.md) | Social Insurance Institution (ZUS) | SOAP, Basic and signed login |
| [e-TOLL](providers/catalogue/mf-e-toll.md) | National Revenue Administration (KAS), e-TOLL system | REST, certificate or VPN |
| [CRK cash registers](providers/catalogue/mf-cash-registers.md) | Ministry of Finance (MF), Central Cash Register Repository | REST, device certificate |
| [GDDKiA KPD](providers/catalogue/gddkia-traffic-data.md) | General Directorate for National Roads and Motorways (GDDKiA) | SOAP, client certificate |
| [TpSigning5](providers/catalogue/mc-trusted-signature.md) | Ministry of Digital Affairs (MC), run by COI | SOAP, client certificate |

**Needs first:** depending on the API, the SOAP ADR, the session, OAuth2 and mTLS ADRs, and the XAdES ADR. There is no order: an API starts only when someone with access asks for it and can provide a test environment.

## Probably not implementing

These APIs aren't a tier: we don't plan to implement them now. The maintainer may reconsider them later, and their catalogue files stay.

| API | Reason |
|---|---|
| [e-Doręczenia UA API](providers/catalogue/mc-e-delivery.md) and [SE API](providers/catalogue/mc-e-delivery-search.md) | Both need your own electronic delivery address and, in production, a paid qualified certificate for a non-public entity. Out of the question for now; maybe in the future. |
| [ZUS EWD](providers/catalogue/zus-ewd.md) | ZUS requires software given to payers to pass its acceptance tests. Out of the question for now; maybe in the future. |
| [National login node (login.gov.pl)](providers/catalogue/mc-national-node.md) | An identity (SAML) integration for web apps, not a data API, and it needs the system registered with the node. |

## Open questions

- SENT: its own package (`OpenUrzednik.MF.Sent`) or document types of `OpenUrzednik.MF.Puesc`? The PUESC provider ADR decides.
