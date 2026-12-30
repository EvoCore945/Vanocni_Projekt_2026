# Plánování směn v malé nemocnici

Konzolová aplikace v C# (.NET 8) pro paralelní vyhledávání přípustných rozpisů denních a nočních směn lékařů.

## Požadavky
- .NET 8 SDK (případně už zkompilovaný `.exe` soubor)

## Spuštění
Spuštění ze zdrojového kódu přes příkazový řádek ve složce projektu:
```
dotnet run
```

Vytvoření samostatného `.exe` (pro spuštění bez IDE):
```
dotnet build -c Release
```
Výsledný program pak najdeš v `bin/Release/net8.0/Vanocni_Projekt_hofman.exe`.

## Ovládání
Po spuštění program nic nepočítá a čeká na příkazy:
- `konfig` - výběr JSON scénáře, režimu (`BEZ_OMEZENI`, `LIMIT`, `TIMEOUT`) a počtu vláken
- `start` - spustí výpočet
- `status` - zobrazí průběh a stav jednotlivých vláken
- `pause` / `resume` - pozastaví a obnoví výpočet
- `restart` - zastaví výpočet, znovu načte JSON soubor a začne od začátku
- `stop` - zastaví výpočet
- `vysledky` - vypíše nejlepší rozpis, přehled počtu směn a uloží výstup do HTML a TXT
- `exit` - ukončí všechna vlákna a zavře program

## Konfigurace a logy
- Ukázkové scénáře jsou ve složce `scenare/` (`vo1.json`, `vt2.json`, `vu3.json`, `o4v.json`, `r5x.json`).
- Průběh každého spuštění se automaticky ukládá do souboru `log_datum_cas_PID.txt`.
