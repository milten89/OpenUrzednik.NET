# OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection

🇬🇧 Pełna dokumentacja jest po angielsku: [README.md](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection/README.md). Ta wersja zawiera tylko część informacyjną. Jeśli wersje się różnią, obowiązuje angielska.

> ⚠️ **Projekt nieoficjalny:** OpenUrzednik.NET to projekt społecznościowy. Nie jest powiązany z Ministerstwem Finansów, Krajową Administracją Skarbową (KAS) ani z żadną inną polską instytucją publiczną i nie działa z ich upoważnienia.

> 🆕 **Jeszcze nieopublikowany:** pakiety pliku płaskiego ukażą się razem w wersji 2.0.0. Do tego czasu nie ma ich w nuget.org, więc `dotnet add package` i odnośniki do tych pakietów w nuget.org jeszcze nie działają.

Rejestruje **plik płaski Białej Listy VAT** z pakietu [OpenUrzednik.MF.WhiteList.FlatFile](https://www.nuget.org/packages/OpenUrzednik.MF.WhiteList.FlatFile) w Microsoft.Extensions.DependencyInjection: weryfikator, klienta pobierania na nazwanym `HttpClient`, odświeżanie i magazyny na dysku, ze sprawdzanymi opcjami, logowaniem, śledzeniem i metrykami. Każdy magazyn, format archiwum i politykę przechowywania dni podmienisz jednym wywołaniem.

> Część zestawu [OpenUrzednik.NET](https://github.com/milten89/OpenUrzednik.NET). Przegląd projektu po polsku znajdziesz w [głównym README](https://github.com/milten89/OpenUrzednik.NET/blob/main/README.pl.md).

## Instalacja

```bash
dotnet add package OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection
```

## Użycie

```csharp
builder.Services.AddOpenUrzednikMFWhiteListFlatFile(options => options.Profile = WhiteListFlatFileProfile.Memory);
```

```csharp
public sealed class PaymentCheck(IWhiteListFlatFileVerifier verifier)
{
    public Task<OpenUrzednikResult<WhiteListFlatFileCheckResult>> CheckAsync(string nip, string account, DateTime date, CancellationToken cancellationToken)
        => verifier.CheckNipBankAccountAsync(nip, account, date, cancellationToken);
}
```

Weryfikator sprawdza dni zapisane w magazynie. Dzień, którego tam nie ma, kończy się błędem `WhiteListFlatFileDayNotFoundError`, więc najpierw pobierz go przez `IWhiteListFlatFileRefresher`, np. raz na noc, gdy ministerstwo opublikuje plik (po północy czasu polskiego). Pakiet nie dodaje ponawiania zapytań ani limitów czasu. Codzienne odświeżanie z ponawianiem prób w hoście da pakiet [OpenUrzednik.MF.WhiteList.FlatFile.Hosting](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.Hosting/README.pl.md).

## Więcej po angielsku

- [Wybór magazynów, formatu archiwum i polityki przechowywania dni](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection/README.md#choosing-the-stores)
- [Profile wydajności](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection/README.md#choosing-a-profile)
- [Opcje i rejestracja kluczowana (`AddKeyedOpenUrzednikMFWhiteListFlatFile`)](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection/README.md#several-flat-file-setups)
- [Ponawianie zapytań i limity czasu](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection/README.md#resilience)
- [Logowanie i śledzenie](https://github.com/milten89/OpenUrzednik.NET/blob/main/src/OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection/README.md#logging-and-tracing)
