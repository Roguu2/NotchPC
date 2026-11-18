# NotchPC

Nakładka w stylu „Dynamic Island” dla Windows 11 (WPF, .NET 10). Plan i etapy: [PLAN.md](PLAN.md).

## Wymagania

- Windows 11 (działa też na Windows 10 2004+, ale nie było testowane)
- .NET 10 SDK do budowania, a do samego uruchamiania wystarczy .NET 10 Desktop Runtime

## Budowanie i uruchamianie

```bash
dotnet build NotchPC.sln
```

```bash
dotnet test tests/NotchPC.Tests
```

```bash
dotnet run --project src/NotchPC.App
```

Plik wykonywalny: `src/NotchPC.App/bin/Debug/net10.0-windows10.0.22621.0/NotchPC.exe`.

## Gdzie co jest

| Ścieżka | Zawartość |
|---|---|
| `src/NotchPC.Core` | logika bez UI: ustawienia (JSON), języki (`Localization/Strings*.resx`), pozycjonowanie |
| `src/NotchPC.Platform` | Win32: monitory i DPI, wykrywanie pełnego ekranu, styl okna nakładki, autostart |
| `src/NotchPC.App` | WPF: notch, widgety na pulpicie, okno ustawień (WPF-UI), ikona w trayu |
| `src/NotchPC.Sensors` | osobny proces czujników (LibreHardwareMonitor), kopiowany przy budowaniu do `sensors\` obok `NotchPC.exe` |
| `tests/NotchPC.Tests` | testy xUnit dla Core |
| `%AppData%\NotchPC\settings.json` | ustawienia użytkownika |
| `%AppData%\NotchPC\logs\notchpc.log` | log (błędy i zmiany stanu pełnego ekranu) |
| `%LocalAppData%\NotchPC\lyrics-cache` | pobrane teksty piosenek z LRCLIB (można bezpiecznie usunąć) |
| `%AppData%\NotchPC\clipboard` | historia schowka, szyfrowana DPAPI (usunięcie folderu = pusta historia) |
| `Obrazy\Screenshots` | zrzuty ekranu z notcha (folder do zmiany w ustawieniach) |

## Nowy język

1. Skopiuj `src/NotchPC.Core/Localization/Strings.pl.resx` jako `Strings.<kod>.resx` i przetłumacz wartości.
2. Dopisz kulturę w `Loc.SupportedCultures` i w `SatelliteResourceLanguages` w `Directory.Build.props`.
3. Test `LocalizationTests` sprawdzi, czy nie brakuje kluczy ani `{0}`.
