using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vanocni_Projekt_hofman
{
    /// <summary>
    /// Výčet (seznam možností) pro režim běhu aplikace podle zadání:
    /// - BEZ_OMEZENI: najde všechna přípustná řešení.
    /// - LIMIT: najde nejvýše N řešení a pak se zastaví.
    /// - TIMEOUT: hledá nejvýše X sekund a pak se zastaví.
    /// </summary>
    public enum RezimVypoctu
    {
        BEZ_OMEZENI,
        LIMIT,
        TIMEOUT
    }

    /// <summary>
    /// Popisuje požadavek na kvalifikaci (atestaci) na jedné směně.
    /// Například: na každé směně musí být alespoň 1 lékař s atestací "Chirurgie".
    /// </summary>
    public class PozadavekAtestace
    {
        // Název požadované atestace (např. "Chirurgie")
        public string Atestace { get; set; } = "";

        // Minimální počet lékařů s touto atestací na jedné směně
        public int MinimalniPocet { get; set; } = 1;

        // Pro kterou směnu pravidlo platí: "OBE", "DENNI", nebo "NOCNI"
        public string TypSmeny { get; set; } = "OBE";
    }

    /// <summary>
    /// Popisuje vztah mezi lékaři na jedné směně.
    /// Podporované typy:
    /// - "NESMI_SPOLU": Lekar1 nesmí sloužit na stejné směně s nikým ze seznamu DalsiLekari.
    /// - "MUSI_S_JEDNIM_Z": Pokud slouží Lekar1, musí s ním na směně být alespoň jeden lékař z DalsiLekari.
    /// - "SPOLU_POUZE_O_VIKENDU": Lekar1 a lékaři z DalsiLekari smí sloužit společně jen v sobotu a neděli.
    /// </summary>
    public class VztahLekaru
    {
        public string Typ { get; set; } = "";
        public string Lekar1 { get; set; } = "";
        public List<string> DalsiLekari { get; set; } = new List<string>();
    }

    /// <summary>
    /// Popisuje jednoho lékaře a všechna jeho individuální pravidla a omezení.
    /// </summary>
    public class Lekar
    {
        public string Jmeno { get; set; } = "";

        // Seznam atestací lékaře (např. ["Chirurgie", "IntenzivniMedicina"])
        public List<string> Atestace { get; set; } = new List<string>();

        // Dny v týdnu, kdy lékař nemůže pracovat: 1=Po, 2=Út, 3=St, 4=Čt, 5=Pá, 6=So, 7=Ne
        public List<int> ZakazaneDnyVTydnu { get; set; } = new List<int>();

        // Konkrétní čísla dnů (počítáno od 1), kdy má lékař VÝJIMKU ze ZakazaneDnyVTydnu
        // (např. Barbora nemůže žádné pondělí kromě posledního pondělí v měsíci = den 22)
        public List<int> PovoleneVyjimkyDny { get; set; } = new List<int>();

        // Konkrétní čísla dnů (počítáno od 1), kdy je lékař pryč (dovolená, konference...)
        public List<int> ZakazaneKonkretniDny { get; set; } = new List<int>();

        // Pokud je true, lékař může pracovat jen na denních směnách
        public bool PouzeDenni { get; set; } = false;

        // Pokud je true, lékař může pracovat jen na nočních směnách
        public bool PouzeNocni { get; set; } = false;

        // Konkrétní dny (od 1), kdy lékař nesmí na noční směnu (např. první 2 týdny jen denní)
        public List<int> ZakazaneNocniKonkretniDny { get; set; } = new List<int>();

        // Konkrétní dny (od 1), kdy lékař nesmí na denní směnu
        public List<int> ZakazaneDenniKonkretniDny { get; set; } = new List<int>();

        // Minimální počet směn za celé plánované období (0 = bez omezení)
        public int MinSmenCelkem { get; set; } = 0;

        // Maximální počet směn za celé plánované období (0 = bez omezení)
        public int MaxSmenCelkem { get; set; } = 0;

        // Minimální počet denních směn v každém 7denním týdnu (0 = bez omezení)
        public int MinDennichZaTyden { get; set; } = 0;

        // Minimální počet nočních směn v každém 7denním týdnu (0 = bez omezení)
        public int MinNocnichZaTyden { get; set; } = 0;

        // Kolik dnů za sebou smí lékař nejvýše pracovat (0 = bez omezení, např. 3 = max 3 dny v řadě)
        public int MaxDnuVSledu { get; set; } = 0;

        // Pokud je true, nesmí mít lékař dvě noční směny hned dva dny po sobě
        public bool ZakazDvouNocnichPoSobe { get; set; } = false;

        // Nezávazná preference pro hodnocení spokojenosti: "", "DENNI" nebo "NOCNI"
        public string Preference { get; set; } = "";

        /// <summary>
        /// Zjistí, zda má tento lékař zadanou atestaci (bez rozlišení velkých/malých písmen).
        /// Proč tu metoda je: potřebujeme snadno ověřit, jestli na směně sedí např. chirurg.
        /// Kdyby tu nebyla: museli bychom cyklus psát na mnoha místech stále dokola.
        /// </summary>
        public bool MaAtestaci(string hledanaAtestace)
        {
            foreach (string atestace in Atestace)
            {
                if (string.Equals(atestace, hledanaAtestace, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// Kompletní zadání nemocnice a nastavení výpočtu, které se načítá z JSON souboru
    /// a uživatel si ho může upravit ještě před spuštěním výpočtu.
    /// </summary>
    public class Konfigurace
    {
        public string NazevNemocnice { get; set; } = "Malá nemocnice";

        // Celkový počet plánovaných dnů (např. 2, 7 nebo 28)
        public int PocetDni { get; set; } = 7;

        // Jakým dnem v týdnu začíná den č. 1 (1 = Pondělí, 2 = Úterý, ..., 7 = Neděle)
        public int PocatecniDenVTydnu { get; set; } = 1;

        // Počty lékařů potřebné na jednotlivé směny (ve všední dny vs. o víkendu)
        public int PocetLekaruDenniVsedni { get; set; } = 1;
        public int PocetLekaruDenniVikend { get; set; } = 1;
        public int PocetLekaruNocniVsedni { get; set; } = 1;
        public int PocetLekaruNocniVikend { get; set; } = 1;

        // Globální pravidla platná pro všechny lékaře
        public bool MaxJednaSmenaDenne { get; set; } = true;
        public bool ZakazDenniPoNocni { get; set; } = false;

        // Nastavení výpočtu (uživatel může měnit před spuštěním)
        public int PocetVlaken { get; set; } = 4;
        public RezimVypoctu Rezim { get; set; } = RezimVypoctu.BEZ_OMEZENI;
        public int LimitReseni { get; set; } = 10;
        public int TimeoutSekund { get; set; } = 30;

        // Seznamy požadavků, lékařů a vztahů mezi nimi
        public List<PozadavekAtestace> PozadavkyAtestaci { get; set; } = new List<PozadavekAtestace>();
        public List<Lekar> Lekari { get; set; } = new List<Lekar>();
        public List<VztahLekaru> Vztahy { get; set; } = new List<VztahLekaru>();

        /// <summary>
        /// Vrátí den v týdnu (1=Po, 2=Út, ..., 6=So, 7=Ne) pro konkrétní den plánu (indexDne je od 0).
        /// Proč tu metoda je: potřebujeme vědět, kdy je pondělí nebo víkend i u 4týdenního rozpisu.
        /// Kdyby tu nebyla: program by neuměl rozpoznat víkendy ani pravidla pro konkrétní dny v týdnu.
        /// </summary>
        public int GetDenVTydnu(int indexDne)
        {
            return ((PocatecniDenVTydnu - 1 + indexDne) % 7) + 1;
        }

        /// <summary>
        /// Vrátí českou zkratku dne v týdnu (Po, Út, St, Čt, Pá, So, Ne) pro přehledný výpis.
        /// Proč tu metoda je: lékaři i uživatelé se lépe orientují podle názvu dne než podle čísel.
        /// </summary>
        public string GetNazevDneVTydnu(int indexDne)
        {
            string[] nazvy = { "Po", "Út", "St", "Čt", "Pá", "So", "Ne" };
            int denVTydnu = GetDenVTydnu(indexDne);
            return nazvy[denVTydnu - 1];
        }

        /// <summary>
        /// Zjistí, zda daný den (indexDne od 0) připadá na víkend (sobota = 6 nebo neděle = 7).
        /// Proč tu metoda je: o víkendu se může měnit počet lékařů i pravidla pro některé lékaře.
        /// </summary>
        public bool JeVikend(int indexDne)
        {
            int denVTydnu = GetDenVTydnu(indexDne);
            return denVTydnu == 6 || denVTydnu == 7;
        }

        /// <summary>
        /// Vrátí přesný počet lékařů, který je potřeba obsadit na danou směnu (denní nebo noční).
        /// Proč tu metoda je: ve všední den může být potřeba např. 3 lékaři a o víkendu jen 2 (scénář O4V).
        /// </summary>
        public int GetPotrebnyPocetLekaru(int indexDne, bool jeNocni)
        {
            bool vikend = JeVikend(indexDne);

            if (jeNocni)
            {
                return vikend ? PocetLekaruNocniVikend : PocetLekaruNocniVsedni;
            }
            else
            {
                return vikend ? PocetLekaruDenniVikend : PocetLekaruDenniVsedni;
            }
        }

        /// <summary>
        /// Najde pořadové číslo (index v seznamu Lekari) podle jména lékaře. Vrátí -1, pokud neexistuje.
        /// Proč tu metoda je: při výpočtu pracujeme s čísly (indexy), protože jsou mnohem rychlejší než text.
        /// </summary>
        public int NajdiIndexLekare(string jmeno)
        {
            for (int i = 0; i < Lekari.Count; i++)
            {
                if (string.Equals(Lekari[i].Jmeno, jmeno, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>
        /// Načte konfiguraci z JSON souboru na disku.
        /// Proč tu metoda je: uživatel tak může snadno zadávat různé nemocnice bez zásahu do zdrojového kódu.
        /// Kdyby tu nebyla: museli bychom každou nemocnici natvrdo přepisovat v C# a znovu kompilovat.
        /// </summary>
        public static Konfigurace NactiZeSouboru(string cestaKSouboru)
        {
            string jsonText = File.ReadAllText(cestaKSouboru);

            JsonSerializerOptions nastaveni = new JsonSerializerOptions();
            nastaveni.PropertyNameCaseInsensitive = true; // Nezáleží na velkých/malých písmenech v JSON
            nastaveni.ReadCommentHandling = JsonCommentHandling.Skip; // Povolí komentáře v JSON
            nastaveni.AllowTrailingCommas = true; // Nevadí čárka navíc na konci seznamu
            nastaveni.Converters.Add(new JsonStringEnumConverter()); // Převádí text "LIMIT" na enum RezimVypoctu.LIMIT

            Konfigurace? konfig = JsonSerializer.Deserialize<Konfigurace>(jsonText, nastaveni);
            if (konfig == null)
            {
                throw new Exception("Soubor konfigurace je prázdný nebo poškozený.");
            }

            return konfig;
        }

        /// <summary>
        /// Uloží aktuální konfiguraci do JSON souboru v čitelném formátu.
        /// Proč tu metoda je: hodí se, když uživatel upraví nastavení v programu a chce si ho uložit.
        /// </summary>
        public void UlozDoSouboru(string cestaKSouboru)
        {
            JsonSerializerOptions nastaveni = new JsonSerializerOptions();
            nastaveni.WriteIndented = true; // Krásné odsazení řádků
            nastaveni.Converters.Add(new JsonStringEnumConverter());

            string jsonText = JsonSerializer.Serialize(this, nastaveni);
            File.WriteAllText(cestaKSouboru, jsonText);
        }
    }

    /// <summary>
    /// Představuje jedno hotové a platné řešení (rozpis směn pro všechny dny).
    /// </summary>
    public class Rozpis
    {
        public int PocetDni { get; set; }

        // Pole seznamů jmen lékařů: DenniSmeny[0] = lékaři na denní směně 1. dne
        public List<string>[] DenniSmeny { get; set; }

        // Pole seznamů jmen lékařů: NocniSmeny[0] = lékaři na noční směně 1. dne
        public List<string>[] NocniSmeny { get; set; }

        // Kolik měkkých preferencí lékařů bylo splněno (používá se pro hodnocení spokojenosti)
        public int SkorePreferenci { get; set; }

        // Které vlákno toto řešení našlo (zajímavé pro kontrolu a logování)
        public int NalezenoVlaknem { get; set; }

        /// <summary>
        /// Konstruktor vytvoří prázdný rozpis pro zadaný počet dnů.
        /// Proč tu metoda je: připraví pole pro jednotlivé dny, aby šlo rovnou zapisovat jména lékařů.
        /// </summary>
        public Rozpis(int pocetDni)
        {
            PocetDni = pocetDni;
            DenniSmeny = new List<string>[pocetDni];
            NocniSmeny = new List<string>[pocetDni];

            for (int d = 0; d < pocetDni; d++)
            {
                DenniSmeny[d] = new List<string>();
                NocniSmeny[d] = new List<string>();
            }
        }
    }
}
