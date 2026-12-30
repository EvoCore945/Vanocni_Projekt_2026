using System.Diagnostics;
using System.Text;

namespace Vanocni_Projekt_hofman
{
    /// <summary>
    /// Funkce "něco navíc" – převádí nalezené rozpisy směn do přehledného souboru pro lékaře.
    /// Umí vytvořit:
    /// 1. Tisknutelnou HTML stránku (otevře se dvojklikem v prohlížeči Chrome/Edge, bez serveru a bez internetu)
    ///    s barevným rozpisem směn a tabulkou férovosti a spokojenosti lékařů.
    /// 2. Obyčejný textový soubor (.txt) pro rychlé otevření v Poznámkovém bloku.
    /// Nepoužívá žádné externí knihovny – jen základní StringBuilder a zápis do souboru.
    /// </summary>
    public static class Exporter
    {
        /// <summary>
        /// Seřadí nalezená řešení od nejlepšího po nejhorší podle skóre preferencí (nejvyšší skóre první).
        /// Používá obyčejné srovnání List.Sort, aby byl kód maximálně srozumitelný.
        /// Proč tu metoda je: když najdeme více rozpisů, chceme lékařům jako první ukázat ten nejspokojenější.
        /// Kdyby tu nebyla: rozpis vyhovující preferencím (např. Ivan/Jana v O4V) by mohl zapadnout až na konec.
        /// </summary>
        public static List<Rozpis> SeradPodleSpokojenosti(List<Rozpis> reseni)
        {
            List<Rozpis> kopie = new List<Rozpis>(reseni);
            kopie.Sort(PorovnejRozpisy);
            return kopie;
        }

        /// <summary>
        /// Pomocná metoda pro porovnání dvou rozpisů (vyšší skóre preferencí má přednost).
        /// Proč tu metoda je: předáváme ji metodě kopie.Sort(...) místo složitých lambda výrazů.
        /// </summary>
        private static int PorovnejRozpisy(Rozpis a, Rozpis b)
        {
            return b.SkorePreferenci.CompareTo(a.SkorePreferenci);
        }

        /// <summary>
        /// Spočítá statistiku směn pro každého lékaře v jednom konkrétním rozpisu (denní, noční, celkem, splněné preference).
        /// Proč tu metoda je: díky tomu můžeme v konzoli i v HTML ukázat tabulku férovosti rozdělení směn.
        /// </summary>
        public static void SpocitejStatistikyLekaru(
            Konfigurace konfig,
            Rozpis rozpis,
            out int[] denniPocty,
            out int[] nocniPocty,
            out int[] splnenePreference)
        {
            int pocet = konfig.Lekari.Count;
            denniPocty = new int[pocet];
            nocniPocty = new int[pocet];
            splnenePreference = new int[pocet];

            for (int d = 0; d < rozpis.PocetDni; d++)
            {
                foreach (string jmeno in rozpis.DenniSmeny[d])
                {
                    int idx = konfig.NajdiIndexLekare(jmeno);
                    if (idx >= 0)
                    {
                        denniPocty[idx]++;
                        if (konfig.Lekari[idx].Preference == "DENNI")
                        {
                            splnenePreference[idx]++;
                        }
                    }
                }

                foreach (string jmeno in rozpis.NocniSmeny[d])
                {
                    int idx = konfig.NajdiIndexLekare(jmeno);
                    if (idx >= 0)
                    {
                        nocniPocty[idx]++;
                        if (konfig.Lekari[idx].Preference == "NOCNI")
                        {
                            splnenePreference[idx]++;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Uloží přehlednou a tisknutelnou HTML stránku s nejlepšími rozpisy a tabulkou férovosti.
        /// Vrací cestu k vytvořenému HTML souboru.
        /// Proč tu metoda je: výstup je okamžitě srozumitelný lékařům a dá se rovnou vytisknout na nástěnku.
        /// Kdyby tu nebyla: uživatel by měl výsledky jen jako strohý text v černé konzoli.
        /// </summary>
        public static string UlozHtml(Konfigurace konfig, List<Rozpis> reseni, long celkemNalezeno, double casSekund, int maxRozpisu = 5)
        {
            int pid = Environment.ProcessId;
            string cas = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
            string nazevSouboru = $"vystup_{cas}_PID{pid}.html";

            List<Rozpis> serazena = SeradPodleSpokojenosti(reseni);
            int pocetKZobrazeni = Math.Min(serazena.Count, maxRozpisu);

            StringBuilder html = new StringBuilder();
            html.AppendLine("<!DOCTYPE html>");
            html.AppendLine("<html lang=\"cs\">");
            html.AppendLine("<head>");
            html.AppendLine("  <meta charset=\"UTF-8\">");
            html.AppendLine($"  <title>Rozpis směn – {BezpecnyHtmlText(konfig.NazevNemocnice)}</title>");
            html.AppendLine("  <style>");
            html.AppendLine("    body { font-family: Segoe UI, Arial, sans-serif; margin: 24px; background: #f5f7fa; color: #222; }");
            html.AppendLine("    .karta { background: #fff; border-radius: 10px; padding: 20px; margin-bottom: 24px; box-shadow: 0 2px 8px rgba(0,0,0,0.08); }");
            html.AppendLine("    h1 { margin-top: 0; color: #1a4b84; }");
            html.AppendLine("    h2 { color: #2c5f9e; border-bottom: 2px solid #e3ebf5; padding-bottom: 6px; }");
            html.AppendLine("    .info { display: flex; flex-wrap: wrap; gap: 16px; margin-bottom: 12px; }");
            html.AppendLine("    .stitek { background: #eef4fc; border: 1px solid #c9ddf5; border-radius: 6px; padding: 8px 12px; font-size: 14px; }");
            html.AppendLine("    table { width: 100%; border-collapse: collapse; margin-top: 10px; font-size: 14px; }");
            html.AppendLine("    th, td { border: 1px solid #d5dde6; padding: 8px 10px; text-align: left; }");
            html.AppendLine("    th { background: #1a4b84; color: #fff; }");
            html.AppendLine("    tr.vikend { background: #fff8e6; }");
            html.AppendLine("    .denni { background: #fff9db; }");
            html.AppendLine("    .nocni { background: #e8f1fb; }");
            html.AppendLine("    .tlacitko { background: #1a4b84; color: #fff; border: none; padding: 10px 16px; border-radius: 6px; cursor: pointer; font-size: 14px; }");
            html.AppendLine("    .tlacitko:hover { background: #133863; }");
            html.AppendLine("    @media print { body { background: #fff; margin: 0; } .tlacitko { display: none; } .karta { box-shadow: none; border: 1px solid #ccc; } }");
            html.AppendLine("  </style>");
            html.AppendLine("</head>");
            html.AppendLine("<body>");

            // Hlavička s přehledem výpočtu
            html.AppendLine("  <div class=\"karta\">");
            html.AppendLine($"    <h1>Rozpis služeb – {BezpecnyHtmlText(konfig.NazevNemocnice)}</h1>");
            html.AppendLine("    <div class=\"info\">");
            html.AppendLine($"      <div class=\"stitek\"><strong>Období:</strong> {konfig.PocetDni} dnů</div>");
            html.AppendLine($"      <div class=\"stitek\"><strong>Lékařů:</strong> {konfig.Lekari.Count}</div>");
            html.AppendLine($"      <div class=\"stitek\"><strong>Režim:</strong> {konfig.Rezim}</div>");
            html.AppendLine($"      <div class=\"stitek\"><strong>Vlákna:</strong> {konfig.PocetVlaken}</div>");
            html.AppendLine($"      <div class=\"stitek\"><strong>Nalezeno řešení:</strong> {celkemNalezeno:N0}</div>");
            html.AppendLine($"      <div class=\"stitek\"><strong>Čas výpočtu:</strong> {casSekund:F2} s</div>");
            html.AppendLine("    </div>");
            html.AppendLine("    <button class=\"tlacitko\" onclick=\"window.print()\">Vytisknout rozpis</button>");
            html.AppendLine("  </div>");

            if (pocetKZobrazeni == 0)
            {
                html.AppendLine("  <div class=\"karta\"><h2>Žádný přípustný rozpis nebyl nalezen.</h2></div>");
            }

            // Vypíšeme jednotlivé nejlepší rozpisy
            for (int r = 0; r < pocetKZobrazeni; r++)
            {
                Rozpis rozpis = serazena[r];
                html.AppendLine("  <div class=\"karta\">");
                html.AppendLine($"    <h2>Rozpis #{r + 1} (našlo vlákno #{rozpis.NalezenoVlaknem}, skóre preferencí: {rozpis.SkorePreferenci})</h2>");

                // 1. Tabulka rozpisu po dnech
                html.AppendLine("    <table>");
                html.AppendLine("      <thead><tr><th>Den</th><th>Den v týdnu</th><th>Denní služba (12 h)</th><th>Noční služba (12 h)</th></tr></thead>");
                html.AppendLine("      <tbody>");

                for (int d = 0; d < rozpis.PocetDni; d++)
                {
                    string tridaRadku = konfig.JeVikend(d) ? " class=\"vikend\"" : "";
                    string nazevDne = konfig.GetNazevDneVTydnu(d);
                    string denniText = BezpecnyHtmlText(string.Join(", ", rozpis.DenniSmeny[d]));
                    string nocniText = BezpecnyHtmlText(string.Join(", ", rozpis.NocniSmeny[d]));

                    html.AppendLine($"        <tr{tridaRadku}>");
                    html.AppendLine($"          <td><strong>Den {d + 1}</strong></td>");
                    html.AppendLine($"          <td>{nazevDne}{(konfig.JeVikend(d) ? " (víkend)" : "")}</td>");
                    html.AppendLine($"          <td class=\"denni\">{denniText}</td>");
                    html.AppendLine($"          <td class=\"nocni\">{nocniText}</td>");
                    html.AppendLine("        </tr>");
                }

                html.AppendLine("      </tbody>");
                html.AppendLine("    </table>");

                // 2. Tabulka férovosti a spokojenosti pro tento rozpis
                SpocitejStatistikyLekaru(konfig, rozpis, out int[] denniPocty, out int[] nocniPocty, out int[] splnenePref);

                int minSmen = int.MaxValue;
                int maxSmen = 0;
                for (int i = 0; i < konfig.Lekari.Count; i++)
                {
                    int celkem = denniPocty[i] + nocniPocty[i];
                    if (celkem < minSmen) minSmen = celkem;
                    if (celkem > maxSmen) maxSmen = celkem;
                }

                html.AppendLine($"    <h3>Přehled férovosti a spokojenosti (rozdíl min–max: {minSmen} až {maxSmen} směn)</h3>");
                html.AppendLine("    <table>");
                html.AppendLine("      <thead><tr><th>Lékař</th><th>Atestace</th><th>Denní</th><th>Noční</th><th>Celkem</th><th>Preference</th><th>Splněno preferencí</th></tr></thead>");
                html.AppendLine("      <tbody>");

                for (int i = 0; i < konfig.Lekari.Count; i++)
                {
                    Lekar lekar = konfig.Lekari[i];
                    int celkem = denniPocty[i] + nocniPocty[i];
                    string atestaceText = lekar.Atestace.Count > 0 ? string.Join(", ", lekar.Atestace) : "—";
                    string prefText = string.IsNullOrEmpty(lekar.Preference) ? "—" : lekar.Preference;

                    html.AppendLine("        <tr>");
                    html.AppendLine($"          <td><strong>{BezpecnyHtmlText(lekar.Jmeno)}</strong></td>");
                    html.AppendLine($"          <td>{BezpecnyHtmlText(atestaceText)}</td>");
                    html.AppendLine($"          <td>{denniPocty[i]}</td>");
                    html.AppendLine($"          <td>{nocniPocty[i]}</td>");
                    html.AppendLine($"          <td><strong>{celkem}</strong></td>");
                    html.AppendLine($"          <td>{prefText}</td>");
                    html.AppendLine($"          <td>{splnenePref[i]}</td>");
                    html.AppendLine("        </tr>");
                }

                html.AppendLine("      </tbody>");
                html.AppendLine("    </table>");
                html.AppendLine("  </div>");
            }

            html.AppendLine("</body>");
            html.AppendLine("</html>");

            File.WriteAllText(nazevSouboru, html.ToString(), Encoding.UTF8);
            return Path.GetFullPath(nazevSouboru);
        }

        /// <summary>
        /// Uloží nalezené rozpisy také jako jednoduchý textový soubor (.txt) čitelný v Poznámkovém bloku.
        /// Proč tu metoda je: někdo preferuje prostý textový přehled pro rychlou kontrolu nebo přeposlání.
        /// </summary>
        public static string UlozTxt(Konfigurace konfig, List<Rozpis> reseni, long celkemNalezeno, double casSekund, int maxRozpisu = 10)
        {
            int pid = Environment.ProcessId;
            string cas = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
            string nazevSouboru = $"vystup_{cas}_PID{pid}.txt";

            List<Rozpis> serazena = SeradPodleSpokojenosti(reseni);
            int pocetKZobrazeni = Math.Min(serazena.Count, maxRozpisu);

            StringBuilder txt = new StringBuilder();
            txt.AppendLine($"ROZPIS SLUŽEB – {konfig.NazevNemocnice}");
            txt.AppendLine($"Období: {konfig.PocetDni} dnů | Lékařů: {konfig.Lekari.Count} | Režim: {konfig.Rezim}");
            txt.AppendLine($"Celkem nalezeno řešení: {celkemNalezeno:N0} | Čas výpočtu: {casSekund:F2} s");
            txt.AppendLine("======================================================================");

            for (int r = 0; r < pocetKZobrazeni; r++)
            {
                Rozpis rozpis = serazena[r];
                txt.AppendLine($"Rozpis #{r + 1} (vlákno #{rozpis.NalezenoVlaknem}, skóre preferencí: {rozpis.SkorePreferenci})");

                for (int d = 0; d < rozpis.PocetDni; d++)
                {
                    string nazevDne = konfig.GetNazevDneVTydnu(d);
                    string denniText = string.Join(", ", rozpis.DenniSmeny[d]);
                    string nocniText = string.Join(", ", rozpis.NocniSmeny[d]);
                    txt.AppendLine($"  Den {d + 1,2} ({nazevDne}): Denní: [{denniText}] | Noční: [{nocniText}]");
                }
                txt.AppendLine();
            }

            File.WriteAllText(nazevSouboru, txt.ToString(), Encoding.UTF8);
            return Path.GetFullPath(nazevSouboru);
        }

        /// <summary>
        /// Otevře vygenerovaný HTML soubor ve výchozím webovém prohlížeči (Chrome, Edge apod.).
        /// Proč tu metoda je: uživatel nemusí soubor hledat ručně ve složce, otevře se mu jedním potvrzením.
        /// </summary>
        public static void OtevriVProhlizeci(string cestaKSouboru)
        {
            try
            {
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = cestaKSouboru;
                info.UseShellExecute = true; // Říká Windows: otevři soubor ve výchozím programu (prohlížeči)
                Process.Start(info);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Nepodařilo se automaticky otevřít prohlížeč ({ex.Message}).");
                Console.WriteLine($"Soubor ale můžeš otevřít ručně dvojklikem: {cestaKSouboru}");
            }
        }

        /// <summary>
        /// Nahradí speciální znaky (&, <, >) bezpečnými HTML entitami, aby nerozbily stránku.
        /// Proč tu metoda je: je to jen pár řádků a nepotřebujeme kvůli tomu žádnou webovou knihovnu.
        /// </summary>
        private static string BezpecnyHtmlText(string text)
        {
            return text
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;");
        }
    }
}
