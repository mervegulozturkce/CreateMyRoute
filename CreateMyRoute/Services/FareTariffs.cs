// ============================================================
// FareTariffs.cs — İBB ücret tarifeleri (PDF'ten okunan rakamlar)
// İçindekiler:
//   - CardTariff / MinibusTariff / FareTables: hesapta kullanılan tablolar (taksi, İstanbulkart, minibüs, dolmuş)
//   - TariffParser.Text: PDF'in metni (PdfPig; satırlar boşlukları sadeleştirilmiş)
//   - TariffParser.Taxi / Card / Minibus / Dolmus: metinden tabloları okur; beklenen yer bulunamazsa null
//   - TariffParser.ValidFrom: "20.07.2026 TARİHİNDEN İTİBAREN GEÇERLİDİR" satırındaki tarih
// ============================================================
// Kaynak: İBB Toplu Ulaşım Hizmetleri Müdürlüğü ücret tarifeleri (https://tuhim.ibb.gov.tr/ucret-tarifeler/). Rakamlar
// koda yazılmaz: projedeki Data/tarife/*.pdf (son bilinen tarife) ya da İBB'den indirilen yenisi (TariffService) okunur.
// Okuma, PDF'teki bölüm başlıklarına ve satır düzenine dayanır ("9. METROBÜS", "İlk Biniş 46,20" gibi); İBB düzeni
// değiştirirse ilgili tablo null döner ve uygulama son okunabilen tarifeyle devam edip ekranda yazar.
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace CreateMyRoute.Services
{
    // Ladder: ilk biniş, 1., 2., 3. ve sonraki aktarma; SeaTransfer: denize aktarma 1., 2., 3. ve sonrası;
    // Metrobus / Marmaray / M11: (en fazla durak, ücret), sonuncusu int.MaxValue; Ferry: iskele çifti (iki yön);
    // SpecialBus: tarifesi farklı otobüs hattı (en az, en çok; farklıysa hatta tarife değişme noktası var)
    public record CardTariff(decimal[] Ladder, decimal[] SeaTransfer, decimal Islands,
        (int MaxHops, decimal Fare)[] Metrobus, (int MaxHops, decimal Fare)[] Marmaray, (int MaxHops, decimal Fare)[] M11,
        Dictionary<(string, string), decimal> Ferry, Dictionary<string, (decimal Low, decimal High)> SpecialBus);

    // Table: (en fazla km, ücret); OverKm üstünde OverFare + her km için ExtraPerKm
    public record MinibusTariff((double MaxKm, decimal Fare)[] Table, double OverKm, decimal OverFare, decimal ExtraPerKm);

    public record FareTables(IReadOnlyList<TaxiTariff> Taxi, CardTariff Card, MinibusTariff Minibus, Dictionary<string, decimal> Dolmus);

    public static class TariffParser
    {
        private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
        private static readonly string[] TaxiOrder = { "Sarı taksi", "Turkuaz taksi", "8 kişilik sarı taksi", "Siyah taksi" };
        private static readonly string[] Months =
            { "OCAK", "ŞUBAT", "MART", "NİSAN", "MAYIS", "HAZİRAN", "TEMMUZ", "AĞUSTOS", "EYLÜL", "EKİM", "KASIM", "ARALIK" };

        private const string Tl = @"(\d+,\d{2})";

        // PDF'in tüm sayfalarının metni; her satır kırpılır, art arda boşluklar teke iner. Başına "\n" konur ki
        // ilk satırdaki başlık da "\n1. ..." diye aranabilsin
        public static string Text(byte[] pdf)
        {
            using var doc = PdfDocument.Open(pdf);
            var sb = new StringBuilder("\n");
            foreach (var page in doc.GetPages())
                foreach (var line in ContentOrderTextExtractor.GetText(page).Replace("\r", "").Split('\n'))
                    sb.Append(Regex.Replace(line, @"\s+", " ").Trim()).Append('\n');
            return sb.ToString();
        }

        public static DateOnly? ValidFrom(string text)
        {
            var m = Regex.Match(text, @"(\d{1,2})[ .](\d{2}|\p{L}+)[ .](\d{4}) TARİHİNDEN İTİBAREN GEÇERLİDİR");
            if (!m.Success)
                return null;
            int month = int.TryParse(m.Groups[2].Value, out var mm) ? mm : Array.IndexOf(Months, m.Groups[2].Value.ToUpper(Tr)) + 1;
            return month is >= 1 and <= 12 && DateOnly.TryParseExact($"{m.Groups[1].Value.PadLeft(2, '0')}.{month:00}.{m.Groups[3].Value}",
                "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
        }

        // "Taksi Taşımacılığı Segmentleri ve Ücret Tarifesi": her taksi türü için açılış, 100 m, 1 dk ve en az ücret
        public static IReadOnlyList<TaxiTariff>? Taxi(string text)
        {
            var rows = Regex.Matches(text, $@"{Tl} TL [\d.,]+ TL/KM [\d.,]+ TL/Saat 100 Metre {Tl} TL 1 Dakika {Tl} TL");
            var minimums = Regex.Matches(text, $@"MİNİMUM ÜCRET {Tl} TL");
            if (rows.Count == 0 || rows.Count != minimums.Count)
                return null;

            var result = new List<TaxiTariff>();
            int headerStart = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                // Türün adı satırın üstündeki başlıkta ("... TURKUAZ RENK TAKSİLER")
                string header = text[headerStart..rows[i].Index];
                string? name = header.Contains("TURKUAZ") ? TaxiOrder[1]
                    : header.Contains("8 KİŞİ") ? TaxiOrder[2]
                    : header.Contains("SİYAH") ? TaxiOrder[3]
                    : header.Contains("SARI") ? TaxiOrder[0] : null;
                if (name == null || result.Any(t => t.Name == name))
                    return null;
                var r = rows[i].Groups;
                result.Add(new TaxiTariff(name, Number(r[1].Value), Number(r[2].Value), Number(r[3].Value), Number(minimums[i].Groups[1].Value)));
                headerStart = rows[i].Index + rows[i].Length;
            }
            return result.Any(t => t.Name == TaxiOrder[0]) ? result.OrderBy(t => Array.IndexOf(TaxiOrder, t.Name)).ToList() : null;
        }

        // "İstanbulkart (Elektronik Bilet) Ücret Tarifeleri" (13 sayfa): kullanılan bölümler başlıklarından bulunur
        public static CardTariff? Card(string text)
        {
            var bus = Section(text, @"\n1\. İETT", @"\n2\. İDO");
            var ferry = Section(text, @"\n3\. ŞEHİR İÇİ VAPURLARI", @"\nTabloda yer almayan hatların");
            var sea = Section(text, @"\n4\. AKTARMA ÜCRETLERİ", @"\n5\. Adalar");
            var islands = Section(text, @"\n5\. Adalar", @"\n6\. İDO");
            var metrobus = Section(text, @"\n9\. METROBÜS", @"\n10\. TCDD");
            var m11 = Section(text, @"\nA\. Halkalı", @"\nB\. Halkalı");
            var marmaray = Section(text, @"\nB\. Halkalı", @"\nC\. ");
            var airport = Section(text, @"\n11\. HAVALİMANI OTOBÜS", @"\n12\. HAVALİMANI");
            var special = Section(text, @"\n13\. NORMAL TARİFE DIŞI", @"\n14\. ");
            if (bus == null || ferry == null || sea == null || islands == null || metrobus == null || m11 == null || marmaray == null
                || airport == null || special == null)
                return null;

            var ladder = Ladder(bus, @"(\d)\. Aktarma", first: true);
            var seaTransfer = Ladder(sea, @"(\d)\.\s?Aktarma", first: false);
            var islandFare = Regex.Match(islands, $@"\nİlk Biniş {Tl}");
            var metrobusTable = ByHops(metrobus, $@"\n(\d+)(?:-(\d+))?\+? {Tl}");
            var m11Table = ByHops(m11, $@"\n(\d+)-(\d+) İSTASYON {Tl}");
            var marmarayTable = ByHops(marmaray, $@"\n(\d+)-(\d+) İSTASYON {Tl}");
            var ferryPairs = FerryPairs(ferry);
            var lines = LineFares(airport, Tl);
            foreach (var (line, fare) in LineFares(special, $@"{Tl} \d+,\d{{2}} \d+,\d{{2}} \d+,\d{{2}} Geç"))
                lines[line] = fare;
            if (ladder == null || seaTransfer == null || !islandFare.Success || metrobusTable == null || m11Table == null
                || marmarayTable == null || ferryPairs.Count == 0 || lines.Count == 0)
                return null;
            return new CardTariff(ladder, seaTransfer, Number(islandFare.Groups[1].Value), metrobusTable, marmarayTable, m11Table, ferryPairs, lines);
        }

        // "Minibüs Taşımacılığı Ücret Tarifesi": "0 – 4 KM 43,00" ... "20 Km Üzeri (Her KM için İlave 1,50 TL) 52,00"
        public static MinibusTariff? Minibus(string text)
        {
            var rows = Regex.Matches(text, $@"\n(\d+) [–-] (\d+) KM {Tl}").Select(m => (double.Parse(m.Groups[2].Value), Number(m.Groups[3].Value))).ToArray();
            var over = Regex.Match(text, $@"\n(\d+) Km Üzeri \(Her KM için İlave {Tl} TL\) {Tl}", RegexOptions.IgnoreCase);
            if (rows.Length == 0 || !over.Success)
                return null;
            return new MinibusTariff(rows, double.Parse(over.Groups[1].Value), Number(over.Groups[3].Value), Number(over.Groups[2].Value));
        }

        // "Taksi Dolmuş Taşımacılığı Ücret Tarifeleri": hat kodu (BŞK1, D11...), adı (birkaç satır olabilir), ücreti
        public static Dictionary<string, decimal>? Dolmus(string text)
        {
            var result = new Dictionary<string, decimal>();
            foreach (Match m in Regex.Matches(text, $@"(?<![\p{{L}}\d])((?:BŞK|D)\d+)\*?\s.*?{Tl}", RegexOptions.Singleline))
                result.TryAdd(m.Groups[1].Value, Number(m.Groups[2].Value));
            return result.Count == 0 ? null : result;
        }

        // "1.018,12" / "46,20" → decimal
        private static decimal Number(string s) => decimal.Parse(s.Replace(".", ""), Tr);

        private static string? Section(string text, string start, string end)
        {
            var s = Regex.Match(text, start);
            if (!s.Success)
                return null;
            var e = Regex.Match(text[s.Index..], end);
            return e.Success && e.Index > 0 ? text.Substring(s.Index, e.Index) : null;
        }

        // Aktarma basamakları: (first ise "İlk Biniş" ve) 1., 2., 3. aktarma; 4. ve sonrası 3. ile aynı sayılır
        private static decimal[]? Ladder(string section, string transfer, bool first)
        {
            var steps = new List<decimal>();
            if (first)
            {
                var m = Regex.Match(section, $@"\nİlk Biniş {Tl}");
                if (!m.Success)
                    return null;
                steps.Add(Number(m.Groups[1].Value));
            }
            for (int n = 1; n <= 3; n++)
            {
                var m = Regex.Matches(section, $@"\n{transfer} {Tl}").FirstOrDefault(x => x.Groups[1].Value == n.ToString());
                if (m == null)
                    return null;
                steps.Add(Number(m.Groups[2].Value));
            }
            return steps.ToArray();
        }

        // Durak / istasyon sayısı tablosu: satırın üst sınırı (aralıksa ikinci sayı), son satır "ve üstü"
        private static (int MaxHops, decimal Fare)[]? ByHops(string section, string row)
        {
            var rows = Regex.Matches(section, row)
                .Select(m => (MaxHops: int.Parse(m.Groups[2].Success ? m.Groups[2].Value : m.Groups[1].Value), Fare: Number(m.Groups[3].Value)))
                .ToList();
            if (rows.Count < 2)
                return null;
            rows[^1] = (int.MaxValue, rows[^1].Fare);
            return rows.ToArray();
        }

        // Vapur hatları: "Üsküdar–Eminönü 58,52 ..." ya da iki satıra bölünmüş ad ("Bostancı-Moda-Karaköy-Kabataş" / "Hattı 76,90").
        // İki iskeleli hat o çiftin ücreti; çok iskeleli hatta ücret baştan sona yolculuğundur (ara iskeleler arası bilinmez)
        private static Dictionary<(string, string), decimal> FerryPairs(string section)
        {
            var result = new Dictionary<(string, string), decimal>();
            string previous = "";
            foreach (var line in section.Split('\n'))
            {
                var m = Regex.Match(line, $@"^(.*?) ?{Tl} \d+,\d{{2}}");
                if (!m.Success)
                {
                    previous = line;
                    continue;
                }
                string name = m.Groups[1].Value;
                if (!Regex.IsMatch(name, "[–-]"))   // adın başı önceki satırda
                    name = previous.EndsWith('-') || previous.EndsWith('–') ? previous + name : previous + " " + name;
                previous = "";
                var piers = Regex.Split(Regex.Replace(name, @"\s*Hattı\s*", " ").Trim(), @"\s*[–-]\s*")
                    .Select(p => p.Trim() == "Anadolu H." ? "Anadolu Hisarı" : p.Trim())
                    .Where(p => p.Length > 0)
                    .ToList();
                if (piers.Count < 2)
                    continue;
                decimal fare = Number(m.Groups[2].Value);
                result.TryAdd((piers[0], piers[^1]), fare);
                result.TryAdd((piers[^1], piers[0]), fare);
            }
            return result;
        }

        // Hat kodu satır başında ("25G Sarıyer – Taksim 92,40 ..."), ücret aynı satırda ya da sonrakilerde. Hattın altındaki
        // "tarife değişme noktası" satırının ücreti de o hatta eklenir: en az – en çok
        private static Dictionary<string, (decimal Low, decimal High)> LineFares(string section, string fareRow)
        {
            var fares = new Dictionary<string, List<decimal>>();
            string? current = null;
            foreach (var line in section.Split('\n'))
            {
                var code = Regex.Match(line, @"^\*{0,2}(\d{1,3}[A-ZÇĞİÖŞÜ]{0,3}\d?|[A-ZÇĞİÖŞÜ]{1,3}-?\d{1,2})(?= )");
                if (code.Success)
                    current = code.Groups[1].Value;
                var fare = Regex.Match(line, fareRow);
                if (fare.Success && current != null)
                {
                    if (!fares.TryGetValue(current, out var list))
                        fares[current] = list = new List<decimal>();
                    list.Add(Number(fare.Groups[1].Value));
                }
            }
            return fares.ToDictionary(f => f.Key, f => (f.Value.Min(), f.Value.Max()));
        }
    }
}
