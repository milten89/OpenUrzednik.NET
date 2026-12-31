# Getting help

- **Questions** about using the packages: open an issue with the [question form](https://github.com/milten89/OpenUrzednik.NET/issues/new?template=0-question.yml). Polish or English is fine.
- **Missing or unexpected data:** check [NBP's API](https://api.nbp.pl/en.html), the Ministry of Finance (KAS) [VAT taxpayers list](https://www.gov.pl/web/kas/wykaz-podatnikow-vat) or its [flat file](https://www.gov.pl/web/kas/plik-plaski) first. The library returns what the source publishes; the [OpenUrzednik.Nbp README](src/OpenUrzednik.Nbp/README.md#data-availability-and-limits) lists when NBP publishes and what its API limits are, the [OpenUrzednik.MF.WhiteList README](src/OpenUrzednik.MF.WhiteList/README.md#api-limits-and-quota) the White List's limits, and the [OpenUrzednik.MF.WhiteList.FlatFile README](src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#getting-a-day) when the ministry publishes the flat file and how long it keeps it.
- **Bugs and feature requests:** use the other [issue forms](https://github.com/milten89/OpenUrzednik.NET/issues/new/choose).
- **Security vulnerabilities:** never in a public issue. See [SECURITY.md](SECURITY.md).
- **Code of conduct concerns:** see [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md).

The maintainer works on this project in spare time and offers no paid support. The [Versioning and support](README.md#versioning-and-support) section says which versions get fixes.
