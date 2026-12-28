using System.Text;

namespace Vanocni_Projekt_hofman
{
    /// <summary>
    /// Hlavní třída programu.
    /// Ve Dni 1 zatím slouží k ověření načítání konfigurací, logování a předběžné diagnostiky pravidel.
    /// Ve Dni 2 a 3 sem doplníme paralelní plánovač, interaktivní ovládání a HTML export.
    /// </summary>
    internal class Program
    {
        /// <summary>
        /// Vstupní bod aplikace – při spuštění programu se jako první zavolá metoda Main.
        /// Proč tu metoda je: každý konzolový program v C# musí mít vstupní bod Main.
        /// </summary>
        static void Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;

            using Logger logger = new Logger();
            Console.WriteLine("=== Plánování směn v malé nemocnici (Den 1 - Test modelů a validátoru) ===");
            Console.WriteLine($"Log soubor: {logger.CestaKSouboru}");
            Console.WriteLine();

            string slozkaScenaru = Path.Combine(AppContext.BaseDirectory, "scenare");
            if (!Directory.Exists(slozkaScenaru))
            {
                Console.WriteLine("Složka 'scenare' nebyla nalezena.");
                return;
            }

            string[] soubory = Directory.GetFiles(slozkaScenaru, "*.json");
            Array.Sort(soubory);

            foreach (string soubor in soubory)
            {
                OtestujScenar(soubor, logger);
            }

            Console.WriteLine("Test Dne 1 úspěšně dokončen.");
        }

        /// <summary>
        /// Načte jeden JSON scénář, vypíše základní informace a spustí předběžnou kontrolu splnitelnosti.
        /// Proč tu metoda je: ověříme si, že všechny 5 vzorových souborů jsou správně napsané a validátor funguje.
        /// </summary>
        private static void OtestujScenar(string cesta, Logger logger)
        {
            string nazevSouboru = Path.GetFileName(cesta);
            Konfigurace konfig = Konfigurace.NactiZeSouboru(cesta);

            Console.WriteLine($"--- {nazevSouboru}: {konfig.NazevNemocnice} ---");
            Console.WriteLine($"    Dnů: {konfig.PocetDni}, Lékařů: {konfig.Lekari.Count}, Režim: {konfig.Rezim}, Vláken: {konfig.PocetVlaken}");

            logger.Zapis("TEST", $"Načten scénář {nazevSouboru} ({konfig.NazevNemocnice})");

            List<string> problemy = Validator.ProvedPredbeznouKontrolu(konfig);
            if (problemy.Count == 0)
            {
                Console.WriteLine("    Předběžná kontrola: OK (zadání vypadá splnitelně).");
                logger.Zapis("TEST", $"Scénář {nazevSouboru}: předběžná kontrola OK.");
            }
            else
            {
                Console.WriteLine("    Předběžná kontrola našla problémy:");
                foreach (string problem in problemy)
                {
                    Console.WriteLine($"      ! {problem}");
                    logger.Zapis("TEST", $"Scénář {nazevSouboru} - PROBLÉM: {problem}");
                }
            }
            Console.WriteLine();
        }
    }
}
