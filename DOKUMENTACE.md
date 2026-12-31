# Dokumentace projektu: Plánování směn v malé nemocnici

## 1. Základní údaje o projektu

| Položka | Hodnota |
|---|---|
| **Název projektu** | Plánování směn v malé nemocnici (`Vanocni_Projekt_hofman`) |
| **Typ projektu** | Školní projekt (Vánoční projekt 2026) |
| **Autor** | Filip Hofman |
| **Třída** | C4c |
| **Kontakt** | hofman5@spsejecna.cz / zstrafer1232@centrum.cz |
| **Repozitář** | https://github.com/EvoCore945/Vanocni_Projekt_2026 |
| **Škola** | SPŠE Ječná |
| **Datum vypracování** | 28. 12. – 31. 12. 2026 |

---

## 2. Specifikace požadavků

Cílem aplikace je sestavovat přípustné rozpisy 12hodinových denních a nočních služeb lékařů v nemocnici s využitím skutečného fyzicky paralelního výpočtu na více vláknech procesoru.

### Funkční požadavky (Functional Requirements)
- **FR1 – Univerzální konfigurace nemocnice:** Nastavení libovolného počtu dnů, počtu lékařů na denní/noční směnu (zvlášť ve všední dny a o víkendu), atestací, individuálních omezení lékařů a vztahů mezi lékaři.
- **FR2 – Režimy běhu výpočtu:** Možnost před spuštěním zvolit režim `BEZ_OMEZENI` (všechna řešení), `LIMIT N` (nejvýše N různých řešení) nebo `TIMEOUT X` (časový limit X sekund) a počet výpočetních vláken.
- **FR3 – Interaktivní ovládání za běhu:** Aplikace po spuštění nezačíná počítat sama. Po celou dobu běhu (i během výpočtu) přijímá příkazy: `start`, `status`, `pause`, `resume`, `restart`, `stop`, `konfig`, `vysledky`, `exit`.
- **FR4 – Paralelismus a synchronizace:** Rozdělení práce mezi fyzická vlákna OS bez duplicitního výpočtu a bez zablokování (deadlocku).
- **FR5 – Logování pro zpětnou analýzu:** Zápis činnosti jednotlivých vláken do log souboru s okamžitým zápisem na disk (`AutoFlush`) pro analýzu po pádu nebo restartu OS. Podpora spuštění více instancí aplikace najednou (PID v názvu souborů).
- **FR6 – Funkce navíc:** Předběžná diagnostika nesplnitelnosti zadání, hodnocení férovosti a skóre splněných preferencí lékařů a export přehledného tisknutelného rozpisu do HTML a TXT.

### Diagram případů užití (Use Case)

```mermaid
flowchart LR
    U[Uživatel] --> UC1["Načtení a úprava konfigurace (konfig)"]
    U --> UC2["Předběžná kontrola pravidel"]
    U --> UC3["Spuštění výpočtu (start)"]
    U --> UC4["Sledování stavu vláken (status)"]
    U --> UC5["Pozastavení a obnovení (pause / resume)"]
    U --> UC6["Restart se znovunačtením JSON (restart)"]
    U --> UC7["Zastavení a ukončení (stop / exit)"]
    U --> UC8["Zobrazení a export rozpisu do HTML/TXT (vysledky)"]
```

---

## 3. Architektura aplikace

Aplikace je rozdělena do šesti jednoduchých tříd podle odpovědnosti (oddělení datového modelu, validace pravidel, paralelního výpočtu, logování, exportu a uživatelského rozhraní).

### Přehled komponent
- **`Program`** – vstupní bod a hlavní interaktivní konzolová smyčka (řídí životní cyklus programu).
- **`Modely` (`Konfigurace`, `Lekar`, `VztahLekaru`, `PozadavekAtestace`, `Rozpis`, `RezimVypoctu`)** – datové objekty a serializace/deserializace JSON.
- **`Validator`** – statická třída obsahující předběžnou diagnostiku, kontrolu omezení lékařů, validaci hotové směny a ořezávání slepých větví.
- **`Planovac`** – paralelní výpočetní jádro (vzor *Producer–Consumer* přes sdílenou frontu úloh `ConcurrentQueue<Ukol>`).
- **`Logger`** – vláknově bezpečný zápis událostí do souboru s okamžitým ukládáním na disk.
- **`Exporter`** – řazení řešení podle spokojenosti, výpočet statistik směn a generování HTML/TXT výstupů.

### Diagram tříd (UML Class Diagram)

```mermaid
classDiagram
    class Program {
        -Konfigurace aktualniKonfig
        -Planovac planovac
        -Logger logger
        +Main(args)
        -ZpracujPrikaz(prikaz)
        -MenuKonfigurace()
    }

    class Konfigurace {
        +string NazevNemocnice
        +int PocetDni
        +int PocetVlaken
        +RezimVypoctu Rezim
        +List~Lekar~ Lekari
        +List~VztahLekaru~ Vztahy
        +NactiZeSouboru(cesta)$ Konfigurace
        +GetPotrebnyPocetLekaru(den, jeNocni) int
    }

    class Lekar {
        +string Jmeno
        +List~string~ Atestace
        +List~int~ ZakazaneDnyVTydnu
        +List~int~ ZakazaneKonkretniDny
        +int MinSmenCelkem
        +int MaxSmenCelkem
        +string Preference
        +MaAtestaci(nazev) bool
    }

    class Planovac {
        -ConcurrentQueue~Ukol~ frontaUkolu
        -ManualResetEventSlim pauzaZavora
        -CancellationTokenSource zruseni
        -Thread[] vlakna
        +Spust()
        +Pozastav()
        +Obnov()
        +Zastav(duvod)
        +ZiskejTextStavu() string
    }

    class Validator {
        +ProvedPredbeznouKontrolu(konfig)$ List~string~
        +MuzeLekarNaSmenu(...)$ bool
        +JeHotovaSmenaPlatna(...)$ bool
        +MaSmyslPokracovatPoDni(...)$ bool
    }

    class Logger {
        -object zamek
        -StreamWriter zapisovac
        +Zapis(zdroj, zprava)
        +Dispose()
    }

    class Exporter {
        +SeradPodleSpokojenosti(reseni)$ List~Rozpis~
        +UlozHtml(...)$ string
        +UlozTxt(...)$ string
        +OtevriVProhlizeci(cesta)$
    }

    Program --> Konfigurace
    Program --> Planovac
    Program --> Logger
    Program --> Exporter
    Konfigurace "1" *-- "*" Lekar
    Planovac --> Konfigurace
    Planovac --> Validator
    Planovac --> Logger
    Exporter --> Konfigurace
```

---

## 4. Popis běhu aplikace (Behaviorální diagramy)

### Stavový diagram výpočtu (UML State Diagram)

```mermaid
stateDiagram-v2
    [*] --> Pripraveno : Spuštění aplikace
    Pripraveno --> Bezi : Příkaz "start"
    Bezi --> Pozastaveno : Příkaz "pause" (ManualResetEventSlim.Reset)
    Pozastaveno --> Bezi : Příkaz "resume" (ManualResetEventSlim.Set)
    Bezi --> Dokonceno : Prohledány všechny úlohy / LIMIT / TIMEOUT / "stop"
    Pozastaveno --> Dokonceno : Příkaz "stop" nebo "exit"
    Dokonceno --> Bezi : Příkaz "start" nebo "restart"
    Bezi --> Bezi : Příkaz "restart" (zastavení + znovunačtení JSON + start)
    Dokonceno --> [*] : Příkaz "exit"
    Pripraveno --> [*] : Příkaz "exit"
```

### Sekvenční diagram paralelního výpočtu a řízení za běhu (UML Sequence Diagram)

```mermaid
sequenceDiagram
    participant U as Uživatel (Hlavní vlákno)
    participant P as Planovac
    participant Q as ConcurrentQueue (Úlohy)
    participant W as Pracovní vlákna (Thread 1..N)
    participant L as Logger

    U->>P: Spust()
    P->>P: PredbeznaKontrola() + PripravUkoly()
    P->>Q: Enqueue(úlohy z 1. dne)
    P->>W: Start() všech N vláken
    loop Dokud jsou úlohy ve frontě a není CancellationToken
        W->>Q: TryDequeue(out ukol)
        W->>W: ProhledejSmenu() (backtracking)
        W->>P: UlozNalezeneReseni() [lock]
        W->>L: Zapis() [lock + AutoFlush]
    end
    U->>P: Pozastav()
    P->>W: pauzaZavora.Reset() -> vlákna čekají bez vytížení CPU
    U->>P: Obnov()
    P->>W: pauzaZavora.Set() -> vlákna pokračují
    W-->>P: Všechna vlákna dokončena
    P->>L: Zapis(souhrn výpočtu)
```

### Způsob rozdělení práce a synchronizace
1. Hlavní vlákno vygeneruje všechny platné kombinace pro 1. den (resp. první směnu; pokud jich je málo, rozdělí i noční směnu 1. dne) a každou větev vloží jako samostatný `Ukol` do `ConcurrentQueue<Ukol>`.
2. Každé fyzické vlákno (`Thread`) si bere úlohy přes `TryDequeue`, takže žádnou větev nikdy nezpracují dvě vlákna dvakrát.
3. Pro pauzu slouží `ManualResetEventSlim`, pro zastavení / `LIMIT` / `TIMEOUT` slouží `CancellationTokenSource`, seznam řešení chrání `lock` a čítače používají `Interlocked`.

---

## 5. Rozhraní, protokoly a závislosti

- **Programovací jazyk a platforma:** C# / .NET 8.0 (`net8.0`, konzolová aplikace).
- **Použité standardní knihovny .NET:** `System.Text`, `System.Text.Json`, `System.Text.Json.Serialization`, `System.Collections.Concurrent`, `System.Threading`, `System.Diagnostics`.
- **Knihovny třetích stran (NuGet):** **žádné (0)**.
- **Databáze:** aplikace databázi nepoužívá; data jsou uložena v souborech (JSON, HTML, TXT, LOG).
- **Síťová komunikace:** aplikace nekomunikuje po síti a nepoužívá žádné síťové porty.
- **Externí služby a software:** aplikace nevyžaduje žádné externí služby. Pro běh ze zdrojových kódů je potřeba .NET 8 SDK; při použití samostatně publikovaného souboru (`self-contained` `.exe`) není potřeba instalovat žádný další software. Pro volitelné zobrazení exportovaného `.html` souboru slouží běžný webový prohlížeč.

---

## 6. Právní a licenční aspekty

- Jedná se o **školní projekt** vytvořený autorem (Filip Hofman, třída C4c) pro studijní a hodnoticí účely.
- Aplikace není určena pro komerční ani reálný zdravotnický provoz (pravidla směn jsou modelová).
- Zdrojový kód je vlastní prací autora a nevyužívá žádné knihovny třetích stran s omezujícími licencemi. Používá výhradně standardní knihovnu .NET 8 (Microsoft, MIT licence).
- Vzorová jména lékařů a scénáře ve složce `scenare/` jsou smyšlená a neobsahují žádné osobní údaje.

---

## 7. Konfigurace aplikace a formáty importu/exportu dat

### Import dat (vstupní JSON soubor)

Konfigurace nemocnice se načítá ze souboru `.json` (kódování UTF-8, nezáleží na velikosti písmen klíčů).

#### Globální položky (`Konfigurace`)

| Klíč | Typ | Povinný | Výchozí / Přípustné hodnoty | Význam |
|---|---|---|---|---|
| `NazevNemocnice` | `string` | ne | `"Malá nemocnice"` | Název oddělení / scénáře |
| `PocetDni` | `int` | ano | `>= 1` (výchozí `7`) | Počet plánovaných dnů |
| `PocatecniDenVTydnu` | `int` | ne | `1`–`7` (`1`=Po .. `7`=Ne) | Jakým dnem v týdnu začíná Den 1 |
| `PocetLekaruDenniVsedni` | `int` | ano | `>= 0` (výchozí `1`) | Počet lékařů na denní směně Po–Pá |
| `PocetLekaruDenniVikend` | `int` | ano | `>= 0` (výchozí `1`) | Počet lékařů na denní směně So–Ne |
| `PocetLekaruNocniVsedni` | `int` | ano | `>= 0` (výchozí `1`) | Počet lékařů na noční směně Po–Pá |
| `PocetLekaruNocniVikend` | `int` | ano | `>= 0` (výchozí `1`) | Počet lékařů na noční směně So–Ne |
| `MaxJednaSmenaDenne` | `bool` | ne | `true` / `false` (výchozí `true`) | Zákaz dvou směn téhož dne pro jednoho lékaře |
| `ZakazDenniPoNocni` | `bool` | ne | `true` / `false` (výchozí `false`) | Po noční směně nesmí další den na denní |
| `PocetVlaken` | `int` | ne | `1`–`64` (výchozí `4`) | Počet paralelních výpočetních vláken |
| `Rezim` | `string` | ne | `"BEZ_OMEZENI"`, `"LIMIT"`, `"TIMEOUT"` | Režim běhu vyhledávání |
| `LimitReseni` | `int` | ne | `>= 1` (výchozí `10`) | Počet hledaných řešení v režimu `LIMIT` |
| `TimeoutSekund` | `int` | ne | `>= 1` (výchozí `30`) | Časový limit v sekundách pro režim `TIMEOUT` |
| `PozadavkyAtestaci` | `array` | ne | `[]` | Požadavky na kvalifikace na směně |
| `Vztahy` | `array` | ne | `[]` | Vztahy mezi lékaři na jedné směně |
| `Lekari` | `array` | ano | neprázdný seznam | Seznam všech lékařů a jejich omezení |

#### Položka v `Lekari`
- **Povinné:** `Jmeno` (`string`, unikátní).
- **Nepovinné:** `Atestace` (`string[]`), `ZakazaneDnyVTydnu` (`int[]`, 1–7), `PovoleneVyjimkyDny` (`int[]`, dny od 1 rušící zákaz dne v týdnu), `ZakazaneKonkretniDny` (`int[]`, dny od 1 – dovolená/konference), `PouzeDenni` (`bool`), `PouzeNocni` (`bool`), `ZakazaneNocniKonkretniDny` (`int[]`), `ZakazaneDenniKonkretniDny` (`int[]`), `MinSmenCelkem` (`int`), `MaxSmenCelkem` (`int`, `0` = bez limitu), `MinDennichZaTyden` (`int`), `MinNocnichZaTyden` (`int`), `MaxDnuVSledu` (`int`, `0` = bez limitu), `ZakazDvouNocnichPoSobe` (`bool`), `Preference` (`""`, `"DENNI"`, `"NOCNI"`).

#### Položka v `PozadavkyAtestaci` a `Vztahy`
- `PozadavekAtestace`: `Atestace` (`string`), `MinimalniPocet` (`int`), `TypSmeny` (`"OBE"`, `"DENNI"`, `"NOCNI"`).
- `VztahLekaru`: `Typ` (`"NESMI_SPOLU"`, `"MUSI_S_JEDNIM_Z"`, `"SPOLU_POUZE_O_VIKENDU"`), `Lekar1` (`string`), `DalsiLekari` (`string[]`).

### Export dat (výstupní soubory)
- **HTML rozpis (`vystup_YYYY-MM-DD_HH-mm-ss_PID.html`, UTF-8):** obsahuje souhrn parametrů výpočtu, nejvýše 5 nejlépe hodnocených rozpisů (seřazených podle skóre preferencí), tabulku směn den po dni, tabulku počtu směn a splněných preferencí pro každého lékaře a tlačítko pro tisk.
- **TXT souhrn (`vystup_YYYY-MM-DD_HH-mm-ss_PID.txt`, UTF-8):** prostý textový výpis nejvýše 10 nejlepších rozpisů.
- **Log činnosti (`log_YYYY-MM-DD_HH-mm-ss_PID.txt`, UTF-8):** časově označené záznamy ve tvaru `[HH:mm:ss.fff] [ZDROJ] Zpráva` zapisované okamžitě na disk.

---

## 8. Instalace, spuštění a návod k použití

Stručný postup spuštění je také uveden v souboru `README.md`.

### Spuštění jako samostatná aplikace (bez IDE)
1. Ze zdrojového kódu lze program přeložit příkazem `dotnet build -c Release` (výstup v `bin\Release\net8.0\Vanocni_Projekt_hofman.exe`), případně vytvořit zcela soběstačný balíček nevyžadující instalaci .NET na cílovém PC:
   ```text
   dotnet publish Vanocni_Projekt_hofman.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish
   ```
2. Aplikaci spusťte dvojklikem na `Vanocni_Projekt_hofman.exe` (vedle `.exe` musí zůstat složka `scenare/`).

### Základní ovládání
Po spuštění program čeká na příkazy:
- `konfig` – výběr scénáře, změna režimu (`BEZ_OMEZENI` / `LIMIT` / `TIMEOUT`), počtu vláken, znovunačtení JSONu, předběžná diagnostika.
- `start` – spuštění paralelního výpočtu.
- `status` – průběžný stav, uplynulý čas, počet řešení a činnost všech vláken.
- `pause` / `resume` – pozastavení a obnovení vláken.
- `restart` – zastavení výpočtu, znovunačtení JSON souboru z disku a spuštění od začátku.
- `stop` – zastavení běžícího výpočtu.
- `vysledky` – výpis nejlepšího rozpisu + statistik směn, vygenerování HTML/TXT a volitelné otevření HTML v prohlížeči.
- `exit` – bezodkladné ukončení všech vláken a aplikace.

---

## 9. Předpokládané chybové stavy a jejich řešení

| Chybový stav | Chování aplikace | Řešení pro uživatele |
|---|---|---|
| Chybná syntaxe v JSON souboru | Aplikace nespadne, vypíše popis chyby a zapíše ji do logu. | Opravit JSON soubor (čárky, závorky) a znovu načíst přes `konfig` → `4` nebo `restart`. |
| Neexistující soubor konfigurace | Vypíše hlášku, že soubor nebyl nalezen, ponechá předchozí konfiguraci. | Zadat správnou cestu nebo vybrat číslo scénáře ze seznamu. |
| Nesplnitelné zadání (např. nedostatek lékařů v konkrétní den, `Min > Max`, chybějící atestace) | Předběžná diagnostika (`Validator.ProvedPredbeznouKontrolu`) vypíše konkrétní příčinu a výpočet se ihned ukončí s `0` řešeními. | Upravit pravidla nebo doplnit lékaře v JSON souboru. |
| Neplatný vstup v konzoli (překlep příkazu, text místo čísla) | Vypíše srozumitelné upozornění a vyzve k opakování zadání. | Zadat platný příkaz (přehled přes `napoveda`) nebo celé číslo v povoleném rozsahu. |
| Miliony řešení v režimu `BEZ_OMEZENI` | Celkový počet se počítá přesně (`long`), do paměti se ukládá max. 1000 detailních rozpisů (ochrana proti vyčerpání RAM). | Pro velká zadání použít `LIMIT N` nebo `TIMEOUT X`. |
| Neočekávaný pád nebo restart OS uprostřed výpočtu | `Logger` zapisuje každý řádek ihned na disk (`AutoFlush = true`). | Po restartu otevřít soubor `log_...txt` a analyzovat poslední činnost jednotlivých vláken. |

---

## 10. Ověření, testování a validace

Aplikace byla otestována na všech pěti vzorových scénářích ze zadání i na provozních situacích (pauza, timeout, souběžný běh více instancí, samostatný `self-contained` `.exe`).

| Test / Scénář | Nastavení | Naměřený výsledek | Čas | Stav |
|---|---|---|---|---|
| **VO1** – Jednoduché plánování | 2 dny, 2 lékaři, `BEZ_OMEZENI`, 2 vlákna | 4 různá platná řešení (2 + 2 na vlákno), úplnost ručně ověřena | 0,00 s | Splněno |
| **VT2** – Individuální dostupnost | 7 dnů, 5 lékařů, `BEZ_OMEZENI`, 4 vlákna | 4 066 278 platných řešení rovnoměrně rozdělených mezi 4 vlákna (~1 mil./vlákno) | 0,67 s | Splněno |
| **VU3** – Kvalifikace a vztahy | 7 dnů, 8 lékařů, `LIMIT 10`, 4 vlákna | 10 různých platných řešení splňujících atestaci Chirurgie i vztahy | 0,00 s | Splněno |
| **O4V** – 4 týdny, změny v čase | 28 dnů, 10 lékařů, `LIMIT 1`, 4 vlákna | 1 platný 28denní rozpis splňující dovolenou, výjimku pondělí, max 3 dny v řadě i týdenní minimum | 0,00 s | Splněno |
| **R5X** – Nedostatek personálu | 7 dnů, 6 lékařů (4 chybí v pátek), `BEZ_OMEZENI` | 0 řešení; diagnostika ihned hlásí: v pátek jsou dostupní jen 2 lékaři ze 4 potřebných | 0,00 s | Splněno |
| **PAUSE / RESUME + TIMEOUT** | Scénář VU3, `TIMEOUT 2 s`, pauza v 0,3 s | Během pauzy všechna 4 vlákna ve stavu `Pozastaveno`; po `resume` čisté ukončení při timeoutu (5,65 mil. řešení) | 1,86 s | Splněno |
| **Export HTML/TXT + PID** | Interaktivní běh `publish\Vanocni_Projekt_hofman.exe` | Vygenerován validní `.html`, `.txt` a `.txt` log s unikátním PID | < 0,1 s | Splněno |

**Zhodnocení:** Všechny funkční i provozní požadavky zadání jsou splněny.

---

## 11. Přehled verzí a známá omezení

### Historie verzí
- **v0.1 (28. 12. 2026):** Základní struktura projektu, datové modely (`Modely.cs`), vláknově bezpečný `Logger.cs`, `Validator.cs` s předběžnou diagnostikou a 5 vzorových JSON scénářů.
- **v0.2 (29. 12. 2026):** Paralelní plánovač `Planovac.cs` s frontou úloh a synchronizací vláken, podpora režimů `BEZ_OMEZENI` / `LIMIT` / `TIMEOUT`, ověření všech 5 scénářů a pauzy.
- **v1.0 (30.–31. 12. 2026):** Interaktivní konzolové ovládání (`Program.cs`), HTML a TXT export s přehledem počtu směn a preferencí (`Exporter.cs`), zjednodušení kódu, samostatný spustitelný `.exe` a kompletní dokumentace (`DOKUMENTACE.md`, `README.md`).

### Známá omezení (Known Issues)
- Při režimu `BEZ_OMEZENI` s velkým počtem řešení se do paměti pro výpis a export ukládá nejvýše `1000` detailních rozpisů (`MaxUlozenychRozpisu`), aby nedošlo k vyčerpání operační paměti; celkový počet nalezených řešení je však vždy přesný.
- Příkaz `restart` znovu načítá nastavení ze souboru JSON na disku – pokud uživatel předtím změnil režim nebo počet vláken pouze dočasně v menu `konfig` bez úpravy JSON souboru, přepíše se po restartu zpět hodnotami ze souboru.
- V režimu `TIMEOUT X` běží časovač (`CancellationTokenSource.CancelAfter`) od spuštění výpočtu včetně případného času stráveného v pauze.
