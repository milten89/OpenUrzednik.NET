# OpenUrzednik.MF.WhiteList.FlatFile.Hosting

🇬🇧 Pełna dokumentacja jest po angielsku: [README.md](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.Hosting/README.md). Ta wersja zawiera tylko część informacyjną. Jeśli wersje się różnią, obowiązuje angielska.

> ⚠️ **Projekt nieoficjalny:** OpenUrzednik.NET to projekt społecznościowy. Nie jest powiązany z Ministerstwem Finansów, Krajową Administracją Skarbową (KAS) ani z żadną inną polską instytucją publiczną i nie działa z ich upoważnienia.

Pakiet jest w przygotowaniu (planowany na wersję 2.0.0) i nie został jeszcze opublikowany. Codziennie odświeża **plik płaski Białej Listy VAT** z pakietu [OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection/README.md) w hoście .NET: usługa w tle pobiera dzień do magazynu, gdy ministerstwo go opublikuje (po północy czasu polskiego), ponawia próby z rosnącym odstępem, dopóki pliku jeszcze nie ma, i zapisuje każdą próbę w logach.

> Część zestawu [OpenUrzednik.NET](https://github.com/milten89/OpenUrzednik.NET). Przegląd projektu po polsku znajdziesz w [głównym README](https://github.com/milten89/OpenUrzednik.NET/blob/main/README.pl.md).

## Instalacja

```bash
dotnet add package OpenUrzednik.MF.WhiteList.FlatFile.Hosting
```

## Użycie

```csharp
builder.Services.AddOpenUrzednikMFWhiteListFlatFile(options => options.Profile = WhiteListFlatFileProfile.Memory);
builder.Services.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh();
```

Pierwsza próba dnia rusza o `RefreshTime` czasu polskiego (domyślnie 00:05) albo od razu po starcie hosta, jeśli ta godzina już minęła. Nieudana próba jest ponawiana po `RetryDelay` (5 minut), a odstęp podwaja się po każdej porażce, aż do `MaxRetryDelay` (1 godzina). Po `MaxRefreshAttempts` nieudanych próbach (12) usługa zapisuje błąd w logach i czeka na następny dzień. Samo `AddOpenUrzednikMFWhiteListFlatFileDailyRefresh()` rejestruje też plik płaski z domyślnymi opcjami.

Aplikacja bez hosta albo z własnym harmonogramem (cron, Hangfire, Quartz.NET) wywołuje `IWhiteListFlatFileRefresher.RefreshAsync` sama i sama ponawia nieudane odświeżenie. Odświeżanie uruchamiaj w jednym procesie na zestaw katalogów: dwa procesy na tych samych magazynach pobiorą dzień dwa razy.

## Więcej po angielsku

- [Opcje](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.Hosting/README.md#options)
- [Błędy i zatrzymanie hosta](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.Hosting/README.md#errors)
- [Rejestracja kluczowana (`AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh`)](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.Hosting/README.md#several-flat-file-setups)
- [Logowanie](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.Hosting/README.md#logging)
