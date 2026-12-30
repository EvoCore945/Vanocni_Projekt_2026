using System.Text;

namespace Vanocni_Projekt_hofman
{
    /// <summary>
    /// Hlavní třída programu zajišťující interaktivní ovládání z konzole.
    /// Po spuštění program NIKDY nespouští výpočet automaticky – vždy čeká na pokyny uživatele.
    /// Příkazy lze zadávat i během intenzivního paralelního výpočtu, protože výpočet běží na pozadí.
    /// </summary>
    internal class Program
    {
        // Aktuálně načtená konfigurace nemocnice a cesta k jejímu JSON souboru
        private static Konfigurace aktualniKonfig = new Konfigurace();
        private static string aktualniCestaKonfigu = "";

        // Aktuální běžící nebo dokončený plánovač a společný logger
        private static Planovac? planovac = null;
        private static Logger? logger = null;

        /// <summary>
        /// Vstupní bod aplikace. Připraví konzoli, spustí logování, načte výchozí scénář
        /// a spustí hlavní interaktivní smyčku čekající na příkazy uživatele.
        /// Proč tu metoda je: bez Main program nejde spustit; smyčka zajišťuje, že uživatel může program
        /// kdykoliv ovládat (start, status, pause, resume, restart, konfig, vysledky, exit).
        /// </summary>
        static void Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.InputEncoding = Encoding.UTF8;

            logger = new Logger();

            // Ošetření Ctrl+C, aby se před zavřením okna bezpečně ukončila vlákna i log
            Console.CancelKeyPress += PriCtrlC;

            try
            {
                Console.WriteLine("=================================================================");
                Console.WriteLine("   PLÁNOVÁNÍ SMĚN V MALÉ NEMOCNICI (Paralelní řešič v C#)");
                Console.WriteLine("=================================================================");
                Console.WriteLine($"Log soubor: {logger.CestaKSouboru}");
                Console.WriteLine($"PID procesu: {Environment.ProcessId} (lze spustit více oken najednou)");
                Console.WriteLine();

                // Načteme výchozí scénář (nebo soubor předaný při spuštění), ale výpočet NEZAPÍNÁME
                NactiVychoziScenar(args);
                VypisAktualniKonfiguraci();
                VypisNapovedu();

                // Hlavní smyčka programu – běží, dokud uživatel nezadá příkaz "exit"
                bool beziProgram = true;
                while (beziProgram)
                {
                    Console.Write("\nPříkaz> ");
                    string? radek = Console.ReadLine();

                    if (radek == null)
                    {
                        // Konec vstupu (např. zavření konzole)
                        break;
                    }

                    string prikaz = radek.Trim().ToLower();
                    if (string.IsNullOrEmpty(prikaz))
                    {
                        continue;
                    }

                    beziProgram = ZpracujPrikaz(prikaz);
                }
            }
            finally
            {
                // Při jakémkoliv ukončení vždy čistě zastavíme vlákna a zavřeme log soubor
                planovac?.Zastav("Ukončení aplikace");
                logger?.Dispose();
            }
        }

        /// <summary>
        /// Ošetří stisknutí Ctrl+C v konzoli, aby se vlákna korektně ukončila.
        /// Proč tu metoda je: i při náhlém přerušení z klávesnice chceme zapsat konec do logu a zastavit vlákna.
        /// </summary>
        private static void PriCtrlC(object? sender, ConsoleCancelEventArgs e)
        {
            Console.WriteLine("\nZastavuji všechna vlákna a ukončuji program...");
            planovac?.Zastav("Ukončeno přes Ctrl+C");
            logger?.Dispose();
        }

        /// <summary>
        /// Načte výchozí JSON scénář při startu programu (hledá ve složce 'scenare' vedle .exe).
        /// Proč tu metoda je: uživatel má hned po spuštění připravený funkční scénář a nemusí hledat cestu ručně.
        /// </summary>
        private static void NactiVychoziScenar(string[] args)
        {
            // Pokud uživatel předal cestu k souboru jako parametr při spuštění
            if (args.Length > 0 && File.Exists(args[0]))
            {
                NactiKonfiguraciZeSouboru(args[0]);
                return;
            }

            // Jinak zkusíme načíst první scénář ze složky 'scenare' (nejraději vo1.json)
            string slozkaScenaru = NajdiSlozkuScenaru();
            string vychoziSoubor = Path.Combine(slozkaScenaru, "vo1.json");

            if (File.Exists(vychoziSoubor))
            {
                NactiKonfiguraciZeSouboru(vychoziSoubor);
            }
            else if (Directory.Exists(slozkaScenaru))
            {
                string[] soubory = Directory.GetFiles(slozkaScenaru, "*.json");
                if (soubory.Length > 0)
                {
                    Array.Sort(soubory);
                    NactiKonfiguraciZeSouboru(soubory[0]);
                }
            }
        }

        /// <summary>
        /// Najde složku 'scenare' buď v aktuální pracovní složce, nebo přímo vedle spuštěného .exe souboru.
        /// Proč tu metoda je: program tak najde scénáře ať ho spustíš dvojklikem, nebo z příkazového řádku odkudkoliv.
        /// </summary>
        private static string NajdiSlozkuScenaru()
        {
            string vedleExe = Path.Combine(AppContext.BaseDirectory, "scenare");
            if (Directory.Exists(vedleExe))
            {
                return vedleExe;
            }

            string vAktualniSlozce = Path.Combine(Directory.GetCurrentDirectory(), "scenare");
            return vAktualniSlozce;
        }

        /// <summary>
        /// Bezpečně načte JSON soubor do proměnné aktualniKonfig a ošetří případnou chybu v souboru.
        /// Proč tu metoda je: když se uživatel při úpravě JSONu přepíše (chybějící čárka apod.), program nespadne,
        /// ale slušně vypíše chybu a jede dál.
        /// </summary>
        private static bool NactiKonfiguraciZeSouboru(string cesta)
        {
            try
            {
                aktualniKonfig = Konfigurace.NactiZeSouboru(cesta);
                aktualniCestaKonfigu = Path.GetFullPath(cesta);
                logger?.Zapis("HLAVNI", $"Načtena konfigurace: {aktualniCestaKonfigu} ({aktualniKonfig.NazevNemocnice})");
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"CHYBA při načítání souboru '{cesta}': {ex.Message}");
                logger?.Zapis("HLAVNI", $"CHYBA načítání '{cesta}': {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Rozpozná příkaz zadaný uživatelem a zavolá odpovídající akci.
        /// Vrací false pouze u příkazu "exit" (čímž ukončí hlavní smyčku aplikace).
        /// Proč tu metoda je: odděluje zpracování jednotlivých příkazů od hlavní smyčky v Main pro přehlednost.
        /// </summary>
        private static bool ZpracujPrikaz(string prikaz)
        {
            switch (prikaz)
            {
                case "start":
                    SpustVypocet();
                    break;

                case "status":
                    ZobrazStav();
                    break;

                case "pause":
                    PozastavVypocet();
                    break;

                case "resume":
                    ObnovVypocet();
                    break;

                case "restart":
                    RestartujVypocet();
                    break;

                case "stop":
                    ZastavVypocet();
                    break;

                case "konfig":
                    MenuKonfigurace();
                    break;

                case "vysledky":
                    ZobrazAExportujVysledky();
                    break;

                case "napoveda":
                case "help":
                    VypisNapovedu();
                    break;

                case "exit":
                case "konec":
                    Console.WriteLine("Ukončuji všechna vlákna a zavírám aplikaci...");
                    planovac?.Zastav("Ukončeno příkazem exit");
                    return false;

                default:
                    Console.WriteLine($"Neznámý příkaz '{prikaz}'. Napiš 'napoveda' pro seznam příkazů.");
                    break;
            }

            return true;
        }

        /// <summary>
        /// Spustí paralelní výpočet podle aktuální konfigurace (pokud už neběží).
        /// Proč tu metoda je: realizuje příkaz "start" ze zadání.
        /// </summary>
        private static void SpustVypocet()
        {
            if (planovac != null && planovac.Bezi)
            {
                Console.WriteLine("Výpočet už právě běží! Použij 'status', 'pause', 'stop' nebo 'restart'.");
                return;
            }

            if (aktualniKonfig.Lekari.Count == 0)
            {
                Console.WriteLine("Nemáš načtenou žádnou konfiguraci s lékaři. Použij příkaz 'konfig'.");
                return;
            }

            // Rychle vypíšeme výsledek předběžné diagnostiky uživateli
            List<string> problemy = Validator.ProvedPredbeznouKontrolu(aktualniKonfig);
            if (problemy.Count > 0)
            {
                Console.WriteLine("POZOR – předběžná kontrola našla v zadání nesplnitelné podmínky:");
                foreach (string problem in problemy)
                {
                    Console.WriteLine($"  ! {problem}");
                }
            }

            planovac = new Planovac(aktualniKonfig, logger!);
            planovac.Spust();

            Console.WriteLine($"Výpočet spuštěn pro '{aktualniKonfig.NazevNemocnice}' ({aktualniKonfig.PocetVlaken} vláken, režim {aktualniKonfig.Rezim}).");
            Console.WriteLine("Během výpočtu můžeš kdykoliv psát: status, pause, resume, restart, stop, vysledky, exit.");
        }

        /// <summary>
        /// Vypíše aktuální stav běžícího nebo dokončeného výpočtu včetně přehledu všech vláken.
        /// Proč tu metoda je: realizuje příkaz "status" ze zadání.
        /// </summary>
        private static void ZobrazStav()
        {
            if (planovac == null)
            {
                Console.WriteLine("Výpočet ještě nebyl spuštěn. Napiš 'start' pro zahájení.");
                VypisAktualniKonfiguraci();
                return;
            }

            Console.WriteLine("--- AKTUÁLNÍ STAV VÝPOČTU ---");
            Console.WriteLine(planovac.ZiskejTextStavu());
        }

        /// <summary>
        /// Pozastaví všechna běžící pracovní vlákna.
        /// Proč tu metoda je: realizuje příkaz "pause" ze zadání.
        /// </summary>
        private static void PozastavVypocet()
        {
            if (planovac == null || !planovac.Bezi)
            {
                Console.WriteLine("Žádný výpočet právě neběží.");
                return;
            }

            if (planovac.Pozastaveno)
            {
                Console.WriteLine("Výpočet už je pozastavený. Pro pokračování napiš 'resume'.");
                return;
            }

            planovac.Pozastav();
            Console.WriteLine("Výpočet byl POZASTAVEN. Vlákna čekají a nezatěžují procesor. Pro pokračování napiš 'resume'.");
        }

        /// <summary>
        /// Obnoví pozastavený výpočet.
        /// Proč tu metoda je: realizuje příkaz "resume" ze zadání.
        /// </summary>
        private static void ObnovVypocet()
        {
            if (planovac == null || !planovac.Bezi)
            {
                Console.WriteLine("Žádný výpočet právě neběží.");
                return;
            }

            if (!planovac.Pozastaveno)
            {
                Console.WriteLine("Výpočet není pozastavený – normálně běží.");
                return;
            }

            planovac.Obnov();
            Console.WriteLine("Výpočet byl OBNOVEN a vlákna pokračují dál.");
        }

        /// <summary>
        /// Zastaví aktuální výpočet bez ukončení aplikace.
        /// Proč tu metoda je: uživatel může chtít přerušit dlouhý výpočet, změnit nastavení a spustit jiný.
        /// </summary>
        private static void ZastavVypocet()
        {
            if (planovac == null || !planovac.Bezi)
            {
                Console.WriteLine("Žádný výpočet právě neběží.");
                return;
            }

            planovac.Zastav("Zastaveno příkazem stop");
            Console.WriteLine("Výpočet byl čistě zastaven. Dosud nalezené výsledky si můžeš zobrazit příkazem 'vysledky'.");
        }

        /// <summary>
        /// Zastaví aktuální výpočet, znovu načte JSON soubor z disku (pro případ, že ho uživatel upravil)
        /// a spustí hledání znovu od samého začátku.
        /// Proč tu metoda je: realizuje příkaz "restart" ze zadání – super praktické, když učitel změní pravidla za běhu!
        /// </summary>
        private static void RestartujVypocet()
        {
            Console.WriteLine("Restartuji výpočet...");
            if (planovac != null && planovac.Bezi)
            {
                planovac.Zastav("Restartováno uživatelem");
            }

            // Pokud máme cestu k souboru, zkusíme ho znovu načíst (kdyby uživatel upravil pravidla v JSONu)
            if (!string.IsNullOrEmpty(aktualniCestaKonfigu) && File.Exists(aktualniCestaKonfigu))
            {
                // Zachováme případné ručně změněné parametry? Načteme čerstvý JSON ze souboru
                Console.WriteLine($"Znovu načítám soubor: {Path.GetFileName(aktualniCestaKonfigu)}");
                NactiKonfiguraciZeSouboru(aktualniCestaKonfigu);
            }

            SpustVypocet();
        }

        /// <summary>
        /// Zobrazí nejlepší nalezený rozpis + přehled férovosti přímo v konzoli,
        /// vygeneruje HTML a TXT soubor a nabídne otevření HTML stránky v prohlížeči.
        /// Proč tu metoda je: zpřístupňuje jak výsledky, tak naši nadstavbovou funkci "něco navíc" (HTML + férovost).
        /// </summary>
        private static void ZobrazAExportujVysledky()
        {
            if (planovac == null)
            {
                Console.WriteLine("Zatím nebyl spuštěn žádný výpočet.");
                return;
            }

            List<Rozpis> reseni = planovac.ZiskejNalezenaReseni();
            long celkem = planovac.ZiskejCelkovyPocetReseni();
            double cas = planovac.ZiskejCasVSekundach();

            Console.WriteLine($"Celkem nalezeno platných řešení: {celkem:N0} (čas: {cas:F2} s)");

            if (reseni.Count == 0)
            {
                Console.WriteLine("Žádný přípustný rozpis nebyl nalezen.");
                return;
            }

            // Seřadíme podle spokojenosti a vypíšeme nejlepší rozpis do konzole
            List<Rozpis> serazena = Exporter.SeradPodleSpokojenosti(reseni);
            Rozpis nejlepsi = serazena[0];

            Console.WriteLine();
            Console.WriteLine($"=== Nejlepší rozpis (skóre preferencí: {nejlepsi.SkorePreferenci}, našlo vlákno #{nejlepsi.NalezenoVlaknem}) ===");
            for (int d = 0; d < nejlepsi.PocetDni; d++)
            {
                string nazevDne = aktualniKonfig.GetNazevDneVTydnu(d);
                string denniText = string.Join(", ", nejlepsi.DenniSmeny[d]);
                string nocniText = string.Join(", ", nejlepsi.NocniSmeny[d]);
                Console.WriteLine($"  Den {d + 1,2} ({nazevDne}):  Denní: [{denniText,-24}]  |  Noční: [{nocniText}]");
            }

            // Vypíšeme i stručnou tabulku férovosti do konzole
            Exporter.SpocitejStatistikyLekaru(aktualniKonfig, nejlepsi, out int[] denniPocty, out int[] nocniPocty, out int[] splnenePref);
            Console.WriteLine();
            Console.WriteLine("--- Přehled férovosti (počet směn na lékaře) ---");
            for (int i = 0; i < aktualniKonfig.Lekari.Count; i++)
            {
                Lekar l = aktualniKonfig.Lekari[i];
                int soucet = denniPocty[i] + nocniPocty[i];
                string prefInfo = string.IsNullOrEmpty(l.Preference) ? "" : $" | preference {l.Preference} splněna: {splnenePref[i]}x";
                Console.WriteLine($"  {l.Jmeno,-12}: celkem {soucet,2} (denní: {denniPocty[i],2}, noční: {nocniPocty[i],2}){prefInfo}");
            }

            // Vygenerujeme HTML a TXT soubory
            string cestaHtml = Exporter.UlozHtml(aktualniKonfig, reseni, celkem, cas);
            string cestaTxt = Exporter.UlozTxt(aktualniKonfig, reseni, celkem, cas);
            logger?.Zapis("HLAVNI", $"Exportovány výsledky: HTML={cestaHtml}, TXT={cestaTxt}");

            Console.WriteLine();
            Console.WriteLine($"HTML rozpis pro lékaře uložen: {cestaHtml}");
            Console.WriteLine($"TXT souhrn uložen:             {cestaTxt}");

            Console.Write("Chceš HTML rozpis rovnou otevřít v prohlížeči? (a/n): ");
            string? odpoved = Console.ReadLine();
            if (odpoved != null && odpoved.Trim().ToLower() == "a")
            {
                Exporter.OtevriVProhlizeci(cestaHtml);
            }
        }

        /// <summary>
        /// Podmenu pro nastavení vstupů a parametrů výpočtu (výběr scénáře, režim, počet vláken, znovunačtení JSONu).
        /// Proč tu metoda je: zadání vyžaduje možnost konfigurovat vstupy, režim (BEZ_OMEZENI/LIMIT/TIMEOUT)
        /// i počet vláken ještě před zahájením výpočtu.
        /// </summary>
        private static void MenuKonfigurace()
        {
            if (planovac != null && planovac.Bezi)
            {
                Console.WriteLine("Konfiguraci měň, až když výpočet neběží (nejdřív zadej 'stop').");
                return;
            }

            bool vMenu = true;
            while (vMenu)
            {
                Console.WriteLine();
                VypisAktualniKonfiguraci();
                Console.WriteLine("Co chceš nastavit?");
                Console.WriteLine("  1 - Vybrat jiný JSON scénář (ze složky 'scenare' nebo vlastní cesta)");
                Console.WriteLine("  2 - Změnit režim výpočtu (BEZ_OMEZENI / LIMIT / TIMEOUT)");
                Console.WriteLine("  3 - Změnit počet vláken");
                Console.WriteLine("  4 - Znovu načíst aktuální JSON soubor z disku (po úpravě v Poznámkovém bloku)");
                Console.WriteLine("  5 - Spustit předběžnou diagnostiku pravidel");
                Console.WriteLine("  0 - Zpět do hlavního ovládání");
                Console.Write("Volba> ");

                string? volba = Console.ReadLine()?.Trim();
                switch (volba)
                {
                    case "1":
                        VyberScenarZeSlozky();
                        break;
                    case "2":
                        ZmenRezimVypoctu();
                        break;
                    case "3":
                        ZmenPocetVlaken();
                        break;
                    case "4":
                        if (!string.IsNullOrEmpty(aktualniCestaKonfigu))
                        {
                            NactiKonfiguraciZeSouboru(aktualniCestaKonfigu);
                        }
                        else
                        {
                            Console.WriteLine("Zatím není vybraný žádný soubor.");
                        }
                        break;
                    case "5":
                        List<string> problemy = Validator.ProvedPredbeznouKontrolu(aktualniKonfig);
                        if (problemy.Count == 0)
                        {
                            Console.WriteLine("Diagnostika: Vše v pořádku (zadání vypadá splnitelně).");
                        }
                        else
                        {
                            Console.WriteLine("Diagnostika odhalila problémy:");
                            foreach (string p in problemy)
                            {
                                Console.WriteLine($"  ! {p}");
                            }
                        }
                        break;
                    case "0":
                    case "":
                        vMenu = false;
                        break;
                    default:
                        Console.WriteLine("Neplatná volba, zadej číslo 0 až 5.");
                        break;
                }
            }
        }

        /// <summary>
        /// Zobrazí všechny dostupné .json soubory ve složce 'scenare' a umožní vybrat jeden z nich
        /// nebo zadat vlastní cestu k jinému JSON souboru.
        /// Proč tu metoda je: při zkoušení u učitele lze okamžitě přepínat scénáře nebo načíst nový soubor.
        /// </summary>
        private static void VyberScenarZeSlozky()
        {
            string slozka = NajdiSlozkuScenaru();
            string[] soubory = Directory.Exists(slozka) ? Directory.GetFiles(slozka, "*.json") : new string[0];
            Array.Sort(soubory);

            Console.WriteLine("\nDostupné scénáře:");
            for (int i = 0; i < soubory.Length; i++)
            {
                Console.WriteLine($"  {i + 1} - {Path.GetFileName(soubory[i])}");
            }
            Console.WriteLine("Nebo napiš celou cestu k vlastnímu .json souboru:");
            Console.Write("Výběr> ");

            string? vstup = Console.ReadLine()?.Trim();
            if (string.IsNullOrEmpty(vstup))
            {
                return;
            }

            if (int.TryParse(vstup, out int cislo) && cislo >= 1 && cislo <= soubory.Length)
            {
                NactiKonfiguraciZeSouboru(soubory[cislo - 1]);
            }
            else if (File.Exists(vstup))
            {
                NactiKonfiguraciZeSouboru(vstup);
            }
            else
            {
                Console.WriteLine("Soubor nebyl nalezen nebo neplatné číslo.");
            }
        }

        /// <summary>
        /// Umožní uživateli jednoduše přepnout režim (BEZ_OMEZENI, LIMIT N, TIMEOUT X).
        /// Proč tu metoda je: uživatel tak nemusí pokaždé upravovat JSON soubor, když chce zkusit jiný režim.
        /// </summary>
        private static void ZmenRezimVypoctu()
        {
            Console.WriteLine("Vyber režim:");
            Console.WriteLine("  1 - BEZ_OMEZENI (najde všechna řešení)");
            Console.WriteLine("  2 - LIMIT N (najde nejvýše N řešení)");
            Console.WriteLine("  3 - TIMEOUT X (hledá nejvýše X sekund)");
            Console.Write("Režim> ");

            string? volba = Console.ReadLine()?.Trim();
            if (volba == "1")
            {
                aktualniKonfig.Rezim = RezimVypoctu.BEZ_OMEZENI;
                Console.WriteLine("Nastaven režim: BEZ_OMEZENI.");
            }
            else if (volba == "2")
            {
                Console.Write("Zadej maximální počet řešení N (např. 1 nebo 10): ");
                if (int.TryParse(Console.ReadLine(), out int n) && n > 0)
                {
                    aktualniKonfig.Rezim = RezimVypoctu.LIMIT;
                    aktualniKonfig.LimitReseni = n;
                    Console.WriteLine($"Nastaven režim: LIMIT {n}.");
                }
                else
                {
                    Console.WriteLine("Neplatné číslo (musí být větší než 0).");
                }
            }
            else if (volba == "3")
            {
                Console.Write("Zadej časový limit v sekundách X (např. 5): ");
                if (int.TryParse(Console.ReadLine(), out int x) && x > 0)
                {
                    aktualniKonfig.Rezim = RezimVypoctu.TIMEOUT;
                    aktualniKonfig.TimeoutSekund = x;
                    Console.WriteLine($"Nastaven režim: TIMEOUT {x} s.");
                }
                else
                {
                    Console.WriteLine("Neplatné číslo (musí být větší než 0).");
                }
            }
            else
            {
                Console.WriteLine("Neplatná volba režimu.");
            }
        }

        /// <summary>
        /// Umožní uživateli změnit počet výpočetních vláken před spuštěním výpočtu.
        /// Proč tu metoda je: na jiném počítači (např. školním PC) může být jiný počet jader procesoru.
        /// </summary>
        private static void ZmenPocetVlaken()
        {
            Console.Write($"Zadej počet vláken (tento počítač má {Environment.ProcessorCount} logických jader): ");
            if (int.TryParse(Console.ReadLine(), out int pocet) && pocet >= 1 && pocet <= 64)
            {
                aktualniKonfig.PocetVlaken = pocet;
                Console.WriteLine($"Počet vláken nastaven na {pocet}.");
            }
            else
            {
                Console.WriteLine("Neplatný počet vláken (zadej celé číslo od 1 do 64).");
            }
        }

        /// <summary>
        /// Vypíše přehledně souhrn aktuálně načtené konfigurace.
        /// Proč tu metoda je: uživatel vždy přesně ví, pro jakou nemocnici a v jakém režimu se chystá počítat.
        /// </summary>
        private static void VypisAktualniKonfiguraci()
        {
            string doplnekRezimu = "";
            if (aktualniKonfig.Rezim == RezimVypoctu.LIMIT) doplnekRezimu = $" ({aktualniKonfig.LimitReseni} řešení)";
            if (aktualniKonfig.Rezim == RezimVypoctu.TIMEOUT) doplnekRezimu = $" ({aktualniKonfig.TimeoutSekund} s)";

            Console.WriteLine("--- AKTUÁLNÍ KONFIGURACE ---");
            Console.WriteLine($"  Nemocnice: {aktualniKonfig.NazevNemocnice}");
            Console.WriteLine($"  Soubor:    {(string.IsNullOrEmpty(aktualniCestaKonfigu) ? "(není)" : Path.GetFileName(aktualniCestaKonfigu))}");
            Console.WriteLine($"  Období:    {aktualniKonfig.PocetDni} dnů | Lékařů: {aktualniKonfig.Lekari.Count}");
            Console.WriteLine($"  Režim:     {aktualniKonfig.Rezim}{doplnekRezimu} | Vláken: {aktualniKonfig.PocetVlaken}");
        }

        /// <summary>
        /// Vypíše seznam všech dostupných příkazů, které může uživatel psát do konzole.
        /// Proč tu metoda je: uživatel si nemusí pamatovat názvy příkazů zpaměti.
        /// </summary>
        private static void VypisNapovedu()
        {
            Console.WriteLine();
            Console.WriteLine("Dostupné příkazy:");
            Console.WriteLine("  start    - spustí paralelní výpočet podle aktuální konfigurace");
            Console.WriteLine("  status   - zobrazí aktuální průběh a činnost všech vláken");
            Console.WriteLine("  pause    - pozastaví všechna výpočetní vlákna");
            Console.WriteLine("  resume   - obnoví pozastavený výpočet");
            Console.WriteLine("  restart  - zastaví výpočet, znovu načte JSON soubor a začne od začátku");
            Console.WriteLine("  stop     - zastaví běžící výpočet (bez zavření programu)");
            Console.WriteLine("  konfig   - změna scénáře, režimu (BEZ_OMEZENI/LIMIT/TIMEOUT) nebo počtu vláken");
            Console.WriteLine("  vysledky - vypíše nejlepší rozpis, férovost a uloží HTML/TXT výstup");
            Console.WriteLine("  napoveda - znovu zobrazí tento seznam příkazů");
            Console.WriteLine("  exit     - okamžitě ukončí všechna vlákna i celý program");
        }
    }
}
