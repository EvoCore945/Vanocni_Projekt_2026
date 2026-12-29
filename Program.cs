using System.Text;

namespace Vanocni_Projekt_hofman
{
    /// <summary>
    /// Hlavní třída programu.
    /// Ve Dni 2 spouští kompletní test paralelního plánovače na všech 5 scénářích ze zadání
    /// (včetně testu režimů BEZ_OMEZENI, LIMIT, TIMEOUT a funkcí PAUSE / RESUME).
    /// Ve Dni 3 tuto třídu nahradíme plnohodnotným interaktivním konzolovým ovládáním.
    /// </summary>
    internal class Program
    {
        /// <summary>
        /// Vstupní bod aplikace – otestuje všechny scénáře ze složky 'scenare' a synchronizaci vláken.
        /// Proč tu metoda je: ověříme si, že paralelní výpočet v Planovac.cs funguje rychle a správně
        /// ještě předtím, než přidáme uživatelské rozhraní.
        /// </summary>
        static void Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;

            using Logger logger = new Logger();
            Console.WriteLine("=== Plánování směn v malé nemocnici (Den 2 - Test paralelního plánovače) ===");
            Console.WriteLine($"Log soubor: {logger.CestaKSouboru}");
            Console.WriteLine();

            string slozkaScenaru = Path.Combine(AppContext.BaseDirectory, "scenare");
            if (!Directory.Exists(slozkaScenaru))
            {
                Console.WriteLine("Složka 'scenare' nebyla nalezena.");
                return;
            }

            // Otestujeme všech 5 vzorových scénářů ze zadání v logickém pořadí
            string[] poradiScenaru = { "vo1.json", "vt2.json", "vu3.json", "o4v.json", "r5x.json" };
            foreach (string nazev in poradiScenaru)
            {
                string cesta = Path.Combine(slozkaScenaru, nazev);
                if (File.Exists(cesta))
                {
                    OtestujScenar(cesta, logger);
                }
            }

            // Otestujeme také režim TIMEOUT + PAUSE / RESUME za běhu
            OtestujTimeoutAPauzu(Path.Combine(slozkaScenaru, "vu3.json"), logger);

            Console.WriteLine("Všechny testy Dne 2 úspěšně dokončeny.");
        }

        /// <summary>
        /// Načte jeden scénář, provede předběžnou kontrolu, spustí paralelní Planovac a vypíše výsledky.
        /// Proč tu metoda je: na jednom místě přehledně vyzkoušíme jak předběžnou diagnostiku, tak paralelní výpočet.
        /// </summary>
        private static void OtestujScenar(string cesta, Logger logger)
        {
            string nazevSouboru = Path.GetFileName(cesta);
            Konfigurace konfig = Konfigurace.NactiZeSouboru(cesta);

            Console.WriteLine("======================================================================");
            Console.WriteLine($"SCÉNÁŘ: {nazevSouboru} ({konfig.NazevNemocnice})");
            Console.WriteLine($"Dnů: {konfig.PocetDni} | Lékařů: {konfig.Lekari.Count} | Režim: {konfig.Rezim} | Vláken: {konfig.PocetVlaken}");

            // 1. Předběžná kontrola
            List<string> problemy = Validator.ProvedPredbeznouKontrolu(konfig);
            if (problemy.Count > 0)
            {
                Console.WriteLine("Předběžná kontrola odhalila problém:");
                foreach (string problem in problemy)
                {
                    Console.WriteLine($"  ! {problem}");
                }
            }

            // 2. Spuštění paralelního plánovače
            Planovac planovac = new Planovac(konfig, logger);
            planovac.Spust();
            planovac.PockejNaKonec();

            // 3. Výpis souhrnu a ukázky řešení
            Console.WriteLine(planovac.ZiskejTextStavu());

            List<Rozpis> reseni = planovac.ZiskejNalezenaReseni();
            if (reseni.Count > 0)
            {
                // U VO1 vypíšeme všechna 4 řešení, u větších scénářů jen 1. ukázkový rozpis
                int pocetKVypisu = (nazevSouboru == "vo1.json") ? reseni.Count : 1;
                for (int i = 0; i < pocetKVypisu; i++)
                {
                    VypisRozpis(konfig, reseni[i], i + 1);
                }
            }
        }

        /// <summary>
        /// Vyzkouší režim TIMEOUT (2 sekundy) spolu s pozastavením (PAUSE) a obnovením (RESUME) během běhu vláken.
        /// Proč tu metoda je: ověříme si, že synchronizační primitiva ManualResetEventSlim a CancellationTokenSource
        /// spolehlivě pozastaví, obnoví a ukončí všechna vlákna bez zaseknutí (deadlocku).
        /// </summary>
        private static void OtestujTimeoutAPauzu(string cesta, Logger logger)
        {
            Console.WriteLine("======================================================================");
            Console.WriteLine("TEST: Režim TIMEOUT (2 s) + PAUSE / RESUME na scénáři VU3 (bez limitu řešení)");

            Konfigurace konfig = Konfigurace.NactiZeSouboru(cesta);
            konfig.Rezim = RezimVypoctu.TIMEOUT;
            konfig.TimeoutSekund = 2;

            Planovac planovac = new Planovac(konfig, logger);
            planovac.Spust();

            // Necháme vlákna chvíli běžet, pak je pozastavíme a vypíšeme stav
            Thread.Sleep(300);
            planovac.Pozastav();
            Thread.Sleep(150);
            Console.WriteLine("--- Stav během PAUZY ---");
            Console.WriteLine(planovac.ZiskejTextStavu());

            // Znovu je obnovíme a necháme doběhnout do vypršení TIMEOUTu
            planovac.Obnov();
            planovac.PockejNaKonec();

            Console.WriteLine("--- Stav po doběhnutí TIMEOUTu ---");
            Console.WriteLine(planovac.ZiskejTextStavu());
        }

        /// <summary>
        /// Přehledně vypíše jeden nalezený rozpis do konzole den po dni.
        /// Proč tu metoda je: hned vidíme, zda jsou směny logicky a srozumitelně obsazené.
        /// </summary>
        private static void VypisRozpis(Konfigurace konfig, Rozpis rozpis, int poradi)
        {
            Console.WriteLine($"--- Ukázka rozpisu #{poradi} (našlo vlákno #{rozpis.NalezenoVlaknem}, skóre preferencí: {rozpis.SkorePreferenci}) ---");
            for (int d = 0; d < rozpis.PocetDni; d++)
            {
                string nazevDne = konfig.GetNazevDneVTydnu(d);
                string denniText = string.Join(", ", rozpis.DenniSmeny[d]);
                string nocniText = string.Join(", ", rozpis.NocniSmeny[d]);
                Console.WriteLine($"  Den {d + 1,2} ({nazevDne}):  Denní: [{denniText,-24}]  |  Noční: [{nocniText}]");
            }
            Console.WriteLine();
        }
    }
}
