# Plánování směn v malé nemocnici – Dokumentace

## 1. Základní údaje

- **Název projektu:** Plánování směn v malé nemocnici (`Vanocni_Projekt_hofman`)
- **Typ projektu:** Školní projekt (Vánoční projekt 2026)
- **Autor:** Filip Hofman, třída C4c
- **Škola:** SPŠE Ječná
- **Kontakt:** hofman5@spsejecna.cz / zstrafer1232@centrum.cz
- **Repozitář:** https://github.com/EvoCore945/Vanocni_Projekt_2026
- **Datum vypracování:** Prosinec 2026

## 2. Požadavky na aplikaci

Aplikace slouží k vyhledávání přípustných rozpisů 12hodinových denních a nočních směn lékařů v nemocnici.

Hlavní požadavky:
- Univerzální zadání nemocnice přes JSON soubor (počet dnů, počty lékařů na denní/noční směnu ve všední den i o víkendu, atestace, dostupnost lékařů, dovolené, omezení směn a vztahy mezi lékaři).
- Skutečné fyzicky paralelní zpracování na více vláknech procesoru bez duplicitní práce a bez zasekávání.
- Volba režimu před spuštěním: `BEZ_OMEZENI` (všechna řešení), `LIMIT N` (prvních N řešení), `TIMEOUT X` (časový limit v sekundách) a počet vláken.
- Program po spuštění nezačíná sám počítat – čeká na příkazy uživatele a umožňuje ovládání i během výpočtu (`start`, `status`, `pause`, `resume`, `restart`, `stop`, `konfig`, `vysledky`, `exit`).
- Průběžné logování činnosti vláken na disk pro zpětnou kontrolu (i po případném pádu nebo restartu OS) a možnost spustit více instancí programu najednou.
- Funkce navíc: předběžná kontrola nesplnitelnosti zadání, přehled počtu směn a preferencí lékařů a export rozpisu do tisknutelného HTML a TXT.

## 3. Architektura aplikace

Projekt je rozdělený do 6 jednoduchých tříd v C#:

- `Program.cs` – vstupní bod a konzolové ovládání.
- `Modely.cs` – datové třídy (`Konfigurace`, `Lekar`, `VztahLekaru`, `PozadavekAtestace`, `Rozpis`) a načítání/ukládání JSON.
- `Validator.cs` – kontrola všech pravidel, ořezávání neplatných větví a předběžná kontrola zadání.
- `Planovac.cs` – paralelní vyhledávání rozpisů na více vláknech (`Thread`).
- `Logger.cs` – vláknově bezpečné logování do souboru.
- `Exporter.cs` – seřazení výsledků podle preferencí a export do HTML a TXT.

```mermaid
flowchart TD
    Program --> Modely
    Program --> Planovac
    Program --> Exporter
    Program --> Logger
    Planovac --> Validator
    Planovac --> Logger
    Planovac --> Modely
```

## 4. Běh aplikace a paralelismus

Po spuštění aplikace načte konfiguraci a zůstane ve stavu `Připraveno`. Po zadání `start` hlavní vlákno zkontroluje zadání, rozdělí začátek hledání (1. den) na samostatné úlohy a vloží je do vláknově bezpečné fronty `ConcurrentQueue`. Pracovní vlákna (`Thread`) si úlohy odebírají a každé prohledává svou větev pomocí backtrackingu, takže žádnou práci nedělají dvě vlákna dvakrát.

Použitá synchronizace:
- `ConcurrentQueue` – bezpečné rozdělování úloh mezi vlákna.
- `ManualResetEventSlim` – pozastavení (`pause`) a obnovení (`resume`) vláken bez zátěže CPU.
- `CancellationTokenSource` – zastavení výpočtu při `stop`, `exit`, `restart`, `LIMIT` nebo `TIMEOUT`.
- `lock` a `Interlocked` – bezpečné ukládání výsledků, zápis do logu a počítadla.

```mermaid
stateDiagram-v2
    [*] --> Pripraveno
    Pripraveno --> Bezi : start
    Bezi --> Pozastaveno : pause
    Pozastaveno --> Bezi : resume
    Bezi --> Dokonceno : konec / LIMIT / TIMEOUT / stop
    Pozastaveno --> Dokonceno : stop
    Dokonceno --> Bezi : start / restart
    Dokonceno --> [*] : exit
    Pripraveno --> [*] : exit
```

## 5. Použité technologie a závislosti

- **Jazyk a platforma:** C# / .NET 8.0 (konzolová aplikace).
- **Standardní jmenné prostory:** `System.Text`, `System.Text.Json`, `System.Collections.Concurrent`, `System.Threading`, `System.Diagnostics`.
- **Knihovny třetích stran:** žádné (0 externích NuGet balíčků).
- **Databáze, síť a externí služby:** aplikace nepoužívá databázi, síťovou komunikaci ani žádné externí služby. Vše běží lokálně se soubory.

## 6. Právní a licenční informace

Jedná se o nekomerční školní projekt vytvořený pro studijní účely (pravidla směn i jména lékařů jsou smyšlená). Projekt je vlastní prací autora a využívá pouze standardní knihovny .NET 8 od společnosti Microsoft (MIT licence).

## 7. Konfigurace, import a export dat

### Vstupní soubor (JSON)
Konfigurace nemocnice se načítá ze souboru `.json` v kódování UTF-8 (vzory jsou ve složce `scenare/`).

**Hlavní položky:**
- Povinné: `PocetDni` (>= 1), `PocetLekaruDenniVsedni`, `PocetLekaruDenniVikend`, `PocetLekaruNocniVsedni`, `PocetLekaruNocniVikend`, `Lekari` (neprázdný seznam).
- Nepovinné: `NazevNemocnice`, `PocatecniDenVTydnu` (1–7, výchozí 1 = Po), `MaxJednaSmenaDenne` (výchozí `true`), `ZakazDenniPoNocni` (výchozí `false`), `PocetVlaken` (1–64, výchozí 4), `Rezim` (`BEZ_OMEZENI`, `LIMIT`, `TIMEOUT`), `LimitReseni`, `TimeoutSekund`, `PozadavkyAtestaci`, `Vztahy`.

**Položky u lékaře (`Lekari`):**
- Povinné: `Jmeno` (unikátní).
- Nepovinné: `Atestace`, `ZakazaneDnyVTydnu` (1–7), `PovoleneVyjimkyDny`, `ZakazaneKonkretniDny`, `PouzeDenni`, `PouzeNocni`, `ZakazaneNocniKonkretniDny`, `ZakazaneDenniKonkretniDny`, `MinSmenCelkem`, `MaxSmenCelkem`, `MinDennichZaTyden`, `MinNocnichZaTyden`, `MaxDnuVSledu`, `ZakazDvouNocnichPoSobe`, `Preference` (`DENNI` / `NOCNI`).

**Atestace a vztahy:**
- `PozadavkyAtestaci`: `Atestace`, `MinimalniPocet`, `TypSmeny` (`OBE`, `DENNI`, `NOCNI`).
- `Vztahy`: `Typ` (`NESMI_SPOLU`, `MUSI_S_JEDNIM_Z`, `SPOLU_POUZE_O_VIKENDU`), `Lekar1`, `DalsiLekari`.

### Výstupní soubory (Export a logy)
Všechny výstupy obsahují v názvu čas a `PID` procesu, takže se nepřepisují ani při spuštění dvou oken najednou:
- `vystup_datum_cas_PID.html` – tisknutelný rozpis (až 5 nejlepších řešení podle preferencí) a tabulka počtu směn lékařů.
- `vystup_datum_cas_PID.txt` – textový souhrn (až 10 rozpisů).
- `log_datum_cas_PID.txt` – průběžný záznam událostí a činnosti vláken zapisovaný ihned na disk (`AutoFlush = true`).

## 8. Instalace a spuštění

Stručný návod je i v souboru `README.md`.

1. Překlad ze zdrojového kódu: `dotnet build -c Release` (výstup je v `bin/Release/net8.0/Vanocni_Projekt_hofman.exe`), případně soběstačná verze pro PC bez .NET 8:
   ```text
   dotnet publish Vanocni_Projekt_hofman.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish
   ```
2. Spuštění bez IDE: dvojklikem otevřít `Vanocni_Projekt_hofman.exe` (ve stejné složce musí být složka `scenare/`).
3. Ovládání příkazy: `konfig` (nastavení scénáře, režimu a vláken), `start`, `status`, `pause`, `resume`, `restart`, `stop`, `vysledky` (vypíše rozpis a vytvoří HTML/TXT), `exit`.

## 9. Chybové stavy a jejich řešení

- **Chybný nebo chybějící JSON:** program nespadne, vypíše chybu a zapíše ji do logu. Stačí soubor opravit a znovu načíst přes `konfig` nebo `restart`.
- **Nesplnitelné zadání (např. nedostatek lékařů v určitý den, `Min > Max`):** předběžná kontrola vypíše konkrétní problém a výpočet se hned ukončí s 0 řešeními.
- **Špatný vstup v konzoli:** program upozorní a zeptá se znovu (seznam příkazů zobrazí `napoveda`).
- **Pád nebo restart PC během výpočtu:** díky `AutoFlush = true` zůstávají záznamy činnosti vláken uložené v `log_...txt`.

## 10. Testování a ověření

Aplikace byla otestována na všech 5 vzorových scénářích ze zadání i na ovládání za běhu:

| Scénář / test | Nastavení | Výsledek | Čas |
|---|---|---|---|
| **VO1** (2 dny, 2 lékaři) | `BEZ_OMEZENI`, 2 vlákna | 4 řešení (2 + 2 na vlákno) | 0,00 s |
| **VT2** (7 dnů, 5 lékařů) | `BEZ_OMEZENI`, 4 vlákna | 4 066 278 řešení (rovnoměrně na 4 vlákna) | 0,67 s |
| **VU3** (7 dnů, 8 lékařů, atestace a vztahy) | `LIMIT 10`, 4 vlákna | 10 platných řešení | 0,00 s |
| **O4V** (28 dnů, 10 lékařů) | `LIMIT 1`, 4 vlákna | 1 platný 4týdenní rozpis | 0,00 s |
| **R5X** (7 dnů, nedostatek lidí v pátek) | `BEZ_OMEZENI`, 4 vlákna | 0 řešení, chyba odhalena předběžnou kontrolou | 0,00 s |
| **Pauza + Timeout** (VU3) | `TIMEOUT 2 s`, `pause` / `resume` | Vlákna se pozastavila, po obnovení doběhl timeout (5,65 mil. řešení) | 1,86 s |

Všechny požadavky zadání byly splněny.

## 11. Verze a známá omezení

### Přehled verzí
- **v0.1** – datové modely, logování, validátor a 5 JSON scénářů.
- **v0.2** – paralelní plánovač směn se synchronizací vláken a režimy běhu.
- **v1.0** – interaktivní ovládání, HTML/TXT export, soběstačný `.exe` a dokumentace.

### Známá omezení
- Při milionech řešení v režimu `BEZ_OMEZENI` se celkový počet počítá přesně, ale detailně v RAM se drží max. 1000 rozpisů (kvůli ochraně paměti).
- Příkaz `restart` znovu načítá nastavení ze souboru JSON na disku (přepíše případné dočasné změny udělané jen v menu `konfig`).
- V režimu `TIMEOUT` se čas měří od spuštění výpočtu včetně případného času v pauze.
