# Public API catalogue

One short file per Polish public API that OpenUrzednik.NET could cover. Each file records what we found in the official sources, in a fixed shape that follows the readiness checklist of [ADR-0016](../../adr/0016-next-providers-and-package-naming.md). The [provider roadmap](../../ROADMAP.md) puts the APIs in tiers and lists the decisions each tier needs first.

The facts come from a review of official sources on 2026-12-17. A provider ADR doesn't take them as given: check them again with `/verify-api` first, because APIs, limits and terms change.

## Reading a file

Every file has a one-paragraph summary and the rows of [`template.md`](template.md):

| Row | ADR-0016 checklist item |
|---|---|
| Protocol | Protocol and HTTP methods |
| Authentication | Authentication and sessions |
| Quotas | Quota type and retry advice |
| Personal data | Personal data in requests and responses |
| Test environment | Fixtures, and whether a test environment exists |
| Terms and legal basis | Terms of use and attribution; the legal basis for automated access |
| Outputs | The legal meaning of outputs; partial results of batch calls |
| Dependencies | Extra dependencies |
| Proposed package | The package and namespace name |

The rows Institution, Area, Official .NET library (the scope rule), Tier and Sources complete the file.

- **(unverified)** marks a fact that the review couldn't confirm in an official source.
- **(not checked)** marks an unofficial .NET package that nobody here has tried.
- **(not assessed)** marks a personal-data question left for the provider ADR.
- Personal data, Dependencies, Proposed package and Tier are our first assessment, not facts from the source. The provider ADR settles them; package names follow ADR-0016.
- A Proposed package or Tier marked **maintainer's direction** is a settled preference that the provider ADR records; the other values in those rows are first assessments.

To add an API, copy [`template.md`](template.md), fill in every row and add the API to the index below and to its tier in the roadmap.

## Already covered

| API | Package |
|---|---|
| NBP exchange rates and gold prices | [`OpenUrzednik.Nbp`](../../../src/OpenUrzednik.Nbp/README.md) |
| MF VAT White List | [`OpenUrzednik.MF.WhiteList`](../../../src/OpenUrzednik.MF.WhiteList/README.md) |
| MF VAT White List flat file | [`OpenUrzednik.MF.WhiteList.FlatFile`](../../../src/OpenUrzednik.MF.WhiteList.FlatFile/README.md) (planned for 2.0) |

## Index by area

### Finance, tax and customs

| API | Institution | Protocol and authentication | Tier |
|---|---|---|---|
| [Trezor](mf-trezor.md) | Ministry of Finance (MF), State Budget Department | REST, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [VIES](eu-vies.md) | European Commission, DG TAXUD (an EU service, not a Polish one) | REST and SOAP, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [PEF](mrit-pef.md) | Ministry of Development and Technology (MRiT); API run by Broker PEFexpert | REST, OAuth2 | [3](../../ROADMAP.md#tier-3-soap-and-credentials) |
| [PUESC SEAP](mf-puesc.md) | National Revenue Administration (KAS), Ministry of Finance | SOAP, PUESC account | [3](../../ROADMAP.md#tier-3-soap-and-credentials) |
| [SENT](mf-sent.md) | National Revenue Administration (KAS) | SOAP, PUESC account | [3](../../ROADMAP.md#tier-3-soap-and-credentials) |
| [Gambling domains register](mf-gambling-domains.md) | Ministry of Finance (MF) | File export, none | [4](../../ROADMAP.md#tier-4-file-exports) |
| [CESOP](mf-cesop.md) | National Revenue Administration (KAS) | JPK gateway, signature | [5](../../ROADMAP.md#tier-5-signed-submissions) |
| [DPI (DAC7)](mf-dpi-dac7.md) | National Revenue Administration (KAS) | JPK gateway, signature | [5](../../ROADMAP.md#tier-5-signed-submissions) |
| [e-Deklaracje](mf-e-declarations.md) | Ministry of Finance (MF), National Revenue Administration | SOAP, signature | [5](../../ROADMAP.md#tier-5-signed-submissions) |
| [e-Sprawozdania](mf-financial-statements.md) | Ministry of Finance (MF), National Revenue Administration | REST, signature | [5](../../ROADMAP.md#tier-5-signed-submissions) |
| [JPK gateway](mf-jpk-gateway.md) | Ministry of Finance (MF), its IT centre (CIRF) | REST and blob upload, signature | [5](../../ROADMAP.md#tier-5-signed-submissions) |
| [MDR](mf-mdr.md) | Ministry of Finance (MF), National Revenue Administration | REST, signature | [5](../../ROADMAP.md#tier-5-signed-submissions) |
| [CRK cash registers](mf-cash-registers.md) | Ministry of Finance (MF), Central Cash Register Repository | REST, device certificate | [8](../../ROADMAP.md#tier-8-restricted-apis) |

### Business registers, law and justice

| API | Institution | Protocol and authentication | Tier |
|---|---|---|---|
| [KRS open API](ms-krs.md) | Ministry of Justice (MS), Central KRS Information | REST, none | [1](../../ROADMAP.md#tier-1-krs-and-gus-bir) |
| [REGON BIR1](gus-regon-bir.md) | Statistics Poland (GUS), run by its IT centre | SOAP, key and session | [1](../../ROADMAP.md#tier-1-krs-and-gus-bir) |
| [e-Zamówienia BZP](uzp-bzp.md) | Public Procurement Office (UZP) | REST, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [ELI API](sejm-eli.md) | Chancellery of the Sejm | REST, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [SAOS](saos.md) | A consortium led by ICM, University of Warsaw (not a public body) | REST, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [Sejm API](sejm-api.md) | Chancellery of the Sejm | REST, none (User-Agent) | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [CEIDG](mrit-ceidg.md) | Ministry of Development and Technology (MRiT) | REST, JWT | [3](../../ROADMAP.md#tier-3-soap-and-credentials) |
| [CRBR browse API](mf-crbr.md) | Ministry of Finance (MF) | SOAP, none | [3](../../ROADMAP.md#tier-3-soap-and-credentials) |

### Social insurance and labour

| API | Institution | Protocol and authentication | Tier |
|---|---|---|---|
| [CBOP job offers](mrpips-job-offers.md) | Ministry of Family, Labour and Social Policy (MRPiPS) | SOAP, partner id | [3](../../ROADMAP.md#tier-3-soap-and-credentials) |
| [KRAZ](mrpips-kraz.md) | Ministry of Family, Labour and Social Policy (MRPiPS) | REST, API key | [3](../../ROADMAP.md#tier-3-soap-and-credentials) |
| [RIS](mrpips-ris.md) | Ministry of Family, Labour and Social Policy (MRPiPS) | REST, API key | [3](../../ROADMAP.md#tier-3-soap-and-credentials) |
| [ZUS e-ZLA payer reports](zus-sick-leave-reports.md) | Social Insurance Institution (ZUS) | SOAP, Basic and service password | [3](../../ROADMAP.md#tier-3-soap-and-credentials) |
| [KZiS](mrpips-occupations.md) | Ministry of Family, Labour and Social Policy (MRPiPS) | File export, none | [4](../../ROADMAP.md#tier-4-file-exports) |
| [ZUS e-ZLA for doctors](zus-sick-leave-certificates.md) | Social Insurance Institution (ZUS) | SOAP, Basic and signed login | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [ZUS OK-WUD](zus-ok-wud.md) | Social Insurance Institution (ZUS) | SOAP, ZUS certificate | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [ZUS EWD](zus-ewd.md) | Social Insurance Institution (ZUS) | SOAP, signature | [Not planned](../../ROADMAP.md#probably-not-implementing) |

### Health

| API | Institution | Protocol and authentication | Tier |
|---|---|---|---|
| [NFZ contracts](nfz-contracts.md) | National Health Fund (NFZ), head office | REST, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [NFZ statistics: chemotherapy](nfz-statistics-chemotherapy.md) | National Health Fund (NFZ), head office | REST, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [NFZ statistics: drug programmes](nfz-statistics-drug-programmes.md) | National Health Fund (NFZ), head office | REST, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [NFZ statistics: hospital services](nfz-statistics-jgp.md) | National Health Fund (NFZ), head office | REST, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [NFZ statistics: pharmacy reimbursement](nfz-statistics-pharmacy.md) | National Health Fund (NFZ), head office | REST, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [NFZ treatment dates](nfz-treatment-dates.md) | National Health Fund (NFZ), head office | REST, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [NFZ GSL](nfz-care-locations.md) | National Health Fund (NFZ) | SOAP, none | [3](../../ROADMAP.md#tier-3-soap-and-credentials) |
| [Pharmacies register](cez-pharmacies.md) | e-Health Centre (CeZ); register kept by the State Pharmaceutical Inspection | File export, none | [4](../../ROADMAP.md#tier-4-file-exports) |
| [RJWPRM](cez-rescue-units.md) | e-Health Centre (CeZ) | File export, none | [4](../../ROADMAP.md#tier-4-file-exports) |
| [RPL](cez-medicinal-products.md) | e-Health Centre (CeZ); register kept by the President of URPL | File export, none | [4](../../ROADMAP.md#tier-4-file-exports) |
| [RPWDL](cez-healthcare-providers.md) | e-Health Centre (CeZ); register kept by voivodes and professional chambers | File export, none | [4](../../ROADMAP.md#tier-4-file-exports) |
| [Wholesalers register](cez-pharmaceutical-wholesalers.md) | e-Health Centre (CeZ); register kept by the Chief Pharmaceutical Inspector | File export, none | [4](../../ROADMAP.md#tier-4-file-exports) |
| [AP-KOLCE](nfz-waiting-lists.md) | National Health Fund (NFZ) | SOAP, NFZ operator | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [CBWiD](nfz-applications-decisions.md) | National Health Fund (NFZ) | SOAP, NFZ operator | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [DiLO](nfz-dilo.md) | National Health Fund (NFZ) | SOAP, NFZ operator | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [eWUŚ](nfz-ewus.md) | National Health Fund (NFZ) | SOAP, NFZ operator | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [eZWM](nfz-medical-devices.md) | National Health Fund (NFZ) | SOAP, NFZ operator | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [NFZ branch services](nfz-branch-services.md) | National Health Fund (NFZ) | SOAP, NFZ operator | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [P1 e-Deklaracja POZ](cez-primary-care-declarations.md) | e-Health Centre (CeZ), P1 platform | SOAP, P1 certificates | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [P1 e-Konsylium](cez-e-consilium.md) | e-Health Centre (CeZ), P1 platform | REST, P1 certificates | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [P1 e-Recepta](cez-e-prescription.md) | e-Health Centre (CeZ), P1 platform | SOAP, P1 certificates | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [P1 e-Rejestracja](cez-e-registration.md) | e-Health Centre (CeZ), P1 platform | SOAP, P1 certificates | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [P1 e-Skierowanie](cez-e-referral.md) | e-Health Centre (CeZ), P1 platform | SOAP, P1 certificates | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [P1 EDM and medical events](cez-edm.md) | e-Health Centre (CeZ), P1 platform | SOAP and FHIR, P1 certificates | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [P1 occupational medicine](cez-occupational-medicine.md) | e-Health Centre (CeZ), P1 platform | SOAP, P1 certificates | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [P1 patient consents](cez-patient-consents.md) | e-Health Centre (CeZ), P1 platform | SOAP, P1 certificates | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [P1 Patient Summary](cez-patient-summary.md) | e-Health Centre (CeZ), P1 platform | REST, P1 certificates | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [P1 reports](cez-p1-reports.md) | e-Health Centre (CeZ), P1 platform | REST, P1 certificates | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [P1 SMS authorisation](cez-sms-access.md) | e-Health Centre (CeZ), P1 platform | SOAP, P1 certificates | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [RE register](nfz-joint-replacement-register.md) | National Health Fund (NFZ) | SOAP, NFZ operator | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [SIMP](nfz-prevention.md) | National Health Fund (NFZ) | SOAP and REST, NFZ account | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [Stroke surveys](nfz-stroke-surveys.md) | National Health Fund (NFZ) | SOAP, NFZ operator | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [ZSMOPL](cez-zsmopl.md) | e-Health Centre (CeZ) | SOAP, entity certificate | [8](../../ROADMAP.md#tier-8-restricted-apis) |

### Statistics and open data

| API | Institution | Protocol and authentication | Tier |
|---|---|---|---|
| [BDL](gus-bdl.md) | Statistics Poland (GUS) | REST, none (optional key) | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [dane.gov.pl](mc-dane-gov-pl.md) | Ministry of Digital Affairs (MC) | REST, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [DBW](gus-dbw.md) | Statistics Poland (GUS) | REST, none (optional key) | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [SDP](gus-sdp.md) | Statistics Poland (GUS) | REST, none (optional key) | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [SMUP](gus-smup.md) | Statistics Poland (GUS) | REST, none (optional key) | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [STRATEG](gus-strateg.md) | Statistics Poland (GUS) | REST, none (optional key) | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [TranStat](gus-transtat.md) | Statistics Poland (GUS) | REST, none (optional key) | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [TERYT ws1](gus-teryt.md) | Statistics Poland (GUS) | SOAP, username | [3](../../ROADMAP.md#tier-3-soap-and-credentials) |
| [SDG indicators](gus-sdg.md) | Statistics Poland (GUS) | File export, none | [4](../../ROADMAP.md#tier-4-file-exports) |

### Geodesy, environment and weather

| API | Institution | Protocol and authentication | Tier |
|---|---|---|---|
| [GIOŚ air quality](gios-air-quality.md) | Chief Inspectorate of Environmental Protection (GIOŚ) | REST, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [IMGW-PIB public data](imgw-public-data.md) | Institute of Meteorology and Water Management (IMGW-PIB) | REST, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [NMT heights](gugik-nmt.md) | Head Office of Geodesy and Cartography (GUGiK) | HTTP GET, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [ULDK](gugik-uldk.md) | Head Office of Geodesy and Cartography (GUGiK) | HTTP GET, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [URE registers](ure-registers.md) | Energy Regulatory Office (URE) | REST, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [UUG](gugik-uug.md) | Head Office of Geodesy and Cartography (GUGiK) | HTTP GET, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [BDO](mkis-bdo.md) | Ministry of Climate and Environment; run by IOŚ-PIB | REST, client secret and JWT | [3](../../ROADMAP.md#tier-3-soap-and-credentials) |
| [Forest Data Bank](lp-forest-data-bank.md) | State Forests (PGL LP) | OGC, none | [6](../../ROADMAP.md#tier-6-generic-standards) |
| [GDOŚ nature protection](gdos-nature-protection.md) | General Directorate for Environmental Protection (GDOŚ) | OGC, none | [6](../../ROADMAP.md#tier-6-generic-standards) |
| [Geoportal OGC services](gugik-geoportal-ogc.md) | Head Office of Geodesy and Cartography (GUGiK) | OGC, none | [6](../../ROADMAP.md#tier-6-generic-standards) |
| [ISOK Hydroportal](wody-polskie-isok.md) | State Water Holding Polish Waters (Wody Polskie) | OGC, none | [6](../../ROADMAP.md#tier-6-generic-standards) |
| [PIG-PIB geology](pig-geology.md) | Polish Geological Institute (PIG-PIB) | OGC, none | [6](../../ROADMAP.md#tier-6-generic-standards) |
| [RCN](gugik-rcn.md) | Head Office of Geodesy and Cartography (GUGiK); data from county registers | OGC, none | [6](../../ROADMAP.md#tier-6-generic-standards) |

### Education, science and culture

| API | Institution | Protocol and authentication | Tier |
|---|---|---|---|
| [data.bn.org.pl](bn-catalogue.md) | National Library of Poland (BN) | REST and OAI-PMH, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [RAD-on](opi-radon.md) | National Information Processing Institute (OPI PIB) | REST, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [RSPO](cie-rspo.md) | Education IT Centre (CIE) | REST, Basic | [3](../../ROADMAP.md#tier-3-soap-and-credentials) |

### E-government and identity

| API | Institution | Protocol and authentication | Tier |
|---|---|---|---|
| [CERT Polska warning list](nask-warning-list.md) | NASK PIB, CERT Polska | File export, none | [4](../../ROADMAP.md#tier-4-file-exports) |
| [TpSigning5](mc-trusted-signature.md) | Ministry of Digital Affairs (MC), run by COI | SOAP, client certificate | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [e-Doręczenia SE API](mc-e-delivery-search.md) | Ministry of Digital Affairs (MC); proxy run by Poczta Polska | REST, OAuth2 with certificate | [Not planned](../../ROADMAP.md#probably-not-implementing) |
| [e-Doręczenia UA API](mc-e-delivery.md) | Ministry of Digital Affairs (MC); public provider Poczta Polska; docs by COI | REST, OAuth2 with certificate | [Not planned](../../ROADMAP.md#probably-not-implementing) |
| [Węzeł Krajowy](mc-national-node.md) | Ministry of Digital Affairs (MC), run by COI | SAML, certificates | [Not planned](../../ROADMAP.md#probably-not-implementing) |

### Transport, post and cities

| API | Institution | Protocol and authentication | Tier |
|---|---|---|---|
| [CEPiK](mc-cepik.md) | Ministry of Digital Affairs (MC), Central Register of Vehicles and Drivers | REST, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [KSID drones](ulc-drones.md) | Civil Aviation Authority (ULC); the gateway carries the name of the Polish Air Navigation Services Agency (PAŻP, unverified as operator) | REST, none | [2](../../ROADMAP.md#tier-2-open-rest-and-http-apis) |
| [PP e-Nadawca](pp-e-nadawca.md) | Poczta Polska S.A. | SOAP, Basic | [3](../../ROADMAP.md#tier-3-soap-and-credentials) |
| [PP tracking](pp-tracking.md) | Poczta Polska S.A. | SOAP, public account | [3](../../ROADMAP.md#tier-3-soap-and-credentials) |
| [BKM Białystok](bialystok-gtfs.md) | Białystok public transport authority (ZBKM) | GTFS, none | [6](../../ROADMAP.md#tier-6-generic-standards) |
| [Gdynia open data](gdynia-open-data.md) | City of Gdynia; ZDiZ and ZKM Gdynia | CKAN and GTFS-RT, none | [6](../../ROADMAP.md#tier-6-generic-standards) |
| [GZM open data](gzm-open-data.md) | Upper Silesian-Zagłębie Metropolis (GZM); transport by its ZTM | CKAN and GTFS-RT, none | [6](../../ROADMAP.md#tier-6-generic-standards) |
| [MZK Zielona Góra](zielona-gora-gtfs.md) | MZK Zielona Góra Sp. z o.o. | GTFS, none | [6](../../ROADMAP.md#tier-6-generic-standards) |
| [Otwarte Dane Lublin](lublin-open-data.md) | City of Lublin | CKAN, none | [6](../../ROADMAP.md#tier-6-generic-standards) |
| [Otwarty Gdańsk](gdansk-open-data.md) | City of Gdańsk; ZTM Gdańsk and city units | CKAN and GTFS-RT, none | [6](../../ROADMAP.md#tier-6-generic-standards) |
| [ZDZiT Olsztyn](olsztyn-gtfs.md) | Olsztyn Roads, Greenery and Transport Authority (ZDZiT) | GTFS and GTFS-RT, none | [6](../../ROADMAP.md#tier-6-generic-standards) |
| [ZTM Poznań](poznan-ztm-gtfs.md) | Poznań Public Transport Authority (ZTM) | GTFS and GTFS-RT, none | [6](../../ROADMAP.md#tier-6-generic-standards) |
| [ZTP Kraków](krakow-ztp-gtfs.md) | Kraków Public Transport Authority (ZTP) | GTFS and GTFS-RT, none | [6](../../ROADMAP.md#tier-6-generic-standards) |
| [Łódź GTFS](lodz-gtfs.md) | City of Łódź | GTFS and GTFS-RT, none | [6](../../ROADMAP.md#tier-6-generic-standards) |
| [dane.kielce.eu](kielce-open-data.md) | City of Kielce; ZTM Kielce | REST, none | [7](../../ROADMAP.md#tier-7-city-open-data-platforms) |
| [Kraków open data](krakow-open-data.md) | City of Kraków | REST, none | [7](../../ROADMAP.md#tier-7-city-open-data-platforms) |
| [Rzeszów open data](rzeszow-open-data.md) | City of Rzeszów; ZTM Rzeszów | REST, none | [7](../../ROADMAP.md#tier-7-city-open-data-platforms) |
| [Warsaw API](warsaw-open-data.md) | City of Warsaw | REST, API key | [7](../../ROADMAP.md#tier-7-city-open-data-platforms) |
| [Wrocław open data](wroclaw-open-data.md) | City of Wrocław; run by its IT services centre (CUI) | REST, none | [7](../../ROADMAP.md#tier-7-city-open-data-platforms) |
| [ZDiTM Szczecin](szczecin-zditm.md) | Szczecin Roads and Public Transport Authority (ZDiTM) | REST, none | [7](../../ROADMAP.md#tier-7-city-open-data-platforms) |
| [e-TOLL](mf-e-toll.md) | National Revenue Administration (KAS), e-TOLL system | REST, certificate or VPN | [8](../../ROADMAP.md#tier-8-restricted-apis) |
| [GDDKiA KPD](gddkia-traffic-data.md) | General Directorate for National Roads and Motorways (GDDKiA) | SOAP, client certificate | [8](../../ROADMAP.md#tier-8-restricted-apis) |

## Probably not implementing

The e-Doręczenia UA and SE APIs, ZUS EWD and the national login node have catalogue files but no tier: the roadmap lists them under [Probably not implementing](../../ROADMAP.md#probably-not-implementing), with the reason for each.

## Checked: no public machine interface

The review looked for an API at these sources and found none: only a website, files on request, or an interface limited to named institutions. They get no file. A future check may find one.

- **Law and justice:** the National Register of Debtors (an API is only planned), Monitor Sądowy i Gospodarczy, the financial statement documents in eKRS, the common courts' judgment portal, the administrative courts' database (CBOSA), the Supreme Court, the Constitutional Tribunal, the Senate, ISAP (covered by the [ELI API](sejm-eli.md)), the Government Legislation Centre, the Patent Office, the UOKiK register of prohibited clauses, the land and mortgage registers (EKW), and e-Licytacje (unverified).
- **Finance and labour:** the KNF registers and public warnings, EUREKA tax rulings, e-Urząd Skarbowy, KOBiZE, the UKE registers, PFRON (e-PFRON2, SODiR), the PPK records (for PFR and financial institutions only), BFG (manual upload), ZUS calculators, eZUS for third parties and its certificate checks (web only), ZUS Banki+ (VPN for banks only), the Polish VAT-UE register (MF points to [VIES](eu-vies.md)), the Financial Ombudsman, and the MF register of tax scheme promoters (only [MDR](mf-mdr.md)).
- **Health:** the registers of physicians, pharmacists and other professions, CRUZM, AOTMiT, the Ministry of Health reimbursement lists (files only), GIF, URPL, the National Cancer Registry, the vaccination register (inside [P1 e-Rejestracja](cez-e-registration.md)), ICD-10 and other coding systems (files on dane.gov.pl), the P1 automatic prescription refunds and occupational-medicine recommendations (documentation only in the integrators' area), and the cross-border Patient Summary (NCPeH).
- **Statistics and culture:** election results of PKW and KBW (files only), Polona, the National Digital Archive, the Geostatistics Portal, SIO and the CKE exam results.
- **E-government and transport:** ePUAP web services (they exist, but no current official documentation is published), the PESEL register and the PESEL reservation check (authorised entities only), mObywatel and mDokumenty verification, the PKP PLK passenger portal, PKP Intercity, biznes.gov.pl, gov.pl, MPK Wrocław vehicle positions (undocumented), ZDiT Łódź (files only), UTK (files on dane.gov.pl), the ULC aircraft register and licences, DroneTower, the Police, SEWiK and KMZB (files and viewers only), Bydgoszcz, Toruń and Opole (TransXChange files only), the Zielona Góra city portal, and ZTM Lublin (no official GTFS feed found).
- **Water and forests:** the water cadastre, water service fees and other SIGW data (on request only), and the Forest Data Bank reports and data packages (request form only).

## Out of scope

| API | Reason |
|---|---|
| KSeF 2.0 (National e-Invoicing System), Ministry of Finance | It has an official .NET library: `ksef-client-csharp` from the Ministry of Finance's IT centre (MIT licence, published on GitHub Packages only). The [PEF](mrit-pef.md) platform, which forwards invoices to KSeF, stays in scope. |
