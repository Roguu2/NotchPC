# NotchPC: plan architektury i etapów

Status: **szkic do zatwierdzenia**, decyzje z pytań wpisane w sekcji 5. Kodu jeszcze nie ma.
Data: 2026-11-17.

> **Uwaga:** folderu `./ref` ze screenami nie ma w `C:\Moje\NotchApp` (szukałem też w `C:\Moje`, na Pulpicie i w Pobranych). Styl opisany niżej wynika z Twojego opisu i z tego, jak wygląda Dynamic Island / Notch Pixel. Po wrzuceniu screenów poprawię sekcję „Wygląd”.

---

## 0. Co sprawdziłem na tym PC (stan faktyczny)

| Rzecz | Wynik | Co to zmienia |
|---|---|---|
| Windows | 11 Pro, 26H2 (build 26300) | Mamy najnowsze API WinRT i nowe zasady prywatności (lokalizacja vs Wi-Fi). |
| .NET SDK | 8.0.422, 9.0.315, **10.0.400** | Patrz decyzja o .NET 10 niżej. |
| git | 2.55 | OK. |
| Konto | członek Administratorów (UAC, proces normalnie bez podniesienia) | Jednorazowe kroki „jako admin” są możliwe (jedno okno UAC). |
| **Grupa „Użytkownicy dzienników wydajności”** | **jesteś już członkiem** | Sesje ETW (czyli FPS przez PresentMon) powinny działać **bez admina**. Do potwierdzenia w etapie 7. |
| CPU / GPU | i9-9900K, RTX 2070 | Temperatura GPU przez NVAPI bez admina. Temperatura CPU wymaga sterownika jądra (patrz ryzyka). |
| Monitory | DISPLAY1 2560×1440 (główny), DISPLAY2 1920×1080 (po lewej) | Multi-monitor od początku. Skalowanie DPI może się różnić między ekranami. |
| Sieć | tylko Ethernet (Realtek), **brak karty Wi-Fi** | Kafelek Wi-Fi na tym PC nie ma czego przełączać. Pytanie niżej. |
| Jasność | WMI `WmiMonitorBrightness` nic nie zwraca (to desktop) | Jasność tylko przez DDC/CI monitora. Działa, jeśli monitor ma DDC/CI włączone w OSD. |

---

## 1. Stack: co zmieniam względem rekomendacji i dlaczego

| Element | Propozycja | Uzasadnienie |
|---|---|---|
| Runtime | **.NET 10 (LTS) zamiast .NET 8** | Wsparcie .NET 8 skończyło się 10.11.2026, więc tydzień temu. .NET 10 to aktualne LTS (do XI 2028), a SDK 10.0.400 już masz. Kod WPF jest taki sam. |
| TFM | `net10.0-windows10.0.22621.0` | Daje dostęp do WinRT (SMTC, Graphics.Capture) bez dodatkowych paczek. |
| UI | WPF | Zostaje. |
| WPF-UI (lepoco) | **tylko okno Ustawień** (Mica, kontrolki Fluent) | Notch, panele i widgety rysuję sam, bo WPF-UI nie robi kształtów pigułki ani animacji rozwijania. Nie potrzebuję go w każdym oknie. |
| Tray | `System.Windows.Forms.NotifyIcon` (część frameworka) | Zero dodatkowych paczek. |
| Głośność / mikrofon | własny interop COM Core Audio (`IMMDeviceEnumerator`, `IAudioEndpointVolume`) | Około 200 linii zamiast całego NAudio. |

### Zależności (każda uzasadniona)

| Paczka | Licencja | Po co | Bez niej |
|---|---|---|---|
| WPF-UI | MIT | okno ustawień w stylu Win11 | ręczne style, sporo pracy |
| Microsoft.Web.WebView2 | MS (darmowa) | panel web | nie da się |
| LibreHardwareMonitorLib | MPL-2.0 | temperatury CPU/GPU, obciążenie GPU | temp. CPU nieosiągalna |
| Ical.Net | MIT | parser ICS z wydarzeniami cyklicznymi (RRULE) | własny parser RRULE to dużo błędogennej pracy |
| QRCoder | MIT | kod QR do parowania telefonu | własny enkoder QR to zbędna praca |
| PresentMon (konsola, exe od Intela) | MIT | FPS przez ETW | własna analiza zdarzeń DxgKrnl/DXGI to tygodnie pracy |
| xUnit (tylko projekt testów) | Apache-2.0 | testy parserów LRC/ICS/ustawień | brak testów |
| Microsoft.AspNetCore.App (framework, nie NuGet) | MIT | serwer pilota (Kestrel + WebSocket) | HttpListener wymaga `netsh urlacl` (admin) do nasłuchu w LAN |

Darmowe API: LRCLIB, Open-Meteo (+ ich geokodowanie miasta), Twitch IRC (anonimowo), prywatny link ICS z Google. Żadne nie wymaga konta ani klucza.

---

## 2. Architektura

### 2.1 Projekty

```
NotchPC.sln
├─ src/NotchPC.App        WPF: okna, notch, panele, widgety, tray, ustawienia, serwer pilota
├─ src/NotchPC.Core       logika bez UI: modele, ustawienia, parsery (LRC, ICS), interfejsy usług
├─ src/NotchPC.Platform   interop Win32/WinRT: Core Audio, SMTC, Graphics.Capture, DDC/CI, schowek, hooki okien
├─ src/NotchPC.Sensors    osobny mały proces: LibreHardwareMonitor + PresentMon, wysyła dane przez named pipe
└─ tests/NotchPC.Tests    xUnit dla Core
```

**Dlaczego czujniki w osobnym procesie:**
- jeśli kiedyś będą potrzebne uprawnienia admina (temp. CPU), podnosimy tylko ten mały proces, a nie całą aplikację;
- aplikacja główna **musi** działać bez admina, bo inaczej przeciąganie plików z Eksploratora na notch nie zadziała (Windows blokuje drag&drop z procesu o niższych uprawnieniach do wyższego, czyli UIPI);
- proces czujników działa tylko wtedy, gdy widget statystyk albo nakładka gry jest widoczna. W innym razie jest zamknięty i daje 0% CPU.

### 2.2 Moduły i cykl życia (klucz do 0% CPU)

Każda funkcja to moduł:

```csharp
interface IModule {
    string Id { get; }
    void Initialize();      // rejestracja, bez wątków i timerów
    void OnVisible();       // panel lub widget pokazany: start odświeżania
    void OnHidden();        // schowany: stop timerów, zwolnienie zasobów
}
```

Zasady:
- **Żadnych timerów, gdy nic nie jest widoczne.** Timery istnieją tylko między `OnVisible` i `OnHidden`.
- Wszystko, co się da, działa na zdarzeniach systemowych:
  - SMTC: `MediaPropertiesChanged`, `PlaybackInfoChanged`, `TimelinePropertiesChanged`;
  - schowek: `AddClipboardFormatListener` (wiadomość `WM_CLIPBOARDUPDATE`);
  - pierwszy plan i pełny ekran: `SetWinEventHook(EVENT_SYSTEM_FOREGROUND)` oraz rejestracja jako appbar (Windows sam wysyła `ABN_FULLSCREENAPP`);
  - głośność: `IAudioEndpointVolumeCallback`;
  - zmiana monitorów i DPI: `WM_DISPLAYCHANGE`, `WM_DPICHANGED`.
- Najechanie myszą na notch to zwykłe `MouseEnter` okna, bez odpytywania pozycji kursora.
- WebView2 tworzony leniwie i zamykany po N sekundach od schowania (sam trzyma ~100–150 MB RAM).
- Animacje WPF tylko podczas rozwijania i zwijania. Po skończeniu nie ma żadnych `CompositionTarget.Rendering`.

### 2.3 Okna

| Okno | Typ | Uwagi |
|---|---|---|
| Notch (jeden na monitor albo na wybranym) | bez ramki, `AllowsTransparency`, topmost, `WS_EX_TOOLWINDOW` (nie ma go w Alt+Tab) | stały rozmiar „rozwiniętego” obszaru. Kształt i rozmiar animuje się w środku, bez zmiany rozmiaru okna, bo zmiana rozmiaru HWND co klatkę szarpie. Obszar poza pigułką jest „przezroczysty dla kliknięć” (hit-test). |
| Panel web | **osobne, zwykłe (nie warstwowe) okno** pod notchem | WebView2 nie renderuje się w oknie z `AllowsTransparency=True` (to tzw. „airspace”). Zaokrąglenie robi DWM (`DWMWA_WINDOW_CORNER_PREFERENCE`), więc rogi mają ~8 px, a nie tyle co pigułka. |
| Toasty | warstwowe okno topmost, wyjeżdża z notcha | |
| Widgety pulpitu | jedno okno na widget, przypięte do pulpitu | patrz ryzyko R4 |
| Nakładka gry | cienki pasek, topmost, `WS_EX_TRANSPARENT` (kliknięcia przechodzą do gry) | |
| Notch na pasku zadań | osobne małe okno nad paskiem | patrz ryzyko R8 |
| Ustawienia | WPF-UI `FluentWindow` z Mica | zwykłe okno aplikacji |

### 2.4 Wygląd (na podstawie `ref/`)

Co widać na screenach:
- `Notch.jpg`, `Notch2.jpg`: notch to **pływający panel** odsunięty kilka px od górnej krawędzi, ze wszystkimi rogami mocno zaokrąglonymi (nie „przyklejony” do krawędzi jak w MacBooku). U góry jest rząd cienkich białych ikon-zakładek, a zębatka ustawień jest oddzielona pionową kreską. Panel aplikacji jest prawie czarny, a panel muzyki półprzezroczysty z kolorową poświatą z okładki. Tekst piosenki to **osobna karta pod notchem** z przyciskiem X.
- `Widgets.jpg`: ciemne karty z cienką jasną ramką, promień ~16 px, liczby pisane monospace.
- `IngameOverlay.jpg`: czarna pigułka na górze, monospace, małe paski przy CPU/GPU/RAM.

Założenia:
- Pigułka: czarna, prawie nieprzezroczysta (jak Dynamic Island), promień = połowa wysokości.
- Panele po rozwinięciu: ciemne (#141414–#1C1C1C przy ~85–92% krycia), promień 24–28 px, białe ikony liniowe (Segoe Fluent Icons albo własne ścieżki SVG).
- Animacja: sprężynka (`ElasticEase`/`BackEase` z małą amplitudą, ok. 300–350 ms) na szerokości, wysokości i promieniu. Zawartość pojawia się z opóźnionym fade-in.
- **Rozmycie tła:** patrz ryzyko R1. Proponuję prawdziwy akryl (DWM) tylko tam, gdzie okno jest prostokątem z małym zaokrągleniem, czyli widgety, panel web i ustawienia. Animowany notch dostaje ciemne półprzezroczyste tło bez prawdziwego rozmycia.
- Motyw: ciemny domyślnie, kolor akcentu z ustawień albo z systemu.

### 2.5 Ustawienia, języki, autostart

- `%AppData%\NotchPC\settings.json` (System.Text.Json, wersjonowanie schematu i migracje). Zapis atomowy: plik tymczasowy, potem zamiana.
- Sekrety (link ICS, token pilota) szyfrowane DPAPI (`ProtectedData`, tylko dla Twojego konta Windows).
- Języki: `Strings.resx` (EN, domyślny) i `Strings.pl.resx`. Przełączanie bez restartu przez obiekt z `INotifyPropertyChanged` i indeksatorem. Kolejny język to po prostu kolejny plik `.resx`.
- Autostart: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, bez admina.
- Konfigurowalne: włączone zakładki i ich kolejność, włączone widgety i ich pozycje (per monitor), monitor notcha, motyw, akcent, język, opóźnienie rozwijania, skróty.

### 2.6 Wydawanie

Etapy 1–5: zwykły folder `publish` (framework-dependent, potrzebny .NET 10 Desktop Runtime) albo self-contained jednym plikiem.
Jeśli zgodzisz się na „tożsamość pakietu” (R2), dochodzi rejestracja *sparse package* przy pierwszym uruchomieniu.

---

## 3. Ryzyka i ograniczenia (powiedziane wprost)

### R1. Rozmycie (blur) pod animowanym notchem
WPF w trybie przezroczystym (`AllowsTransparency`) **nie umie** rozmyć tego, co jest pod oknem. Systemowy akryl/Mica (DWM) działa tylko na całe okno-prostokąt z zaokrągleniem ~8 px i nie podąża za animowanym kształtem pigułki. Nieudokumentowane `SetWindowCompositionAttribute` (stary akryl) rozmywa cały prostokąt okna, więc widać rozmyte „kanciaste” tło poza pigułką.
**Propozycja:** pigułka i panele notcha ciemne półprzezroczyste bez rozmycia (Dynamic Island i tak jest czarny), a prawdziwy akryl na widgetach, panelu web i w ustawieniach.

### R2. Odczyt powiadomień systemowych wymaga tożsamości pakietu
`UserNotificationListener` wymaga zadeklarowania capability `userNotificationListener` w manifeście pakietu, czyli aplikacja musi mieć **package identity**. Zwykły WPF tego nie ma (są zgłoszenia błędu `0x80070490` mimo statusu „Allowed”). Opcje:
- **A) Sparse package (polecam):** aplikacja dalej jest zwykłym exe, ale rejestruje mały pakiet MSIX „z zewnętrzną lokalizacją”. Pakiet musi być podpisany. Wystarczy własny certyfikat, ale trzeba go raz zainstalować w „Zaufane osoby” komputera (**jedno okno UAC**). Potem w Ustawieniach Windows → Prywatność → Powiadomienia dajesz zgodę.
- B) Pełne MSIX dla całej aplikacji: to samo z certyfikatem, ale więcej ograniczeń (wirtualizacja AppData i rejestru, autostart przez StartupTask).
- C) Bez czytania powiadomień systemowych: tylko własne toasty NotchPC (muzyka, timer, kalendarz, schowek, pilot).
Nawet z tożsamością dostajesz **tekst i ikonę** powiadomienia, ale nie możesz z niego odpowiedzieć ani kliknąć jego przycisków. To ograniczenie API.

### R3. Temperatura CPU wymaga sterownika jądra
LibreHardwareMonitor przeszedł z WinRing0 (Defender oznacza go jako podatny sterownik) na **PawnIO**, który trzeba **zainstalować osobno** (instalacja sterownika wymaga admina). Bez niego nie ma temp. CPU (ani zegarów i watów CPU).
- Bez admina działa: obciążenie CPU (`GetSystemTimes`), RAM, sieć (statystyki interfejsu), **obciążenie i temperatura RTX 2070** (NVAPI).
- Temp. CPU: (a) jednorazowo instalujesz PawnIO, a proces `NotchPC.Sensors` startuje z Harmonogramu zadań z najwyższymi uprawnieniami (bez UAC przy każdym logowaniu); albo (b) widget pokazuje „—” zamiast temp. CPU.
Dokładne wymagania PawnIO (czy sam odczyt potrzebuje podniesionego procesu) sprawdzę w etapie 3, zanim cokolwiek obiecam. **Do weryfikacji.**

### R4. Przypinanie widgetów „do pulpitu”
Klasyczny trik (osadzenie okna w `WorkerW` za ikonami pulpitu) jest nieudokumentowany i w nowszych Windows 11 struktura okien pulpitu się zmieniła. Na buildzie 26300 trzeba to sprawdzić w praktyce. Plan B: okno „zawsze na spodzie” (`HWND_BOTTOM`) bez paska zadań, które po Win+D wraca na miejsce. Pierwsza rzecz w etapie 3 to krótki test obu podejść na Twoim PC.

### R5. FPS w grach
| Opcja | Admin? | Dokładność | Ryzyko |
|---|---|---|---|
| **PresentMon (ETW)** | nie, jeśli jesteś w grupie „Użytkownicy dzienników wydajności”, **a jesteś** | dokładne, DX9–12, Vulkan, OpenGL | brak. To tylko odczyt zdarzeń systemu, nic nie wstrzykujemy do gry. |
| Wstrzykiwanie / hook (jak RTSS) | nie | dokładne | **anty-cheaty (FACEIT, Vanguard, EAC) mogą to wykryć i zbanować**, odpada |
| `DwmGetCompositionTimingInfo` | nie | mierzy odświeżanie pulpitu, nie gry | bezużyteczne przy fullscreenie |
| Liczniki „GPU Engine” (PDH) | nie | to obciążenie GPU, nie FPS | nie daje FPS |

**Rekomendacja:** PresentMon (exe konsolowe, MIT), uruchamiany przez `NotchPC.Sensors` tylko przy włączonej nakładce, filtrowany do procesu na pierwszym planie.
Ograniczenie: gry w **prawdziwym exclusive fullscreen** (rzadkie, głównie stare DX9/DX11 z wyłączonymi optymalizacjami pełnoekranowymi) mogą zasłonić każde okno topmost. W trybie bez ramki i przy domyślnych „optymalizacjach pełnoekranowych” Win11 nakładka jest widoczna.

### R6. Wi-Fi
- Ten PC **nie ma karty Wi-Fi**.
- Na Windows 11 24H2+ skanowanie sieci i odczyt SSID wymaga włączonej **lokalizacji dla aplikacji klasycznych** (Ustawienia → Prywatność i zabezpieczenia → Lokalizacja → „Zezwalaj aplikacjom klasycznym…”), bo lista sieci zdradza położenie.
- Propozycja: kafelek Wi-Fi pokazuje się tylko, gdy jest karta Wi-Fi. Na tym PC zamiast niego jest kafelek „Sieć” (status Ethernet i VPN, skrót do ustawień).

### R7. Jasność
Na desktopie tylko DDC/CI (`SetMonitorBrightness` z `dxva2.dll`, bez admina). Musi być włączone w menu monitora. Każda zmiana trwa 50–100+ ms, więc suwak wysyła wartość z opóźnieniem (debounce). Część monitorów (np. przez niektóre przejściówki lub stacje dokujące) nie obsługuje DDC/CI. Wtedy suwak jest wyszarzony.

### R8. Notch na pasku zadań (Windows 11)
Windows 11 nie obsługuje już „deskbandów” (własnych elementów w pasku). Jedyne wyjście to osobne małe okno topmost nałożone na pasek. Ryzyko: po kliknięciu paska ten potrafi wskoczyć nad nasze okno. Trzeba będzie je „podnosić” na zdarzeniu pierwszego planu. To w ostatnim etapie, jako eksperyment.

### R9. Telefon (pilot)
- „Prawdziwe” PWA (ikona bez paska przeglądarki, service worker) wymaga **HTTPS z zaufanym certyfikatem**. Po LAN na `http://192.168.x.x` telefon tego nie zainstaluje jako PWA. Będzie to strona otwarta z kodu QR, którą można dodać do ekranu głównego jako skrót (otworzy się w Chrome). Pełne PWA wymagałoby własnej domeny i certyfikatu, czyli konta i opłat, więc odpada.
- Przy pierwszym nasłuchu w LAN Windows Firewall zapyta o zgodę (sieć prywatna). To jedno okno UAC.
- Bezpieczeństwo: losowy token w QR, serwer odrzuca adresy spoza podsieci lokalnej, WebSocket z tokenem, możliwość unieważnienia sparowania, wyłączenie PC tylko z potwierdzeniem na PC lub telefonie (do wyboru w ustawieniach).
- Touchpad i klawiatura przez `SendInput`: **nie działa w oknach uruchomionych jako admin** (UIPI) ani na ekranie UAC. Część gier z anty-cheatem ignoruje wstrzyknięte zdarzenia.

### R10. Nagrywanie ekranu
`Windows.Graphics.Capture` daje **tylko obraz, bez dźwięku**. Dźwięk to osobne przechwytywanie WASAPI loopback i synchronizacja w enkoderze (Media Foundation). Proponuję najpierw wideo bez dźwięku (MP4 H.264 przez Media Foundation, sprzętowo na NVENC), dźwięk jako osobny krok. Żółta ramka przechwytywania: można ją wyłączyć (`IsBorderRequired = false`), ale wymaga to zgody użytkownika, a dla aplikacji bez pakietu to **do weryfikacji**.

### R11. Muzyka i teksty
- SMTC działa bez pakietu i bez admina. Spotify, przeglądarki (Chromium), Windows Media Player i większość odtwarzaczy to obsługują.
- Pozycja utworu z SMTC przychodzi rzadko (niektóre aplikacje wysyłają ją tylko przy pauzie lub przewijaniu). Pasek i teksty będą liczone lokalnie od ostatniej znanej pozycji. Przy aplikacjach, które w ogóle nie podają pozycji, synchronizacja tekstu nie zadziała, wtedy pokażę tekst bez podświetlania.
- LRCLIB nie ma wszystkiego. Gdy brak tekstu synchronizowanego, pokazuję zwykły, a gdy nic nie ma, piszę „brak tekstu”. Wyniki trzymam w cache na dysku.
- „Falujący pasek”: animacja działa tylko, gdy panel jest widoczny i muzyka gra.

### R12. Mikrofon i słuchawki
Wyciszenie mikrofonu: `IAudioEndpointVolume.SetMute` na domyślnym urządzeniu nagrywania. Działa, ale niektóre aplikacje (Discord z własnym przetwarzaniem) mają własne wyciszenie, którego to nie zmienia. To wyciszenie na poziomie systemu.

### R13. Schowek: prywatność
Menedżery haseł oznaczają kopiowane hasła formatami `ExcludeClipboardContentFromMonitorProcessing` / `CanIncludeInClipboardHistory=0`. Respektuję je i takich wpisów nie zapisuję.

### R14. Twitch
Anonimowe IRC (`justinfan…`, WebSocket `wss://irc-ws.chat.twitch.tv`) działa tylko do odczytu. Emotki Twitcha przychodzą w tagach i wczytuję je z CDN. Emotki BTTV/7TV wymagają ich API (darmowe, bez kont), ale to opcja na później.

---

## 4. Etapy

Każdy etap: gałąź `etap/N-nazwa`, `TreatWarningsAsErrors=true` (kompiluje się bez ostrzeżeń), testy xUnit dla logiki, commit i krótki raport (co działa, jak testować krok po kroku, co nie wyszło). Kolejny etap zaczynam od `main` po Twoim „ok”.

### Etap 1: szkielet + notch + animacje
- Solucja, projekty, `Directory.Build.props` (nullable, warnings as errors, analizatory).
- Manifest PerMonitorV2 DPI, jedna instancja (mutex), tray (Pokaż/Ukryj, Ustawienia, Zakończ), autostart.
- Ustawienia JSON + DPAPI, języki PL/EN (infrastruktura), puste okno Ustawień (WPF-UI).
- Notch: pigułka u góry, rozwijanie po najechaniu (z małym opóźnieniem), zwijanie po wyjechaniu, pasek zakładek (ikony i placeholdery), wybór monitora, poprawne DPI na obu ekranach, ukrywanie przy pełnoekranowej aplikacji (`ABN_FULLSCREENAPP`).
- Pomiar: 0% CPU w spoczynku (Menedżer zadań i PerfView/`dotnet-counters`).

### Etap 2: muzyka + tekst
- SMTC: okładka, tytuł, wykonawca, prev/play/next, pasek postępu (z falą), przewijanie, głośność systemowa, wyciszenie mikrofonu.
- „Mini” stan notcha podczas grania (okładka i fala w pigułce, jak w Dynamic Island).
- LRCLIB: tekst synchronizowany, przewijanie, podświetlona linia, cache.

**Stan po etapie 2 (17.11.2026):**
- Sesję wybieram tak: spośród grających wygrywa ta z typem „Music”, potem „bieżąca” sesja Windows. Przeglądarki (Brave/Chromium) zgłaszają każdą kartę jako „Music”, więc film na YouTube/TikToku i Spotify są traktowane tak samo.
- Pasek postępu (po uwagach): gładki zaokrąglony pasek zamiast fali. Po najechaniu pogrubia się i pokazuje kulkę oraz dymek z czasem. Klik/przeciągnięcie przewija, kółko myszy przewija o ±5 s. Animacja działa tylko podczas najechania. Wcześniejsza animowana fala (30 kl./s) kosztowała ~16% rdzenia, bo WPF przy przezroczystym oknie przerysowuje całe okno w każdej klatce.
- Poprawka: przewijanie nie działało, bo pasek był rysowany bez tła, a WPF przyjmuje kliknięcie tylko na narysowanych pikselach (2-pikselowej linii).
- Karta z tekstem: przeciąganie za nagłówek (także na inny monitor). Pozycja jest zapamiętana per monitor i przycinana do obszaru roboczego, a dwuklik w nagłówek albo przycisk w ustawieniach przywraca ją pod notch.
- Poprawka: tekst znikał po ok. minucie utworu, bo lista linii była przycinana do wysokości karty („layout clipping” w siatce). Lista siedzi teraz w `Canvas`.
- Zmierzone zużycie CPU (i9-9900K, % jednego rdzenia):
  - nic nie gra albo nic nie widać: 0;
  - pigułka z animowanym equalizerem (15 kl./s): ~3 (poprawione w etapie 3: wcześniejsze ~0,4 było błędnym pomiarem; to stały narzut WPF na każdą klatkę przezroczystego okna, niezależny od jego rozmiaru);
  - pigułka bez animacji: nie zmierzone wiarygodnie (pomiar zaburzyło otwarte okno ustawień);
  - rozwinięty panel muzyki: ~1,6;
  - karta z tekstem: ~1,7.
- Okładki i teksty: cache LRCLIB w `%LocalAppData%\NotchPC\lyrics-cache`. Trafienia są trzymane bezterminowo, a „nie znaleziono” przez 3 dni.

### Etap 3: widgety pulpitu
- Test przypinania (R4), potem: Focus timer (25+5, start, −, +, toast na koniec), pogoda (Open-Meteo, miasto z ustawień), kalendarz (ICS, najbliższe wydarzenie), statystyki (CPU/GPU/RAM, temperatury, download/upload) przez `NotchPC.Sensors`.
- Przeciąganie i zapamiętywanie pozycji per monitor.

**Stan po etapie 3 (17.11.2026):**
- **R4 rozwiązane:** na buildzie 26300 okno-dziecko Progmana odpada, bo Progman ma `WS_EX_NOREDIRECTIONBITMAP`, a przezroczyste okna WPF (UpdateLayeredWindow) się w nim nie rysują (sprawdzone prototypem). Widgety to zwykłe okna narzędziowe, które hak `WM_WINDOWPOSCHANGING` trzyma tuż nad pulpitem. Win+D wynosi pulpit na wierzch dopiero po animacji, więc po aktywacji pulpitu widgety podnoszą się ponownie po 0,35 s i 0,9 s. Restart Explorera: `TaskbarCreated`.
- **Widoczność:** widget uznaje się za widoczny, gdy choć jeden z 5 punktów nie jest zasłonięty (`WindowFromPoint`). Sprawdzane jest to na zdarzeniach (pierwszy plan, minimalizacja, przesunięcie okna, blokada sesji), a statystyki dodatkowo przy każdym odczycie. Gdy widget jest zasłonięty, proces czujników jest zamykany.
- **Czujniki** (`NotchPC.Sensors`, osobny proces w `.\sensors`): bez admina działają CPU %, GPU % i temperatura GPU (NVAPI), RAM i sieć. Temperatura CPU wymaga PawnIO i trybu administratora (zadanie w Harmonogramie, przycisk w ustawieniach). Tego trybu nie testowałem, bo wymaga instalacji PawnIO i okna UAC po Twojej stronie.
- **Wygląd:** widgety są ciemne i półprzezroczyste, bez prawdziwego akrylu, spójnie z notchem. Systemowy akryl DWM w Windows 11 rysuje się tylko w aktywnym oknie, a widgety nigdy nie są aktywne (**do weryfikacji**, nie testowałem).
- **Pogoda i kalendarz:** odświeżane co 30 i 15 min (tylko sieć, bez timerów interfejsu). Kalendarz odświeża wyświetlany czas raz na minutę tylko wtedy, gdy jest widoczny.
- **Okno notcha** po zwinięciu zmniejsza się do rozmiaru pigułki, a powiększa się tylko na czas rozwinięcia.
- **Poprawki po etapie 3:**
  - dwa tryby układu widgetów: **siatka** (domyślnie: przyciąganie do kratek co 16 px, margines 24 px, odstęp ≥ 12 px, bez nachodzenia; upuszczony na inny widget przesuwa się na najbliższe wolne miejsce; podczas przesuwania kropki siatki) i **swobodny**;
  - zmiana rozmiaru za prawy dolny róg; zawartość skaluje się równomiernie (mniejsza z proporcji szerokości i wysokości), a nadmiar miejsca jest wyśrodkowany;
  - przeciąganie i zmiana rozmiaru są własne (z przechwyceniem myszy), żeby siatka działała na żywo; ruch zaczyna się po 4 px, więc kliknięcia i dwuklik w tarczę timera działają dalej;
  - **widgety responsywne zamiast skalowania:** tekst ma stały rozmiar, a większy widget pokazuje więcej danych. Pogoda: siatka prognozy godzinowej albo dziennej (przełącznik w widgecie, tyle kafelków, ile się zmieści). Kalendarz: od wysokości 140 lista wydarzeń na 60 dni (przewijana kółkiem), od 330×250 siatka miesiąca z wyborem dnia. Timer: tarcza rośnie, od wysokości 140 podsumowanie dnia (sesje i minuty, zerowane o północy). Statystyki: nazwy podzespołów i wykres ostatniej minuty;
  - po Win+D widgety podnoszą się po 0,35 / 0,9 / 1,6 / 2,5 s, bo moment wyniesienia pulpitu bywa różny;
  - w pigułce tytuł i wykonawca; za długi tekst po zmianie utworu przewija się 3 razy (30 px/s, pauzy na końcach, zanikające brzegi) i staje. Pigułka z equalizerem i przewijaniem: ~2,6% jednego rdzenia.

### Etap 4: schowek, półka na pliki, zrzuty
- Historia schowka (tekst, obrazy, pliki), przypinanie, wyszukiwanie, limit, czyszczenie.
- Półka: upuszczenie pliku na notch zostawia go tam, można przeciągnąć dalej (przechowuję ścieżkę, nie kopię, chyba że zechcesz inaczej).
- Panel aplikacji: Screenshot (cały ekran lub okno, Windows.Graphics.Capture), Snip (własne zaznaczanie obszaru), Record (uruchamia ShareX), skróty do aplikacji z „Add”.

**Stan po etapie 4 (18.11.2026):**
- **Notch:** panel ma wysokość zależną od zakładki (schowek 380, półka 260, aplikacje 180 lub 254 zależnie od liczby rzędów skrótów). Pole wyszukiwania jako jedyne bierze fokus klawiatury: po kliknięciu w nie notch staje się aktywny, a po zwinięciu oddaje fokus poprzedniej aplikacji. Krótkie komunikaty („Skopiowano”, „Zrzut zapisany”) pokazują się w pigułce na 2,4 s.
- **Schowek:** nasłuch `AddClipboardFormatListener` (zdarzenia, bez odpytywania; 0 ms CPU w spoczynku). Zapis: tekst (do 1 mln znaków), obrazy (PNG do 15 MB) i listy plików. Historia jest w `%AppData%\NotchPC\clipboard`, szyfrowana DPAPI dla bieżącego użytkownika (lista + osobny plik na obraz). Domyślny limit to 100 wpisów, przypięte nie wypadają. Pomijane są treści oznaczone `ExcludeClipboardContentFromMonitorProcessing`, `Clipboard Viewer Ignore` i `CanIncludeInClipboardHistory = 0` (R13). Klik = kopiuj, przycisk lub Enter w wyszukiwarce = wklej (Ctrl+V przez `SendInput` do aplikacji, w której był użytkownik; nie działa w oknach uruchomionych jako administrator, UIPI). Ponowne skopiowanie tego samego przesuwa wpis na górę.
- **Półka:** pamięta tylko ścieżki (`settings.json`), plików nie kopiuje. Przeciągnięcie plików nad notcha rozwija go na zakładce półki. Wyjmowanie: przeciągnięcie kafelka albo „Przeciągnij wszystkie”; z półki można tylko kopiować lub tworzyć skrót (bez przenoszenia, żeby plik nie zniknął przypadkiem). Miniatury i ikony przez `IShellItemImageFactory` (tak jak w Eksploratorze), w tle. Brakujące pliki są wyszarzone.
- **Zrzuty:** GDI `BitBlt` z ekranu zamiast Windows.Graphics.Capture. Prościej, bez żółtej ramki i bez WinRT/D3D, a przy kompozycji DWM daje to samo. Ograniczenia: treści DRM wychodzą czarne, HDR nie jest mapowany (**do weryfikacji** na monitorze HDR). Przed zrzutem notch się chowa (220 ms). Zapis: `Obrazy\Screenshots\NotchPC rrrr-mm-dd gg-mm-ss.png` (folder do zmiany w ustawieniach) + kopia do schowka. Wycinek: zamrożony obraz monitora (bez notcha), zaznaczanie myszą, Esc lub prawy przycisk anuluje.
- **Nagrywanie:** `ShareX.exe -ScreenRecorder` (to samo co skrót nagrywania w ShareX: zaznaczenie obszaru, drugie wywołanie zatrzymuje). ShareX jest szukany kolejno: ścieżka z ustawień, uruchomiony proces, App Paths w rejestrze, Program Files. Nie sprawdzam, czy ShareX akurat nagrywa (nie ma do tego API).
- **Skróty:** domyślnie Notatnik, Pliki, Kalkulator, Ustawienia (+ Paint, jeśli istnieje `System32\mspaint.exe`; na tym PC go nie ma). „Dodaj” otwiera wybór pliku (.exe, .lnk, .url), krzyżyk na kafelku usuwa skrót.
- **Testy na żywo:** schowek (lista, miniatura, wyszukiwanie, Enter i przycisk wklejania do innego okna, fokus wraca), półka (miniatury, wyszarzenie, usuwanie), zrzut i wycinek (rozmiar pliku, brak notcha na zrzucie), okno ustawień. Upuszczenie pliku z Eksploratora na notcha: sprawdzone (notch rozwija się na półce, plik zostaje na miejscu). **Niesprawdzone:** wyjmowanie z półki do folderu i przycisk Nagrywaj (nie uruchamiałem nagrywania).

### Etap 5: szybkie ustawienia
- Głośność (+ wybór urządzenia wyjściowego), mikrofon, jasność (DDC/CI), sieć / Wi-Fi (R6), ewentualnie tryb Nie przeszkadzać (otwarcie ustawień; programowego przełącznika nie ma w publicznym API, **do weryfikacji**).

**Stan po etapie 5 (18.11.2026):**
- **Głośność:** suwak i wyciszanie domyślnego wyjścia (Core Audio, zdarzenia). Lista urządzeń wyjściowych pod przyciskiem z nazwą urządzenia; wybór ustawia urządzenie domyślne dla wszystkich ról. Do przełączania używam **nieudokumentowanego** interfejsu `IPolicyConfig` (Windows nie ma do tego publicznego API; tak samo robią EarTrumpet i SoundSwitch). Na tym PC przełączenie działa (sprawdzone na tym samym urządzeniu, bez słyszalnej zmiany).
- **Jasność:** DDC/CI (`dxva2`), suwak ustawia wszystkie monitory, które odpowiadają. Odczyt pierwszego. Wysyłana jest tylko ostatnia wartość, jedna na raz, w tle. Na tym PC oba monitory odpowiadają (zapis na 2 monitory: 244 ms). Gdy żaden nie odpowiada, suwak jest wyszarzony z podpowiedzią.
- **Kafelki:** Mikrofon (wyciszenie domyślnego mikrofonu), Sieć (Ethernet/Wi-Fi, internet, VPN; klik otwiera ustawienia sieci), Wi-Fi i Bluetooth (Windows.Devices.Radios; pokazują się tylko, gdy jest takie radio; na tym PC nie ma, więc **niesprawdzone**), Tryb ciemny (te same 2 wartości rejestru co aplikacja Ustawienia + `WM_SETTINGCHANGE` w tle), Nie usypiaj (`SetThreadExecutionState`, do wyłączenia lub zamknięcia NotchPC), Zablokuj (`LockWorkStation`).
- **Bez publicznego API (powiedziane wprost):** Nocne światło i Nie przeszkadzać otwierają tylko właściwą stronę Ustawień (kafelek ma strzałkę ↗). Tryb samolotowy, hotspot i tryb oszczędzania energii pominąłem z tego samego powodu.
- **Sieć bez odpytywania:** stan czytany przy otwarciu zakładki, zmiany z `NetworkInformation.NetworkStatusChanged` tylko wtedy, gdy zakładka jest otwarta. Nazwa sieci Wi-Fi wymaga zgody na lokalizację dla aplikacji klasycznych (R6), bez niej widać nazwę profilu.
- **CPU:** zwinięty notch 0 ms / 20 s; otwarta zakładka bez ruchu ~0,5% jednego rdzenia.
- **Poprawka po drodze:** powiadomienie wszystkich okien o zmianie motywu potrafi trwać sekundy (czeka na każde okno), więc idzie w tle, a nie w wątku interfejsu.

### Etap 6: powiadomienia
- Własne toasty w stylu notcha (dla wszystkich modułów).
- Historia powiadomień systemowych, jeśli wybierzesz opcję A lub B z R2.

**Stan po etapie 6 (18.11.2026):**
- **Własne powiadomienia:** pigułka rozrasta się w baner (ikona, aplikacja · czas, tytuł, treść) na 5 s (do zmiany), najechanie otwiera zakładkę powiadomień. Źródła: koniec sesji / przerwy timera, przypomnienie z kalendarza N minut przed wydarzeniem (domyślnie 10; działa, gdy widget kalendarza jest włączony; jeden timer ustawiony na najbliższe przypomnienie, bez odpytywania). Przycisk „Pokaż przykład” w ustawieniach.
- **Powiadomienia Windows (R2), sprawdzone na tym PC:** odczyt Centrum powiadomień (`UserNotificationListener.GetNotificationsAsync`) działa **bez** tożsamości pakietu (dostęp „Allowed”). Zdarzenie o nowym powiadomieniu (`NotificationChanged`) wymaga tożsamości, bez niej jest błąd `0x80070490`. Bez tożsamości lista jest czytana przy otwarciu zakładki, z tożsamością powiadomienia przychodzą na żywo (baner + lista). Dostępny jest tylko tekst i logo aplikacji; kliknąć ani odpowiedzieć się nie da (ograniczenie API). „Usuń” i „Wyczyść” usuwają też z Centrum powiadomień Windows.
- **Tożsamość zamiast certyfikatu (zmiana względem decyzji A):** nie ma Windows SDK (`makeappx`/`signtool`), a Tryb dewelopera jest włączony. Rejestruję więc pakiet „z zewnętrzną lokalizacją” bez podpisu (`PackageManager.RegisterPackageByUriAsync`, `DeveloperMode = true`): bez certyfikatu i bez UAC. NotchPC.exe ma w manifeście element `<msix>`, więc dostaje tożsamość przy każdym starcie, także z innego folderu (sprawdzone). Bez rejestracji działa normalnie. Pliki pakietu: `%LocalAppData%\Programs\NotchPC\identity`. Rejestracja, restart i wyrejestrowanie są dostępne w Ustawieniach → Powiadomienia. Wyłączenie Trybu dewelopera **do weryfikacji** (pakiet deweloperski prawdopodobnie przestanie działać).
- **Ważne odkrycie (środowisko testowe):** procesy uruchamiane z sesji Claude (aplikacja MSIX) działają w jej kontenerze, a zapisy do `%AppData%` / `%LocalAppData%` trafiają do `…\Packages\Claude_…\LocalCache`. NotchPC uruchamiany w ten sposób miał więc **osobną kopię ustawień** niż NotchPC uruchamiany normalnie. Z tożsamością NotchPC czyta już prawdziwe `%AppData%\NotchPC`. Pierwsza próba rejestracji nie wyszła właśnie przez to przekierowanie (`0x80070003`).
- **Wyciszenie:** baner nie pokazuje się, gdy `SHQueryUserNotificationState` mówi „zajęty” (pełny ekran, prezentacja, ciche godziny). Czy obejmuje to „Nie przeszkadzać” z Windows 11: **do weryfikacji**.
- **CPU:** 0 ms / 20 s w spoczynku z włączonym nasłuchem na żywo (zdarzenia Windows, bez timerów).
- **Dźwięk i poświata (6.1):** przy banerze gra krótki dźwięk syntezowany w kodzie (Dzwonek / Kropla / Szkło / bez dźwięku, głośność 5–100%, bez plików dźwiękowych i bez nowych zależności; `PlaySound` z pamięci, asynchronicznie). Seria powiadomień gra raz na 1,5 s. Wokół banera pulsuje kolorowa poświata i podświetlona krawędź (kolor akcentu Windows albo jeden z 6 kolorów); działa tylko podczas banera. Gdy Windows mówi „zajęty”, nie ma ani banera, ani dźwięku. Windows nadal gra własny dźwięk przy powiadomieniach innych aplikacji (można go wyłączyć w ustawieniach Windows).
- **Klikanie powiadomień (6.2):** Windows nie udostępnia innym aplikacjom, dokąd prowadzi cudze powiadomienie (sprawdzone: `UserNotification` ma tylko tekst, logo i AppUserModelID, bez argumentów uruchomienia). Kliknięcie wiersza (albo banera) wyciąga więc na wierzch okno aplikacji, która je wysłała: po ID okna, ID pakietu albo programie ze skrótu w menu Start, także przy aplikacjach uruchamianych przez aktualizator, jak Discord. Gdy okna nie ma, uruchamia ją jak z menu Start. Powiadomienia systemowe bez aplikacji (np. „Zabezpieczenia i konserwacja”) otwierają Centrum powiadomień Windows. Przycisk przy wierszu „Pokaż w Centrum powiadomień” otwiera `ms-actioncenter:`, gdzie kliknięcie oryginału prowadzi dokładnie na miejsce. Własne: timer otwiera zakładkę widgetów, przypomnienie z kalendarza otwiera kalendarz w przeglądarce (Google: ten dzień; Outlook i iCloud: kalendarz), a dla innych dostawców zakładkę widgetów. Powiadomienie po kliknięciu zostaje na liście. Najechanie na baner nadal otwiera listę, więc w praktyce klika się wiersz.

### Etap 7: nakładka gier
- Wykrywanie gry (proces na pierwszym planie, pełny ekran, lista gier w ustawieniach), pasek: FPS, CPU% i temp., GPU% i temp., RAM%, godzina. Skrót do pokazania i ukrycia.

**Stan po etapie 7 (18.11.2026):**
- **FPS bez PresentMon:** zamiast pobierać `PresentMon.exe` czytam te same zdarzenia grafiki Windows (ETW) bezpośrednio z kodu, bez nowych zależności. Sesja czasu rzeczywistego `NotchPC-FPS` działa **bez admina** (konto jest w „Użytkownicy dzienników wydajności”, sprawdzone). Klatka = DXGI `Present_Start` (id 42), dla DirectX 9 D3D9 `Present_Start` (id 1), a w razie braku obu DxgKrnl `PresentHistoryDetailed_Start` (id 215). Na Overwatchu DXGI 42 i DxgKrnl 184/215 dały tę samą liczbę na sekundę. Filtr id zdarzeń ogranicza sesję do ok. 340 zdarzeń/s w całym systemie. Nic nie jest wstrzykiwane do gry. Gry Vulkan/OpenGL, które nie prezentują przez DXGI, liczone są z DxgKrnl: **do weryfikacji**.
- **Wykrywanie gry:** na zmianę okna na pierwszym planie (ten sam hak co ukrywanie notcha, bez odpytywania): gra = aplikacja na cały swój monitor (dowolny monitor) albo z listy „zawsze”, z wyjątkiem listy „nigdy” (domyślnie przeglądarki, odtwarzacze, PowerPoint, pulpit zdalny).
- **Nakładka:** pasek w rogu monitora gry (do wyboru róg): FPS (zielony od 60, żółty 30–59, czerwony poniżej 30), CPU %·°C, GPU %·°C, RAM %, godzina. Nie przejmuje fokusu, przepuszcza kliknięcia i co sekundę wraca na wierzch. Czujniki i licznik FPS działają tylko wtedy, gdy nakładka jest widoczna. Temperatura CPU jak w etapie 3 (bez PawnIO i admina jej nie ma).
- **Skrót** (domyślnie Ctrl+Alt+F, do wyboru 4 kombinacje albo brak; `RegisterHotKey`): w grze z nakładką wyłącza ją dla tej gry (wpis na listę „nigdy”), w grze bez nakładki (np. w oknie) włącza ją (wpis na listę „zawsze”). Listy można edytować w ustawieniach.
- **Sprawdzone na żywo:** nakładka nad Overwatchem (pełny ekran): FPS 63–67, obciążenie i temperatura GPU, gra została na pierwszym planie. NotchPC z nakładką: ok. 8 ms CPU/s. **Skrótu nie testowałem** (gra była w toku).
- **Ograniczenie:** gry w prawdziwym exclusive fullscreen mogą przykryć każde okno (R5).

### Etap 8: pilot w telefonie
- Kestrel w LAN, kod QR z tokenem, strona na telefon: touchpad, klawiatura, muzyka, uruchamianie aplikacji, tryb gry, slajdy, wyłączenie PC z potwierdzeniem. Unieważnianie parowania.

**Stan po etapie 8 (18.11.2026):**
- **Serwer:** Kestrel w procesie NotchPC (framework ASP.NET Core 10, już zainstalowany; bez nowych NuGetów poza QRCoder z planu). Domyślnie **wyłączony**; włącza się w notchu (zakładka Telefon) albo w ustawieniach. Port 47800. Obsługuje tylko adresy z sieci domowej (prywatne IPv4, link-local, ULA IPv6, loopback); resztę odrzuca z 403.
- **Parowanie:** QR = adres + jednorazowy kod (128 bitów, ważny 10 min, po użyciu od razu nowy). Telefon wymienia kod na **własny token** (256 bitów, w localStorage telefonu); w ustawieniach zapisany jest tylko skrót SHA-256. Każde połączenie WebSocket musi najpierw podać token. Usunięcie telefonu w ustawieniach rozłącza go od razu. Po sparowaniu NotchPC pokazuje powiadomienie.
- **Strona na telefon** (HTML/CSS/JS w zasobach exe, bez bibliotek): touchpad (ruch z przyspieszeniem, stuknięcie = klik, dwa palce = przewijanie / prawy klik, przyciski i przytrzymanie do przeciągania), klawiatura (pole z różnicowaniem tekstu, więc autokorekta i pisanie gestami działają; tekst idzie jako Unicode, niezależnie od układu klawiatury PC), muzyka (tytuł, sterowanie, głośność, wyciszenie), aplikacje (tylko skróty z listy użytkownika, wskazane po numerze, więc telefon nie uruchomi dowolnego programu), gra (FPS i obciążenia aplikacji na pierwszym planie, przełącznik nakładki), slajdy (←/→, F5, Shift+F5, B, Esc), zasilanie (blokada, uśpienie, restart i wyłączenie z potwierdzeniem na telefonie i opóźnieniem 30 s do anulowania; opóźnienie do zmiany).
- **Bez HTTPS** (R9): to zwykła strona w Chrome, którą można dodać do ekranu głównego. Ruch w sieci domowej nie jest szyfrowany (ktoś w tej samej sieci Wi-Fi mógłby podsłuchać naciśnięcia klawiszy).
- **Testy:** jednostkowe (tokeny, kod jednorazowy, adresy, parsowanie i limity poleceń, ustawienia). **Na żywo sprawdził użytkownik** (18.11.2026): zapora, skan QR, parowanie i wszystkie zakładki na telefonie działają.

### Etap 9: reszta
- Panel web (WebView2), czat Twitcha, notch na pasku zadań (eksperyment, R8), zakładka słuchawek (wybór wyjścia audio + mikser aplikacji), dopracowanie motywów i konfiguracji, instalator lub skrypt publikacji.

**Stan po etapie 9 (18.11.2026):**
- **Zakładka dźwięku:** lista wyjść (wybór domyślnego przez `IPolicyConfig`, jak w etapie 5), głośność i wyciszenie urządzenia, mikser aplikacji (`IAudioSessionManager2`, bez admina): sesje tego samego programu razem (Discord, przeglądarki), suwak, wyciszenie, ikona, grające jaśniej. Odczyt raz na sekundę tylko przy otwartej zakładce (~60 ms na wątku puli). **Uwaga:** mój pierwszy IID `ISimpleAudioVolume` był błędny (Windows odpowiadał E_NOINTERFACE); poprawny (`87CE5498-68D6-44E5-9215-6DA47EF883D8`) odczytałem z `AudioSes.dll`. Ustawianie głośności i wyciszenia sprawdzone na sesji dźwięków systemowych (z przywróceniem). **Sam panel w notchu nie sprawdzony na żywo** (gra na pełnym ekranie chowała notch).
- **Panel web:** zakładka z polem adresu/wyszukiwania i kafelkami (domyślnie YouTube, Google, Tłumacz, ChatGPT, Wikipedia; dodawanie gwiazdką w panelu). Strona otwiera się w osobnym oknie z akrylem (WPF-UI) i WebView2 pod notchem. Okno chowa się po kliknięciu obok (pinezka to wyłącza) i zamyka minutę po schowaniu, żeby zwolnić pamięć. Tylko http/https. Bez faviconów (pobieranie ich zdradzałoby listę stron zewnętrznej usłudze). **Na żywo nie sprawdzony.**
- **Czat Twitcha:** widget pulpitu, anonimowo przez IRC (bez konta), emotki Twitcha z CDN, /me, usuwanie przez moderatorów. Połączenie tylko gdy karta jest widoczna. Połączenie i parsowanie sprawdzone na żywo na publicznych kanałach (104 wiadomości w 12 s). Emotki BTTV/7TV: nie (R14). **Sama karta na pulpicie nie sprawdzona na żywo.**
- **Notch na pasku zadań (R8, eksperyment):** zamiast całego notcha mała pigułka „teraz gra” na lewo od zegara (położenie `TrayNotifyWnd`), podnoszona przy każdej zmianie okna na pierwszym planie. Domyślnie wyłączona. **Nie sprawdzona na żywo.**
- **Publikacja:** `scripts/publish.ps1` (framework-dependent, 66 MB, albo `-SelfContained`), zip. Sprawdzone: opublikowany NotchPC startuje i odpowiada.
- **Motywy i konfiguracja:** bez zmian w tym etapie (motyw jest ciemny, jak w założeniach 2.4).

---

## 5. Decyzje (17.11.2026)

| Temat | Decyzja |
|---|---|
| Runtime | **.NET 10** (LTS) |
| Powiadomienia systemowe (R2) | **Sparse package**: własny certyfikat instalowany raz (UAC), zgoda w Ustawieniach Windows |
| Temp. CPU (R3) | **PawnIO + proces `NotchPC.Sensors` z Harmonogramu zadań** z najwyższymi uprawnieniami (konfiguracja jednorazowa) |
| Rozmycie (R1) | **Notch ciemny półprzezroczysty bez rozmycia**, prawdziwy akryl na widgetach, panelu web i w ustawieniach |
| Monitory | **Jeden notch na wybranym monitorze** (domyślnie główny), zmiana w ustawieniach |
| Zakładka „słuchawki” | **Przełączanie urządzenia wyjściowego + mikser głośności aplikacji** (Core Audio `IAudioSessionManager2`, bez admina) |
| Historia schowka | **Na dysku, szyfrowana DPAPI**, limit wpisów, hasła z menedżerów pomijane |
| Nagrywanie (R10) | **Bez własnego nagrywania.** Przycisk Record uruchamia ShareX (masz go w `C:\Moje\ShareX`) w trybie nagrywania. Argumenty wiersza poleceń ShareX sprawdzę w etapie 4 (**do weryfikacji**). |

### Otwarte (domyślne założenia, jeśli nie zmienisz)

- **Screeny `./ref`:** brak. Wrzuć je do `C:\Moje\NotchApp\ref`, a dopasuję sekcję 2.4 przed etapem 1.
- **Kafelek Wi-Fi:** pokazuje się tylko, gdy jest karta Wi-Fi. Na tym PC zamiast niego jest kafelek „Sieć”.
- **Zakładka „telefon”:** status pilota, kod QR do parowania, lista sparowanych urządzeń.
- **Półka na pliki:** trzyma ścieżkę do pliku (bez kopiowania). Jeśli oryginał zniknie, wpis się wyszarza.
- **Miasto do pogody:** wpisywane w ustawieniach (bez lokalizacji Windows).
