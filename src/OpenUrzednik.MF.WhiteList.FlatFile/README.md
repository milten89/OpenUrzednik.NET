# OpenUrzednik.MF.WhiteList.FlatFile

> ⚠️ **Unofficial:** OpenUrzednik.NET is a community project. It is not affiliated with, authorized or endorsed by the Polish Ministry of Finance, the National Revenue Administration (KAS) or any other Polish public institution.

Work in progress, planned for 1.2.0, not published yet. This package will check a NIP and a bank account against the daily [flat file](https://www.gov.pl/web/kas/plik-plaski) of the Ministry of Finance's VAT taxpayers list (Wykaz podatników VAT), a 7z archive, without calling the White List API. It reads the archive with [SharpCompress](https://github.com/adamhathcock/sharpcompress) and reuses the models of [OpenUrzednik.MF.WhiteList](https://www.nuget.org/packages/OpenUrzednik.MF.WhiteList).

> Part of [OpenUrzednik.NET](https://github.com/milten89/OpenUrzednik.NET). See the [main README](https://github.com/milten89/OpenUrzednik.NET#readme) for an overview of the project.

## .NET Framework

SharpCompress's assembly version changes with every release. An app on .NET Framework that resolves a newer SharpCompress than the one this package was built against needs a binding redirect. Automatic binding redirects are on by default for desktop apps on .NET Framework 4.5.1 and later (`<AutoGenerateBindingRedirects>true</AutoGenerateBindingRedirects>` in the project file; web apps need the redirect added to `web.config`). A test or library project that runs on .NET Framework also needs `<GenerateBindingRedirectsOutputType>true</GenerateBindingRedirectsOutputType>`. See [Redirect assembly versions](https://learn.microsoft.com/dotnet/framework/configure-apps/redirect-assembly-versions) on Microsoft Learn.
