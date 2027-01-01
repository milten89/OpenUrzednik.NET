# OpenUrzednik.MF.WhiteList.FlatFile

🇬🇧 Pełna dokumentacja jest po angielsku: [README.md](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md). Ta wersja zawiera tylko część informacyjną. Jeśli wersje się różnią, obowiązuje angielska.

> ⚠️ **Projekt nieoficjalny:** OpenUrzednik.NET to projekt społecznościowy. Nie jest powiązany z Ministerstwem Finansów, Krajową Administracją Skarbową (KAS) ani z żadną inną polską instytucją publiczną i nie działa z ich upoważnienia.

> 🆕 **Jeszcze nieopublikowany:** pakiety pliku płaskiego ukażą się razem w wersji 2.0.0. Do tego czasu nie ma ich w nuget.org, więc `dotnet add package` i odnośniki do tych pakietów w nuget.org jeszcze nie działają.

Sprawdza NIP i numer rachunku bankowego w dziennym [pliku płaskim](https://www.gov.pl/web/kas/plik-plaski) **Białej Listy VAT** (Wykaz podatników VAT Ministerstwa Finansów, archiwum 7z) bez wywoływania API. Do odczytu archiwum używa biblioteki [SharpCompress](https://github.com/adamhathcock/sharpcompress), a modele bierze z pakietu [OpenUrzednik.MF.WhiteList](https://www.nuget.org/packages/OpenUrzednik.MF.WhiteList).

Sprawdzenie w pliku płaskim nie daje identyfikatora zapytania (`requestId`), który zwraca API. Co potwierdza plik, co warto przechowywać i kiedy lepiej użyć API, opisuje angielski README: [What a check proves](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#what-a-check-proves).

> Część zestawu [OpenUrzednik.NET](https://github.com/milten89/OpenUrzednik.NET). Przegląd projektu po polsku znajdziesz w [głównym README](https://github.com/milten89/OpenUrzednik.NET/blob/main/README.pl.md).

## Instalacja

```bash
dotnet add package OpenUrzednik.MF.WhiteList.FlatFile
```

Z kontenerem DI zainstaluj zamiast niego pakiet [OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection](https://www.nuget.org/packages/OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection), a do codziennego odświeżania w hoście pakiet [OpenUrzednik.MF.WhiteList.FlatFile.Hosting](https://www.nuget.org/packages/OpenUrzednik.MF.WhiteList.FlatFile.Hosting). Oba instalują ten pakiet jako zależność.

## Użycie

Bez kontenera DI i bez hosta: klient pobierania, magazyn dni (hot store), archiwum dni (cold cache), obiekt odświeżający dane (refresher) i weryfikator.

```csharp
using OpenUrzednik.MF.WhiteList.FlatFile;

var options = new WhiteListFlatFileOptions();                 // the defaults: 2 days hot, 30 days of archives
var client = new WhiteListFlatFileDownloadClient(httpClient, options);
using var store = new WhiteListFlatFileDiskStore();           // the hot store: OpenUrzednik/MF.WhiteList.FlatFile/hot under local application data
var archiveStore = new WhiteListFlatFileDiskArchiveStore();   // the cold cache: OpenUrzednik/MF.WhiteList.FlatFile/cold
var refresher = new WhiteListFlatFileRefresher(client, store, archiveStore, options: options);
var verifier = new WhiteListFlatFileVerifier(store, options);

// Once a day, after midnight (Warsaw time): today's day into the hot store, its archive into the cold cache.
var refresh = await refresher.RefreshAsync(cancellationToken);
if (refresh.IsSuccess)
    Console.WriteLine($"{refresh.Value.Day.Date:yyyy-MM-dd} from {refresh.Value.Source}; {refresh.Value.DeletedDays.Count} hot days deleted");
else
    Console.WriteLine(refresh.Errors[0].Message); // try again later: the stores keep what they had

// An audit of a past day: restore it from the cold cache, then check against that date.
var auditDay = new DateTime(2026, 12, 4);
var restore = await refresher.RestoreAsync(auditDay, cancellationToken);
if (restore.IsSuccess)
{
    var check = await verifier.CheckNipBankAccountAsync("1234563218", "61 1090 1014 0000 0712 1981 2874", auditDay, cancellationToken);
    // Record the check: the time, the NIP and account, check.Value.FileDate, VatStatus and VirtualAccount.
}
```

Błędy, takie jak plik jeszcze nieopublikowany, limit pobierania albo uszkodzone archiwum, wracają w wyniku, a nie jako wyjątki.

## Więcej po angielsku

- [Pobieranie dnia](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#getting-a-day)
- [Sprawdzanie NIP i rachunku](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#checking-a-nip-and-account)
- [Co potwierdza sprawdzenie w pliku płaskim](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#what-a-check-proves)
- [Kiedy lepiej użyć API](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#when-to-use-the-api-instead)
- [Odświeżanie, magazyn dni i archiwum](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#keeping-days-up-to-date)
- [Uszkodzone archiwa](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#damaged-archives)
- [Naprawa uszkodzonego dnia w magazynie](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#a-damaged-hot-day)
- [Kontener DI i host](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#with-dependency-injection-or-a-host)
- [Koszty: dysk, pamięć i czas](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#costs)
- [Profile wydajności](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#choosing-a-profile)
- [Logowanie i śledzenie](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#logging-and-tracing)
- [Telemetria: spany, metryki i identyfikatory zdarzeń logów](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#telemetry-reference)
- [.NET Framework](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#net-framework)
- [Zgodność wersji, wersje SharpCompress, trimming i Native AOT](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#compatibility)
- [Źródła](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile/README.md#sources)
