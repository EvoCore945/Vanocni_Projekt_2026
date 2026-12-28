using System.Text;

namespace Vanocni_Projekt_hofman
{
    /// <summary>
    /// Jednoduchý a vláknově bezpečný (thread-safe) zapisovač událostí do souboru.
    /// Umožňuje zpětně zjistit, co přesně dělala jednotlivá vlákna, i kdyby se uprostřed výpočtu restartoval počítač.
    /// </summary>
    public class Logger : IDisposable
    {
        // Zámek (synchronizační primitivum), aby do souboru nemohla zapisovat dvě vlákna v tentýž okamžik
        private readonly object zamek = new object();

        // Proud pro zápis textu do souboru na disku
        private readonly StreamWriter zapisovac;

        // Cesta k aktuálnímu log souboru (uživatel ji vidí po spuštění programu)
        public string CestaKSouboru { get; }

        /// <summary>
        /// Konstruktor vytvoří nový unikátní log soubor.
        /// Proč obsahuje datum, čas i číslo procesu (PID): díky tomu lze spustit dva programy najednou
        /// a oba budou mít svůj vlastní log soubor, takže se navzájem nezablokují.
        /// </summary>
        public Logger(string slozka = ".")
        {
            int pid = Environment.ProcessId;
            string casovaZnacka = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
            string nazevSouboru = $"log_{casovaZnacka}_PID{pid}.txt";

            CestaKSouboru = Path.Combine(slozka, nazevSouboru);

            // FileShare.Read dovolí log soubor číst např. v Poznámkovém bloku i za běhu aplikace
            FileStream proud = new FileStream(CestaKSouboru, FileMode.Create, FileAccess.Write, FileShare.Read);
            zapisovac = new StreamWriter(proud, Encoding.UTF8);

            // AutoFlush = true zajistí, že se každý řádek ihned zapíše na disk (nezůstane v paměti RAM).
            // Kdyby vypadl proud nebo se restartoval Windows, všechny dosavadní záznamy zůstanou uložené.
            zapisovac.AutoFlush = true;

            Zapis("SYSTEM", $"Logování spuštěno. PID procesu: {pid}");
        }

        /// <summary>
        /// Zapíše jeden řádek do logu s přesným časem a označením zdroje (např. "Vlakno-1" nebo "HLAVNI").
        /// Proč tu metoda je: všechna vlákna volají tuto jednu metodu, která hlídá pořádek pomocí lock.
        /// Kdyby tam nebyl lock: texty od dvou vláken by se mohly promíchat nebo by program spadl s chybou.
        /// </summary>
        public void Zapis(string zdroj, string zprava)
        {
            string cas = DateTime.Now.ToString("HH:mm:ss.fff");
            string radek = $"[{cas}] [{zdroj}] {zprava}";

            lock (zamek)
            {
                zapisovac.WriteLine(radek);
            }
        }

        /// <summary>
        /// Bezpečně uzavře log soubor při ukončení aplikace.
        /// Proč tu metoda je: uvolní soubor v operačním systému, aby v něm nezůstala žádná nezapsaná data.
        /// </summary>
        public void Dispose()
        {
            lock (zamek)
            {
                zapisovac.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] [SYSTEM] Logování ukončeno.");
                zapisovac.Dispose();
            }
        }
    }
}
