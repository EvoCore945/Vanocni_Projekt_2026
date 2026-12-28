namespace Vanocni_Projekt_hofman
{
    /// <summary>
    /// Obsahuje všechna pravidla pro kontrolu platnosti směn, vztahů a rozpisů.
    /// Také provádí rychlou předběžnou diagnostiku ještě před spuštěním paralelního výpočtu.
    /// </summary>
    public static class Validator
    {
        /// <summary>
        /// Zjistí, zda lékař může nastoupit na konkrétní směnu v daný den POUZE podle jeho kalendáře
        /// (dovolená, zakázané dny v týdnu, výjimky, zákaz denních/nočních směn).
        /// Proč tu metoda je: používá se jak při rychlé předběžné kontrole, tak při samotném plánování.
        /// Kdyby tu nebyla: program by zkoušel dávat lékaře i na dny, kdy má dovolenou nebo nemůže.
        /// </summary>
        public static bool JeLekarDostupnyVDenASmenu(Konfigurace konfig, Lekar lekar, int indexDne, bool jeNocni)
        {
            int cisloDne = indexDne + 1; // Pro lidi počítáme dny od 1 (den 1, den 2, ...)
            int denVTydnu = konfig.GetDenVTydnu(indexDne);

            // 1. Konkrétní zakázaný den (dovolená, konference) má vždy přednost
            if (lekar.ZakazaneKonkretniDny.Contains(cisloDne))
            {
                return false;
            }

            // 2. Zakázaný den v týdnu (např. pondělí = 1), pokud na tento den neplatí výjimka
            if (lekar.ZakazaneDnyVTydnu.Contains(denVTydnu) && !lekar.PovoleneVyjimkyDny.Contains(cisloDne))
            {
                return false;
            }

            // 3. Kontrola denní / noční směny (globálně pro lékaře i pro konkrétní dny)
            if (jeNocni)
            {
                if (lekar.PouzeDenni || lekar.ZakazaneNocniKonkretniDny.Contains(cisloDne))
                {
                    return false;
                }
            }
            else
            {
                if (lekar.PouzeNocni || lekar.ZakazaneDenniKonkretniDny.Contains(cisloDne))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Provede předběžnou diagnostiku konfigurace ještě před spuštěním vláken.
        /// Vrátí seznam srozumitelných chyb/varování v češtině. Pokud je seznam prázdný, zadání je v pořádku.
        /// Proč tu metoda je: okamžitě odhalí zjevné chyby (např. scénář R5X, kde v pátek chybí lékaři)
        /// a uživateli lidsky vysvětlí PROČ rozpis nelze sestavit.
        /// </summary>
        public static List<string> ProvedPredbeznouKontrolu(Konfigurace konfig)
        {
            List<string> problemy = new List<string>();

            // Základní kontroly číselných hodnot
            if (konfig.PocetDni <= 0)
            {
                problemy.Add("Počet plánovaných dnů musí být alespoň 1.");
            }
            if (konfig.PocetVlaken <= 0)
            {
                problemy.Add("Počet vláken musí být alespoň 1.");
            }
            if (konfig.Lekari.Count == 0)
            {
                problemy.Add("V konfiguraci není zadaný žádný lékař.");
                return problemy;
            }

            // Kontrola duplicitních jmen lékařů
            HashSet<string> pouzitaJmena = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Lekar lekar in konfig.Lekari)
            {
                if (string.IsNullOrWhiteSpace(lekar.Jmeno))
                {
                    problemy.Add("Některý lékař nemá vyplněné jméno.");
                }
                else if (!pouzitaJmena.Add(lekar.Jmeno))
                {
                    problemy.Add($"Jméno lékaře '{lekar.Jmeno}' je v konfiguraci uvedeno vícekrát.");
                }

                // Kontrola, jestli minimum směn není větší než maximum směn
                if (lekar.MaxSmenCelkem > 0 && lekar.MinSmenCelkem > lekar.MaxSmenCelkem)
                {
                    problemy.Add($"Lékař {lekar.Jmeno} má MinSmenCelkem ({lekar.MinSmenCelkem}) větší než MaxSmenCelkem ({lekar.MaxSmenCelkem}).");
                }
            }

            // Kontrola, jestli všichni lékaři uvedení ve vztazích opravdu existují
            foreach (VztahLekaru vztah in konfig.Vztahy)
            {
                if (konfig.NajdiIndexLekare(vztah.Lekar1) == -1)
                {
                    problemy.Add($"Ve vztahu '{vztah.Typ}' je neznámý lékař '{vztah.Lekar1}'.");
                }
                foreach (string dalsi in vztah.DalsiLekari)
                {
                    if (konfig.NajdiIndexLekare(dalsi) == -1)
                    {
                        problemy.Add($"Ve vztahu '{vztah.Typ}' je neznámý lékař '{dalsi}'.");
                    }
                }
            }

            // Kontrola kapacity pro každý jednotlivý den
            for (int d = 0; d < konfig.PocetDni; d++)
            {
                int potrebniDenni = konfig.GetPotrebnyPocetLekaru(d, false);
                int potrebniNocni = konfig.GetPotrebnyPocetLekaru(d, true);

                int dostupniDenni = 0;
                int dostupniNocni = 0;
                int dostupniCelkemDen = 0;

                foreach (Lekar lekar in konfig.Lekari)
                {
                    bool muzeDen = JeLekarDostupnyVDenASmenu(konfig, lekar, d, false);
                    bool muzeNoc = JeLekarDostupnyVDenASmenu(konfig, lekar, d, true);

                    if (muzeDen) dostupniDenni++;
                    if (muzeNoc) dostupniNocni++;
                    if (muzeDen || muzeNoc) dostupniCelkemDen++;
                }

                string nazevDne = $"Den {d + 1} ({konfig.GetNazevDneVTydnu(d)})";

                if (dostupniDenni < potrebniDenni)
                {
                    problemy.Add($"{nazevDne}: na denní směnu je potřeba {potrebniDenni} lékařů, ale dostupných je jen {dostupniDenni}.");
                }

                if (dostupniNocni < potrebniNocni)
                {
                    problemy.Add($"{nazevDne}: na noční směnu je potřeba {potrebniNocni} lékařů, ale dostupných je jen {dostupniNocni}.");
                }

                // Pokud lékař smí jen 1 směnu denně, musíme mít dost unikátních lékařů na součet denní + noční
                if (konfig.MaxJednaSmenaDenne && dostupniCelkemDen < (potrebniDenni + potrebniNocni))
                {
                    problemy.Add($"{nazevDne}: celkem je potřeba {potrebniDenni + potrebniNocni} různých lékařů (denní + noční), ale dostupných je jen {dostupniCelkemDen}.");
                }

                // Kontrola dostupnosti potřebných atestací v tento den
                foreach (PozadavekAtestace poz in konfig.PozadavkyAtestaci)
                {
                    if (poz.TypSmeny == "OBE" || poz.TypSmeny == "DENNI")
                    {
                        int sAtestaci = SpocitejDostupneSAtestaci(konfig, d, false, poz.Atestace);
                        if (sAtestaci < poz.MinimalniPocet)
                        {
                            problemy.Add($"{nazevDne} (denní): chybí lékaři s atestací '{poz.Atestace}' (potřeba {poz.MinimalniPocet}, dostupných {sAtestaci}).");
                        }
                    }
                    if (poz.TypSmeny == "OBE" || poz.TypSmeny == "NOCNI")
                    {
                        int sAtestaci = SpocitejDostupneSAtestaci(konfig, d, true, poz.Atestace);
                        if (sAtestaci < poz.MinimalniPocet)
                        {
                            problemy.Add($"{nazevDne} (noční): chybí lékaři s atestací '{poz.Atestace}' (potřeba {poz.MinimalniPocet}, dostupných {sAtestaci}).");
                        }
                    }
                }
            }

            return problemy;
        }

        /// <summary>
        /// Pomocná metoda: spočítá, kolik dostupných lékařů pro daný den a směnu má požadovanou atestaci.
        /// Proč tu metoda je: zpřehledňuje metodu ProvedPredbeznouKontrolu.
        /// </summary>
        private static int SpocitejDostupneSAtestaci(Konfigurace konfig, int indexDne, bool jeNocni, string atestace)
        {
            int pocet = 0;
            foreach (Lekar lekar in konfig.Lekari)
            {
                if (lekar.MaAtestaci(atestace) && JeLekarDostupnyVDenASmenu(konfig, lekar, indexDne, jeNocni))
                {
                    pocet++;
                }
            }
            return pocet;
        }

        /// <summary>
        /// Zkontroluje, zda konkrétní lékař (indexLekare) může být přidán na aktuálně skládanou směnu.
        /// Kontroluje kalendář, max 1 směnu denně, odpočinek po noční, 2 noční po sobě, max dní v řadě a max celkový počet směn.
        /// Proč tu metoda je: volá se před každým přiřazením lékaře, aby se neplatné možnosti hned zahodily.
        /// Kdyby tu nebyla: program by skládal i neplatné rozvrhy a musel by je kontrolovat až na úplném konci (trvalo by to věčnost).
        /// </summary>
        public static bool MuzeLekarNaSmenu(
            Konfigurace konfig,
            int indexLekare,
            int indexDne,
            bool jeNocni,
            bool[,] denni,
            bool[,] nocni,
            int[] pocetSmenLekare)
        {
            Lekar lekar = konfig.Lekari[indexLekare];

            // 1. Základní dostupnost v kalendáři
            if (!JeLekarDostupnyVDenASmenu(konfig, lekar, indexDne, jeNocni))
            {
                return false;
            }

            // 2. Nesmí už být na této směně přiřazený
            if (!jeNocni && denni[indexDne, indexLekare]) return false;
            if (jeNocni && nocni[indexDne, indexLekare]) return false;

            // 3. Maximálně jedna směna denně (pokud má ráno, nemůže už v noci téhož dne)
            if (konfig.MaxJednaSmenaDenne && (denni[indexDne, indexLekare] || nocni[indexDne, indexLekare]))
            {
                return false;
            }

            // 4. Maximální celkový počet směn za období
            if (lekar.MaxSmenCelkem > 0 && pocetSmenLekare[indexLekare] >= lekar.MaxSmenCelkem)
            {
                return false;
            }

            // 5. Po noční směně nesmí následující den na denní směnu
            if (konfig.ZakazDenniPoNocni && !jeNocni && indexDne > 0 && nocni[indexDne - 1, indexLekare])
            {
                return false;
            }

            // 6. Zákaz dvou nočních směn bezprostředně po sobě (např. Gabriela ve VU3)
            if (lekar.ZakazDvouNocnichPoSobe && jeNocni && indexDne > 0 && nocni[indexDne - 1, indexLekare])
            {
                return false;
            }

            // 7. Maximální počet pracovních dnů v řadě za sebou (např. Gabriela v O4V = max 3 dny)
            if (lekar.MaxDnuVSledu > 0)
            {
                // Pokud dnes ještě nepracuje, zkontrolujeme kolik dnů v řadě pracoval těsně před dneškem
                bool uzDnesPracuje = denni[indexDne, indexLekare] || nocni[indexDne, indexLekare];
                if (!uzDnesPracuje)
                {
                    int dnyZaSebou = 0;
                    int kontrolovanyDen = indexDne - 1;

                    while (kontrolovanyDen >= 0 && (denni[kontrolovanyDen, indexLekare] || nocni[kontrolovanyDen, indexLekare]))
                    {
                        dnyZaSebou++;
                        kontrolovanyDen--;
                    }

                    // Pokud už pracoval např. 3 dny za sebou, 4. den už nastoupit nesmí
                    if (dnyZaSebou >= lekar.MaxDnuVSledu)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Zkontroluje kompletně obsazenou směnu (všichni lékaři na ní už jsou vybraní):
        /// ověří požadované atestace a všechny vztahy mezi lékaři (nesmí spolu, musí s někým, jen o víkendu).
        /// Proč tu metoda je: některá pravidla (např. "alespoň 1 chirurg" nebo "David musí s Adamem")
        /// jdou zkontrolovat až tehdy, když známe celou skupinu lékařů na jedné směně.
        /// </summary>
        public static bool JeHotovaSmenaPlatna(Konfigurace konfig, int indexDne, bool jeNocni, List<int> lekariNaSmene)
        {
            // 1. Kontrola požadavků na atestace
            foreach (PozadavekAtestace poz in konfig.PozadavkyAtestaci)
            {
                bool platiProTutoSmenu =
                    poz.TypSmeny == "OBE" ||
                    (poz.TypSmeny == "DENNI" && !jeNocni) ||
                    (poz.TypSmeny == "NOCNI" && jeNocni);

                if (!platiProTutoSmenu)
                {
                    continue;
                }

                int pocetSAtestaci = 0;
                foreach (int idx in lekariNaSmene)
                {
                    if (konfig.Lekari[idx].MaAtestaci(poz.Atestace))
                    {
                        pocetSAtestaci++;
                    }
                }

                if (pocetSAtestaci < poz.MinimalniPocet)
                {
                    return false;
                }
            }

            // 2. Kontrola vztahů mezi lékaři na této směně
            bool jeVikend = konfig.JeVikend(indexDne);

            foreach (VztahLekaru vztah in konfig.Vztahy)
            {
                int idx1 = konfig.NajdiIndexLekare(vztah.Lekar1);
                if (idx1 == -1 || !lekariNaSmene.Contains(idx1))
                {
                    // Pokud Lekar1 na této směně vůbec není, tento vztah se směny netýká
                    continue;
                }

                if (vztah.Typ == "NESMI_SPOLU")
                {
                    // Žádný z lékařů v DalsiLekari nesmí být na stejné směně
                    foreach (string jmeno2 in vztah.DalsiLekari)
                    {
                        int idx2 = konfig.NajdiIndexLekare(jmeno2);
                        if (idx2 != -1 && lekariNaSmene.Contains(idx2))
                        {
                            return false;
                        }
                    }
                }
                else if (vztah.Typ == "MUSI_S_JEDNIM_Z")
                {
                    // Alespoň jeden z lékařů v DalsiLekari musí být na směně spolu s Lekar1
                    bool jeNekdoPritomen = false;
                    foreach (string jmeno2 in vztah.DalsiLekari)
                    {
                        int idx2 = konfig.NajdiIndexLekare(jmeno2);
                        if (idx2 != -1 && lekariNaSmene.Contains(idx2))
                        {
                            jeNekdoPritomen = true;
                            break;
                        }
                    }
                    if (!jeNekdoPritomen)
                    {
                        return false;
                    }
                }
                else if (vztah.Typ == "SPOLU_POUZE_O_VIKENDU")
                {
                    // Ve všední den nesmí být spolu na jedné směně
                    if (!jeVikend)
                    {
                        foreach (string jmeno2 in vztah.DalsiLekari)
                        {
                            int idx2 = konfig.NajdiIndexLekare(jmeno2);
                            if (idx2 != -1 && lekariNaSmene.Contains(idx2))
                            {
                                return false;
                            }
                        }
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Rychlá kontrola po dokončení každého dne (ořezávání slepých větví):
        /// ověří, jestli každý lékař ještě vůbec STIHNE splnit svá minima (celková i týdenní) ve zbývajících dnech.
        /// Proč tu metoda je: bez tohoto ořezávání by u 28denního rozpisu (O4V) program zbytečně prohledával
        /// miliardy kombinací, ze kterých už nejde splnit minimum směn.
        /// </summary>
        public static bool MaSmyslPokracovatPoDni(
            Konfigurace konfig,
            int dokoncenyDen,
            bool[,] denni,
            bool[,] nocni,
            int[] pocetSmenLekare)
        {
            int zbyvajiciDny = konfig.PocetDni - 1 - dokoncenyDen;
            int maxSmenZaDen = konfig.MaxJednaSmenaDenne ? 1 : 2;

            // Výpočet hranic aktuálního 7denního týdne (0..6, 7..13, 14..20, 21..27)
            int zacatekTydne = (dokoncenyDen / 7) * 7;
            int konecTydne = Math.Min(zacatekTydne + 6, konfig.PocetDni - 1);
            int zbyvaVTydnu = konecTydne - dokoncenyDen;

            for (int l = 0; l < konfig.Lekari.Count; l++)
            {
                Lekar lekar = konfig.Lekari[l];

                // 1. Kontrola, zda stihne splnit celkové minimum směn
                if (lekar.MinSmenCelkem > 0)
                {
                    int chybiSmen = lekar.MinSmenCelkem - pocetSmenLekare[l];
                    if (chybiSmen > zbyvajiciDny * maxSmenZaDen)
                    {
                        return false;
                    }
                }

                // 2. Kontrola týdenního minima denních směn (např. Hana v O4V: min 1 denní každý týden)
                if (lekar.MinDennichZaTyden > 0)
                {
                    int denniTentoTyden = 0;
                    for (int d = zacatekTydne; d <= dokoncenyDen; d++)
                    {
                        if (denni[d, l]) denniTentoTyden++;
                    }
                    int chybiDennich = lekar.MinDennichZaTyden - denniTentoTyden;
                    if (chybiDennich > zbyvaVTydnu)
                    {
                        return false;
                    }
                }

                // 3. Kontrola týdenního minima nočních směn
                if (lekar.MinNocnichZaTyden > 0)
                {
                    int nocniTentoTyden = 0;
                    for (int d = zacatekTydne; d <= dokoncenyDen; d++)
                    {
                        if (nocni[d, l]) nocniTentoTyden++;
                    }
                    int chybiNocnich = lekar.MinNocnichZaTyden - nocniTentoTyden;
                    if (chybiNocnich > zbyvaVTydnu)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Spočítá skóre spokojenosti pro hotový rozpis – tedy kolikrát dostal lékař směnu,
        /// kterou preferuje (např. Ivan preferuje noční, Jana preferuje denní).
        /// Proč tu metoda je: používáme to pro naši nadstavbovou funkci vyhodnocení kvality a férovosti rozpisu.
        /// </summary>
        public static int SpocitejSkorePreferenci(Konfigurace konfig, bool[,] denni, bool[,] nocni)
        {
            int skore = 0;

            for (int l = 0; l < konfig.Lekari.Count; l++)
            {
                string pref = konfig.Lekari[l].Preference;
                if (string.IsNullOrEmpty(pref))
                {
                    continue;
                }

                for (int d = 0; d < konfig.PocetDni; d++)
                {
                    if (pref == "DENNI" && denni[d, l]) skore++;
                    if (pref == "NOCNI" && nocni[d, l]) skore++;
                }
            }

            return skore;
        }

        /// <summary>
        /// Převede interní tabulky (denni, nocni) na přehledný objekt Rozpis se jmény lékařů.
        /// Proč tu metoda je: při výpočtu používáme rychlá pole bool[,], ale uživateli chceme zobrazit jména.
        /// Kdyby tu nebyla: v uložených výsledcích by se nám přepsala data při dalším kroku hledání.
        /// </summary>
        public static Rozpis VytvorRozpis(Konfigurace konfig, bool[,] denni, bool[,] nocni, int cisloVlakna)
        {
            Rozpis rozpis = new Rozpis(konfig.PocetDni);
            rozpis.NalezenoVlaknem = cisloVlakna;
            rozpis.SkorePreferenci = SpocitejSkorePreferenci(konfig, denni, nocni);

            for (int d = 0; d < konfig.PocetDni; d++)
            {
                for (int l = 0; l < konfig.Lekari.Count; l++)
                {
                    if (denni[d, l])
                    {
                        rozpis.DenniSmeny[d].Add(konfig.Lekari[l].Jmeno);
                    }
                    if (nocni[d, l])
                    {
                        rozpis.NocniSmeny[d].Add(konfig.Lekari[l].Jmeno);
                    }
                }
            }

            return rozpis;
        }
    }
}
