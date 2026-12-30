using System.Collections.Concurrent;
using System.Diagnostics;

namespace Vanocni_Projekt_hofman
{
    /// <summary>
    /// Jeden samostatný úkol ve frontě pro pracovní vlákno.
    /// Obsahuje počáteční část rozpisu (např. obsazený první den), ze které pak vlákno samo počítá zbytek.
    /// Díky rozdělení na různé začátky nedělají dvě vlákna nikdy stejnou práci.
    /// </summary>
    public class Ukol
    {
        public int CisloUkolu { get; set; }
        public int PocatecniDen { get; set; }
        public bool PocatecniJeNocni { get; set; }
        public bool[,] Denni { get; set; }
        public bool[,] Nocni { get; set; }
        public int[] PocetSmenLekare { get; set; }

        /// <summary>
        /// Konstruktor vytvoří nový úkol s vlastní kopií tabulek rozpisu.
        /// Proč kopírujeme pole: každé vlákno musí mít vlastní data, aby si je s jiným vláknem nepřepisovalo.
        /// </summary>
        public Ukol(int cisloUkolu, int pocatecniDen, bool pocatecniJeNocni, bool[,] denni, bool[,] nocni, int[] pocetSmenLekare)
        {
            CisloUkolu = cisloUkolu;
            PocatecniDen = pocatecniDen;
            PocatecniJeNocni = pocatecniJeNocni;
            Denni = (bool[,])denni.Clone();
            Nocni = (bool[,])nocni.Clone();
            PocetSmenLekare = (int[])pocetSmenLekare.Clone();
        }
    }

    /// <summary>
    /// Uchovává živé informace o činnosti jednoho pracovního vlákna pro příkaz "status".
    /// </summary>
    public class StavVlakna
    {
        public int CisloVlakna { get; set; }
        public string Stav { get; set; } = "Připraveno";
        public int ZpracovaneUkoly { get; set; }
        public long ProzkoumaneVetve { get; set; }
        public int NalezenaReseni { get; set; }
    }

    /// <summary>
    /// Hlavní paralelní výpočetní jádro aplikace.
    /// Využívá skutečná fyzická vlákna OS (Thread) a standardní synchronizační primitiva:
    /// - ConcurrentQueue: bezpečná fronta úloh bez duplicitní práce
    /// - ManualResetEventSlim: závora pro PAUSE / RESUME bez vytěžování procesoru
    /// - CancellationTokenSource: čisté ukončení při STOP, EXIT, LIMIT nebo TIMEOUT
    /// - lock: ochrana seznamu nalezených řešení
    /// - Interlocked: rychlé bezpečné počítání napříč vlákny
    /// </summary>
    public class Planovac
    {
        // Maximální počet detailních rozpisů držených v RAM (celkový počet se ale vždy počítá přesně!)
        private const int MaxUlozenychRozpisu = 1000;

        private readonly Konfigurace konfig;
        private readonly Logger logger;

        // Synchronizační primitiva
        private readonly ConcurrentQueue<Ukol> frontaUkolu = new ConcurrentQueue<Ukol>();
        private readonly ManualResetEventSlim pauzaZavora = new ManualResetEventSlim(true); // true = otevřeno (běží)
        private readonly object zamekReseni = new object();
        private CancellationTokenSource? zruseni;

        // Pole pracovních vláken a jejich živých stavů
        private Thread[] vlakna = new Thread[0];
        private StavVlakna[] stavyVlaken = new StavVlakna[0];

        // Výsledky a statistiky výpočtu
        private readonly List<Rozpis> nalezenaReseni = new List<Rozpis>();
        private long celkemNalezenoReseni = 0;
        private long celkemProzkoumanoVetvi = 0;
        private int celkemUkolu = 0;
        private long dokoncenoUkolu = 0;
        private readonly Stopwatch stopky = new Stopwatch();

        // Aktuální stav plánovače
        public bool Bezi { get; private set; } = false;
        public bool Pozastaveno { get; private set; } = false;
        public bool Dokonceno { get; private set; } = false;
        public string DuvodUkonceni { get; private set; } = "Zatím nespuštěno";

        /// <summary>
        /// Konstruktor připraví plánovač pro konkrétní konfiguraci nemocnice a logger.
        /// Proč tu metoda je: samotný konstruktor výpočet NESPUSŤÍ (zadání říká čekat na pokyn uživatele).
        /// </summary>
        public Planovac(Konfigurace konfigurace, Logger log)
        {
            konfig = konfigurace;
            logger = log;
        }

        /// <summary>
        /// Spustí paralelní vyhledávání rozpisů na pozadí ve vlastních vláknech OS.
        /// Proč tu metoda je: rozseká začátek hledání do fronty úloh, nastaví případný timeout
        /// a nastartuje zvolený počet fyzických vláken.
        /// Kdyby tu nebyla: program by neuměl výpočet vůbec spustit.
        /// </summary>
        public void Spust()
        {
            if (Bezi)
            {
                return;
            }

            // Vyčistíme stav z případného předchozího běhu
            nalezenaReseni.Clear();
            celkemNalezenoReseni = 0;
            celkemProzkoumanoVetvi = 0;
            celkemUkolu = 0;
            dokoncenoUkolu = 0;
            while (frontaUkolu.TryDequeue(out _)) { }

            zruseni?.Dispose();
            zruseni = new CancellationTokenSource();
            pauzaZavora.Set(); // Otevřeme závoru (nejsme v pauze)

            Bezi = true;
            Pozastaveno = false;
            Dokonceno = false;
            DuvodUkonceni = "Probíhá výpočet";
            stopky.Restart();

            logger.Zapis("PLANOVAC", $"Spouštím výpočet pro '{konfig.NazevNemocnice}' | Režim: {konfig.Rezim} | Vláken: {konfig.PocetVlaken}");

            // 0. Rychlá předběžná kontrola – pokud zadání už na pohled nejde splnit (např. R5X v pátek),
            // ukončíme výpočet okamžitě a neztrácíme čas prohledáváním milionů slepých větví.
            List<string> problemy = Validator.ProvedPredbeznouKontrolu(konfig);
            if (problemy.Count > 0)
            {
                Bezi = false;
                Dokonceno = true;
                stopky.Stop();
                DuvodUkonceni = $"Nelze sestavit (předběžná kontrola: {problemy[0]})";
                logger.Zapis("PLANOVAC", DuvodUkonceni);
                return;
            }

            // Pokud je nastaven režim TIMEOUT, naplánujeme automatické zrušení po X sekundách
            if (konfig.Rezim == RezimVypoctu.TIMEOUT && konfig.TimeoutSekund > 0)
            {
                zruseni.CancelAfter(TimeSpan.FromSeconds(konfig.TimeoutSekund));
                logger.Zapis("PLANOVAC", $"Nastaven časový limit (TIMEOUT): {konfig.TimeoutSekund} s.");
            }

            // 1. Připravíme počáteční úlohy do fronty (rozdělení stromu možností)
            PripravUkoly();

            if (celkemUkolu == 0)
            {
                // Žádná platná kombinace už na 1. dni -> končíme hned
                Bezi = false;
                Dokonceno = true;
                stopky.Stop();
                DuvodUkonceni = "Dokončeno (už 1. den nemá platné obsazení)";
                logger.Zapis("PLANOVAC", DuvodUkonceni);
                return;
            }

            // 2. Vytvoříme a spustíme fyzická vlákna OS
            int pocetVlaken = Math.Max(1, konfig.PocetVlaken);
            vlakna = new Thread[pocetVlaken];
            stavyVlaken = new StavVlakna[pocetVlaken];

            for (int i = 0; i < pocetVlaken; i++)
            {
                int cisloVlakna = i + 1;
                stavyVlaken[i] = new StavVlakna { CisloVlakna = cisloVlakna, Stav = "Startuje" };

                int index = i;
                vlakna[i] = new Thread(SpustPracovniVlakno);
                vlakna[i].Name = $"Vlakno-{cisloVlakna}";
                vlakna[i].IsBackground = true; // Při ukončení aplikace nezablokuje zavření procesu
                vlakna[i].Start(index);
            }

            // 3. Spustíme malé dohledové vlákno, které po skončení všech pracovních vláken uzavře statistiky
            Thread hlidac = new Thread(CekejNaDokonceniVlaken);
            hlidac.IsBackground = true;
            hlidac.Start();
        }

        /// <summary>
        /// Pozastaví všechna pracovní vlákna zavřením závory (ManualResetEventSlim.Reset).
        /// Proč tu metoda je: plní požadavek zadání na pozastavení výpočtu (PAUSE).
        /// Kdyby tu nebyla: výpočet by nešlo za běhu přerušit a pak znovu obnovit.
        /// </summary>
        public void Pozastav()
        {
            if (!Bezi || Pozastaveno)
            {
                return;
            }

            Pozastaveno = true;
            pauzaZavora.Reset(); // Zavře závoru -> vlákna se zastaví na Wait() a nežerou CPU
            stopky.Stop();
            logger.Zapis("PLANOVAC", "Výpočet POZASTAVEN uživatelem (PAUSE).");
        }

        /// <summary>
        /// Obnoví pozastavený výpočet otevřením závory (ManualResetEventSlim.Set).
        /// Proč tu metoda je: plní požadavek zadání na obnovení výpočtu (RESUME).
        /// </summary>
        public void Obnov()
        {
            if (!Bezi || !Pozastaveno)
            {
                return;
            }

            Pozastaveno = false;
            stopky.Start();
            pauzaZavora.Set(); // Otevře závoru -> všechna vlákna se okamžitě probudí a pokračují
            logger.Zapis("PLANOVAC", "Výpočet OBNOVEN uživatelem (RESUME).");
        }

        /// <summary>
        /// Okamžitě a bezpečně ukončí běžící výpočet (včetně případně pozastavených vláken).
        /// Proč tu metoda je: používá se při STOP, RESTART i EXIT.
        /// Kdyby tu nebyla: vlákna na pozadí by běžela dál i po ukončení nebo restartu.
        /// </summary>
        public void Zastav(string duvod = "Zastaveno uživatelem")
        {
            if (!Bezi && zruseni == null)
            {
                return;
            }

            DuvodUkonceni = duvod;
            logger.Zapis("PLANOVAC", $"Zastavuji výpočet: {duvod}");

            // Nejprve pošleme signál ke zrušení a otevřeme případnou pauzu, aby se vlákna odblokovala
            zruseni?.Cancel();
            pauzaZavora.Set();

            // Počkáme, až se všechna pracovní vlákna čistě ukončí
            foreach (Thread vlakno in vlakna)
            {
                if (vlakno != null && vlakno.IsAlive)
                {
                    vlakno.Join(2000);
                }
            }

            Bezi = false;
            Pozastaveno = false;
            Dokonceno = true;
            stopky.Stop();
        }

        /// <summary>
        /// Počká, až přirozeně doběhne celý výpočet (hodí se pro testy nebo čekání na výsledek).
        /// Proč tu metoda je: v testech chceme počkat na výsledek dřív, než ho vypíšeme.
        /// </summary>
        public void PockejNaKonec()
        {
            foreach (Thread vlakno in vlakna)
            {
                if (vlakno != null && vlakno.IsAlive)
                {
                    vlakno.Join();
                }
            }

            // Počkáme krátce, než dohledové vlákno přepne příznak Dokonceno = true
            while (Bezi)
            {
                Thread.Sleep(10);
            }
        }

        /// <summary>
        /// Vrátí bezpečnou kopii dosud nalezených detailních rozpisů (chráněno zámkem lock).
        /// Proč tu metoda je: hlavní vlákno může chtít zobrazit výsledky i ve chvíli, kdy pracovní vlákna ještě zapisují.
        /// </summary>
        public List<Rozpis> ZiskejNalezenaReseni()
        {
            lock (zamekReseni)
            {
                return new List<Rozpis>(nalezenaReseni);
            }
        }

        /// <summary>
        /// Vrátí aktuální statistiky a stav všech vláken jako přehledný text (pro příkaz "status").
        /// Proč tu metoda je: uživatel musí kdykoliv za běhu vidět průběh výpočtu a co dělají jednotlivá vlákna.
        /// </summary>
        public string ZiskejTextStavu()
        {
            string stavText = Bezi ? (Pozastaveno ? "POZASTAVENO" : "BĚŽÍ") : (Dokonceno ? "DOKONČENO" : "PŘIPRAVENO");
            long reseni = Interlocked.Read(ref celkemNalezenoReseni);
            long vetve = Interlocked.Read(ref celkemProzkoumanoVetvi);
            long hotovoUkolu = Interlocked.Read(ref dokoncenoUkolu);

            string vystup =
                $"Stav: {stavText} ({DuvodUkonceni})\n" +
                $"Čas výpočtu: {stopky.Elapsed.TotalSeconds:F2} s\n" +
                $"Dokončené úlohy z fronty: {hotovoUkolu} / {celkemUkolu}\n" +
                $"Prozkoumané kroky/větve: {vetve:N0}\n" +
                $"Nalezená platná řešení: {reseni:N0} (uloženo detailně: {ZiskejNalezenaReseni().Count})\n" +
                $"--- Činnost jednotlivých vláken ---\n";

            foreach (StavVlakna sv in stavyVlaken)
            {
                vystup += $"  Vlákno #{sv.CisloVlakna}: {sv.Stav} | úloh: {sv.ZpracovaneUkoly} | větví: {sv.ProzkoumaneVetve:N0} | řešení: {sv.NalezenaReseni}\n";
            }

            return vystup;
        }

        /// <summary>
        /// Vrátí celkový počet nalezených řešení (bezpečně přečtený přes Interlocked).
        /// Proč tu metoda je: umožňuje rychle zjistit počet výsledků i bez kopírování celého seznamu.
        /// </summary>
        public long ZiskejCelkovyPocetReseni()
        {
            return Interlocked.Read(ref celkemNalezenoReseni);
        }

        /// <summary>
        /// Vrátí uplynulý čas výpočtu v sekundách.
        /// Proč tu metoda je: hodí se pro výpis rychlosti a do HTML exportu.
        /// </summary>
        public double ZiskejCasVSekundach()
        {
            return stopky.Elapsed.TotalSeconds;
        }

        /// <summary>
        /// Připraví počáteční nezávislé úlohy do sdílené fronty (ConcurrentQueue).
        /// Rozdělí 1. den (nejprve denní směnu, a pokud je úloh málo, tak i noční směnu 1. dne)
        /// na různé začátky rozpisu. Každý začátek tvoří jeden samostatný Ukol.
        /// Proč tu metoda je: toto je klíč k tomu, aby více vláken pracovalo současně a NIKDY nedělalo stejnou práci dvakrát.
        /// </summary>
        private void PripravUkoly()
        {
            bool[,] prazdneDenni = new bool[konfig.PocetDni, konfig.Lekari.Count];
            bool[,] prazdneNocni = new bool[konfig.PocetDni, konfig.Lekari.Count];
            int[] prazdnePocty = new int[konfig.Lekari.Count];

            // Najdeme všechny platné kombinace pro 1. směnu (Den 0, denní směna)
            List<List<int>> kombinaceDenni = new List<List<int>>();
            VygenerujKombinaceSmeny(0, false, prazdneDenni, prazdneNocni, prazdnePocty, 0, new List<int>(), kombinaceDenni);

            // Pokud je kombinací z 1. směny málo (méně než 4x počet vláken), rozdělíme ještě o 1 směnu hlouběji (Den 0, noční)
            bool rozdelitINocni = kombinaceDenni.Count < konfig.PocetVlaken * 4;
            int cisloUkolu = 1;

            foreach (List<int> skupinaDenni in kombinaceDenni)
            {
                bool[,] denniKopie = (bool[,])prazdneDenni.Clone();
                bool[,] nocniKopie = (bool[,])prazdneNocni.Clone();
                int[] poctyKopie = (int[])prazdnePocty.Clone();

                foreach (int lekarIdx in skupinaDenni)
                {
                    denniKopie[0, lekarIdx] = true;
                    poctyKopie[lekarIdx]++;
                }

                if (!rozdelitINocni)
                {
                    // Vlákno bude pokračovat od noční směny 1. dne (Den 0, noc)
                    frontaUkolu.Enqueue(new Ukol(cisloUkolu++, 0, true, denniKopie, nocniKopie, poctyKopie));
                }
                else
                {
                    // Vygenerujeme i všechny platné noční směny pro 1. den
                    List<List<int>> kombinaceNocni = new List<List<int>>();
                    VygenerujKombinaceSmeny(0, true, denniKopie, nocniKopie, poctyKopie, 0, new List<int>(), kombinaceNocni);

                    foreach (List<int> skupinaNocni in kombinaceNocni)
                    {
                        bool[,] denni2 = (bool[,])denniKopie.Clone();
                        bool[,] nocni2 = (bool[,])nocniKopie.Clone();
                        int[] pocty2 = (int[])poctyKopie.Clone();

                        foreach (int lekarIdx in skupinaNocni)
                        {
                            nocni2[0, lekarIdx] = true;
                            pocty2[lekarIdx]++;
                        }

                        // Zkontrolujeme, zda má smysl pokračovat po 1. dni
                        if (Validator.MaSmyslPokracovatPoDni(konfig, 0, denni2, nocni2, pocty2))
                        {
                            // Vlákno bude pokračovat od 2. dne (Den 1, denní směna)
                            frontaUkolu.Enqueue(new Ukol(cisloUkolu++, 1, false, denni2, nocni2, pocty2));
                        }
                    }
                }
            }

            celkemUkolu = frontaUkolu.Count;
            logger.Zapis("PLANOVAC", $"Připraveno {celkemUkolu} nezávislých úloh do fronty pro vlákna.");
        }

        /// <summary>
        /// Pomocná rekurzivní metoda, která najde všechny platné skupinky lékařů pro jednu konkrétní směnu.
        /// Parametr startIndex zaručuje, že se neopakují stejné dvojice v jiném pořadí (např. Adam+Barbora a Barbora+Adam).
        /// Proč tu metoda je: používá ji PripravUkoly k vytvoření prvních nezávislých větví pro frontu.
        /// </summary>
        private void VygenerujKombinaceSmeny(
            int indexDne,
            bool jeNocni,
            bool[,] denni,
            bool[,] nocni,
            int[] pocetSmen,
            int startIndex,
            List<int> aktualniSkupina,
            List<List<int>> vysledek)
        {
            int potrebnyPocet = konfig.GetPotrebnyPocetLekaru(indexDne, jeNocni);

            if (aktualniSkupina.Count == potrebnyPocet)
            {
                if (Validator.JeHotovaSmenaPlatna(konfig, indexDne, jeNocni, aktualniSkupina))
                {
                    vysledek.Add(new List<int>(aktualniSkupina));
                }
                return;
            }

            for (int l = startIndex; l < konfig.Lekari.Count; l++)
            {
                if (Validator.MuzeLekarNaSmenu(konfig, l, indexDne, jeNocni, denni, nocni, pocetSmen))
                {
                    aktualniSkupina.Add(l);
                    VygenerujKombinaceSmeny(indexDne, jeNocni, denni, nocni, pocetSmen, l + 1, aktualniSkupina, vysledek);
                    aktualniSkupina.RemoveAt(aktualniSkupina.Count - 1);
                }
            }
        }

        /// <summary>
        /// Pomocná vstupní metoda pro spuštění vlákna s předaným indexem (místo lambda výrazu).
        /// Proč tu metoda je: Thread.Start(index) předává parametr jako object, tady ho jen převedeme na int
        /// a zavoláme hlavní metodu PracujVeVlakne.
        /// </summary>
        private void SpustPracovniVlakno(object? parametr)
        {
            int indexVlakna = (int)parametr!;
            PracujVeVlakne(indexVlakna);
        }

        /// <summary>
        /// Hlavní smyčka jednoho pracovního vlákna.
        /// Dokud jsou ve frontě úlohy a výpočet nebyl zrušen, vlákno si vezme další úlohu a prohledá ji do hloubky.
        /// Proč tu metoda je: toto je kód, který běží fyzicky paralelně na více jádrech procesoru najednou.
        /// </summary>
        private void PracujVeVlakne(int indexVlakna)
        {
            StavVlakna mujStav = stavyVlaken[indexVlakna];
            string jmenoVlakna = $"Vlakno-{mujStav.CisloVlakna}";
            CancellationToken token = zruseni!.Token;

            logger.Zapis(jmenoVlakna, "Vlákno spuštěno.");

            try
            {
                // TryDequeue bezpečně odebere úlohu z fronty – nikdy nedostanou 2 vlákna stejnou úlohu!
                while (!token.IsCancellationRequested && frontaUkolu.TryDequeue(out Ukol? ukol))
                {
                    // Kontrola pauzy před zahájením úlohy
                    ZkontrolujPauzu(mujStav, token);
                    if (token.IsCancellationRequested) break;

                    mujStav.Stav = $"Pracuje na úloze #{ukol.CisloUkolu}";
                    logger.Zapis(jmenoVlakna, $"Převzata úloha #{ukol.CisloUkolu}.");

                    // Pokud už úloha pokryla všechny dny (např. u 1denního plánu), rovnou ji uložíme jako řešení
                    if (ukol.PocatecniDen >= konfig.PocetDni)
                    {
                        UlozNalezeneReseni(ukol.Denni, ukol.Nocni, mujStav);
                    }
                    else
                    {
                        // Spustíme rekurzivní prohledávání (backtracking) pro zbytek dnů
                        ProhledejSmenu(
                            ukol.PocatecniDen,
                            ukol.PocatecniJeNocni,
                            ukol.Denni,
                            ukol.Nocni,
                            ukol.PocetSmenLekare,
                            0,
                            new List<int>(),
                            mujStav,
                            token);
                    }

                    mujStav.ZpracovaneUkoly++;
                    Interlocked.Increment(ref dokoncenoUkolu);
                }

                mujStav.Stav = token.IsCancellationRequested ? "Ukončeno (signál)" : "Dokončeno";
            }
            catch (OperationCanceledException)
            {
                // Čisté ukončení při zrušení během čekání na pauzu
                mujStav.Stav = "Ukončeno (zrušeno)";
            }
            catch (Exception ex)
            {
                mujStav.Stav = $"Chyba: {ex.Message}";
                logger.Zapis(jmenoVlakna, $"NEOČEKÁVANÁ CHYBA: {ex.Message}");
            }

            logger.Zapis(jmenoVlakna, $"Vlákno skončilo ({mujStav.Stav}). Úloh: {mujStav.ZpracovaneUkoly}, větví: {mujStav.ProzkoumaneVetve}, řešení: {mujStav.NalezenaReseni}.");
        }

        /// <summary>
        /// Rekurzivní prohledávání (backtracking) pro obsazení jedné směny a postup na další směny a dny.
        /// Zkouší přidávat vhodné lékaře; když dojde do slepé uličky, krok vrátí zpět (odznačí lékaře) a zkusí jiného.
        /// Proč tu metoda je: je to samotný algoritmus hledání platných rozpisů.
        /// Kdyby tu nebyla: program by neuměl doplnit zbývající dny za úvodní úlohu.
        /// </summary>
        private void ProhledejSmenu(
            int indexDne,
            bool jeNocni,
            bool[,] denni,
            bool[,] nocni,
            int[] pocetSmen,
            int startIndex,
            List<int> aktualniSkupina,
            StavVlakna mujStav,
            CancellationToken token)
        {
            // 1. Okamžitá kontrola zastavení (STOP, LIMIT, TIMEOUT) a případné pauzy (PAUSE)
            if (token.IsCancellationRequested) return;
            if (!pauzaZavora.IsSet)
            {
                ZkontrolujPauzu(mujStav, token);
                if (token.IsCancellationRequested) return;
            }

            int potrebnyPocet = konfig.GetPotrebnyPocetLekaru(indexDne, jeNocni);

            // 2. Pokud máme pro tuto směnu už vybraný správný počet lékařů:
            if (aktualniSkupina.Count == potrebnyPocet)
            {
                mujStav.ProzkoumaneVetve++;
                Interlocked.Increment(ref celkemProzkoumanoVetvi);

                // Zkontrolujeme atestace a vztahy mezi lékaři na této směně
                if (!Validator.JeHotovaSmenaPlatna(konfig, indexDne, jeNocni, aktualniSkupina))
                {
                    return;
                }

                if (!jeNocni)
                {
                    // Po denní směně přejdeme na noční směnu téhož dne
                    ProhledejSmenu(indexDne, true, denni, nocni, pocetSmen, 0, new List<int>(), mujStav, token);
                }
                else
                {
                    // Po noční směně máme hotový celý den -> zkontrolujeme, jestli má smysl pokračovat (ořezání)
                    if (!Validator.MaSmyslPokracovatPoDni(konfig, indexDne, denni, nocni, pocetSmen))
                    {
                        return;
                    }

                    // Pokud to byl úplně poslední den, našli jsme platný kompletní rozpis!
                    if (indexDne == konfig.PocetDni - 1)
                    {
                        UlozNalezeneReseni(denni, nocni, mujStav);
                        return;
                    }

                    // Jinak přejdeme na denní směnu dalšího dne
                    ProhledejSmenu(indexDne + 1, false, denni, nocni, pocetSmen, 0, new List<int>(), mujStav, token);
                }

                return;
            }

            // 3. Zkoušíme postupně přidat dalšího vhodného lékaře na tuto směnu
            // Zbývající místa na směně: když už zbývá méně lékařů než potřebujeme, nemá cenu pokračovat
            int chybiObsadit = potrebnyPocet - aktualniSkupina.Count;
            int maxStart = konfig.Lekari.Count - chybiObsadit;

            for (int l = startIndex; l <= maxStart; l++)
            {
                if (token.IsCancellationRequested) return;

                if (Validator.MuzeLekarNaSmenu(konfig, l, indexDne, jeNocni, denni, nocni, pocetSmen))
                {
                    // Přiřadíme lékaře (krok vpřed)
                    if (jeNocni) nocni[indexDne, l] = true;
                    else denni[indexDne, l] = true;
                    pocetSmen[l]++;
                    aktualniSkupina.Add(l);

                    // Rekurzivně pokračujeme pro dalšího lékaře na této směně
                    ProhledejSmenu(indexDne, jeNocni, denni, nocni, pocetSmen, l + 1, aktualniSkupina, mujStav, token);

                    // Vrátíme krok zpět (backtracking), abychom mohli vyzkoušet jinou kombinaci
                    aktualniSkupina.RemoveAt(aktualniSkupina.Count - 1);
                    pocetSmen[l]--;
                    if (jeNocni) nocni[indexDne, l] = false;
                    else denni[indexDne, l] = false;
                }
            }
        }

        /// <summary>
        /// Pokud je aktivní pauza, přepne stav vlákna na "Pozastaveno" a uspí vlákno u závory,
        /// dokud uživatel nezadá RESUME nebo STOP.
        /// Proč tu metoda je: vlákna při pauze nespotřebovávají 100 % procesoru, jen tiše čekají.
        /// </summary>
        private void ZkontrolujPauzu(StavVlakna mujStav, CancellationToken token)
        {
            if (!pauzaZavora.IsSet)
            {
                string predchoziStav = mujStav.Stav;
                mujStav.Stav = "Pozastaveno";
                pauzaZavora.Wait(token); // Čeká na RESUME nebo na zrušení přes token
                mujStav.Stav = predchoziStav;
            }
        }

        /// <summary>
        /// Vláknově bezpečně uloží nalezené platné řešení (přes zámek lock) a hlídá režim LIMIT N.
        /// Proč tu metoda je: více vláken může najít řešení ve stejný okamžik – zámek zajistí,
        /// že se seznam nepoškodí a nepřekročíme požadovaný limit N.
        /// Kdyby tam nebyl lock: při režimu LIMIT 10 by mohlo vzniknout 11 řešení nebo by spadla aplikace.
        /// </summary>
        private void UlozNalezeneReseni(bool[,] denni, bool[,] nocni, StavVlakna mujStav)
        {
            lock (zamekReseni)
            {
                // Pokud jsme už dosáhli LIMIT N, další řešení nepřidáváme
                if (konfig.Rezim == RezimVypoctu.LIMIT && celkemNalezenoReseni >= konfig.LimitReseni)
                {
                    return;
                }

                long novyPocet = Interlocked.Increment(ref celkemNalezenoReseni);
                mujStav.NalezenaReseni++;

                // Detailní kopii rozpisu ukládáme do limitu MaxUlozenychRozpisu (aby nedošla paměť RAM)
                if (nalezenaReseni.Count < MaxUlozenychRozpisu)
                {
                    Rozpis rozpis = Validator.VytvorRozpis(konfig, denni, nocni, mujStav.CisloVlakna);
                    nalezenaReseni.Add(rozpis);
                }

                // Pokud jsme právě dosáhli zadaného LIMIT N, zastavíme všechna ostatní vlákna
                if (konfig.Rezim == RezimVypoctu.LIMIT && novyPocet >= konfig.LimitReseni)
                {
                    DuvodUkonceni = $"Dosažen limit {konfig.LimitReseni} řešení";
                    logger.Zapis("PLANOVAC", $"Dosažen LIMIT {konfig.LimitReseni} řešení – zastavuji všechna vlákna.");
                    zruseni?.Cancel();
                }
            }
        }

        /// <summary>
        /// Pomocná metoda pro dohledové vlákno: počká na doběhnutí všech pracovních vláken
        /// a poté zastaví stopky, nastaví finální důvod ukončení a zapíše souhrn do logu.
        /// Proč tu metoda je: hlavní vlákno s uživatelským menu tak nemusí nikde čekat ani mrznout.
        /// </summary>
        private void CekejNaDokonceniVlaken()
        {
            foreach (Thread vlakno in vlakna)
            {
                if (vlakno != null)
                {
                    vlakno.Join();
                }
            }

            stopky.Stop();

            // Pokud výpočet neskončil zásahem uživatele nebo limitem, zjistíme zda vypršel timeout nebo prošel vše
            if (DuvodUkonceni == "Probíhá výpočet")
            {
                if (zruseni != null && zruseni.IsCancellationRequested && konfig.Rezim == RezimVypoctu.TIMEOUT)
                {
                    DuvodUkonceni = $"Vypršel časový limit ({konfig.TimeoutSekund} s)";
                }
                else
                {
                    DuvodUkonceni = "Dokončeno (prohledány všechny možnosti)";
                }
            }

            Bezi = false;
            Pozastaveno = false;
            Dokonceno = true;

            logger.Zapis("PLANOVAC",
                $"Výpočet ukončen: {DuvodUkonceni} | Čas: {stopky.Elapsed.TotalSeconds:F2} s | " +
                $"Nalezeno řešení: {celkemNalezenoReseni} | Prozkoumáno větví: {celkemProzkoumanoVetvi}");
        }
    }
}
