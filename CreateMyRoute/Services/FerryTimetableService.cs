// ============================================================
// FerryTimetableService.cs — Şehir Hatları'nın resmî vapur tarifesi (sehirhatlari.istanbul → Seferler → İç Hatlar)
// İçindekiler:
//   - FerryDay, FerrySegment, FerryLine, FerryTimetable: hatlar, iskele arası süreler, hattın çalıştığı günler
//   - LoadAsync: hat sayfaları günde bir indirilir (saniyede bir sayfa), diskte saklanır; indirilemezse diskteki son tarife
//   - ParsePage: bir hat sayfasındaki tablolardan iskele arası süreler ve günler
//   - Pier, Days, Time: iskele adı, gün başlığı ve saat okuma
// ============================================================
// Her hat sayfasında yön ve gün başına bir tablo var: sütunlar iskeleler, satırlar seferler (iskeleden kalkış saati,
// son sütunda varış). İki iskele arası süre = aynı seferde iki iskelenin saat farkı (ara iskeledeki bekleme dahil);
// hattın bütün seferlerinin ortancası alınır. "-" o iskeleye uğranmadığını gösterir: atlanan iskele doğrudan sefer olur.
// Parantezli saatler ("(08:15)") sırasız ve tutarsız (önceki iskeleden erken): kullanılmaz.
// İki iskeleli hatlarda tablo sadece iki ucun kalkış saatlerini veriyor, yolculuk süresi yazmıyor: bu hatlardan süre çıkmaz.
// Gece seferleri ("CUMA'YI CUMARTESİ'YE BAĞLAYAN GECELER") alınmaz: sadece iki gecenin birkaç saati çalışıyor.
// Resmî tatil takvimi yok: "Pazar ve resmî tatil" tabloları sadece pazar günü sayılır.
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace CreateMyRoute.Services
{
    public enum FerryDay { Weekday, Saturday, Sunday }

    // Trips: sürenin hesaplandığı sefer sayısı
    public record FerrySegment(string From, string To, int Seconds, int Trips);

    public record FerryLine(string Name, IReadOnlySet<FerryDay> Days, List<FerrySegment> Segments);

    public record FerryTimetable(List<FerryLine> Lines, DateTime DownloadedAt)
    {
        public static FerryDay DayOf(DateTime date) => date.DayOfWeek switch
        {
            DayOfWeek.Saturday => FerryDay.Saturday,
            DayOfWeek.Sunday => FerryDay.Sunday,
            _ => FerryDay.Weekday
        };

        // Tarifeye göre o gün hiç seferi olmayan hatlar (rotalarda kullanılmaz)
        public List<string> NotRunningOn(DateTime date) =>
            Lines.Where(l => !l.Days.Contains(DayOf(date))).Select(l => l.Name).ToList();
    }

    public class FerryTimetableService(IHttpClientFactory httpClientFactory, IWebHostEnvironment env, ILogger<FerryTimetableService> logger)
    {
        public const string HttpClientName = "SehirHatlariTimetable";

        private const string BaseUrl = "https://sehirhatlari.istanbul";
        private const string ListPath = "/tr/seferler/ic-hatlar";
        private const int DownloadAttempts = 3;

        private static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);
        private static readonly TimeSpan PageDelay = TimeSpan.FromSeconds(1);   // siteye saniyede en fazla bir istek

        private static readonly CultureInfo Tr = new("tr-TR");

        private static readonly Regex LineLink = new(@"href=""(/tr/seferler/ic-hatlar/[^/""]+/[^""]+)""", RegexOptions.Compiled);
        private static readonly Regex Title = new(@"<title>\s*(.*?)\s*(\||</title>)", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex Table = new(@"<table.*?</table>", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex Row = new(@"<tr([^>]*)>(.*?)(?=<tr|</tbody|</table)", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex Cell = new(@"<t[dh][^>]*>(.*?)</t[dh]>", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex Tag = new(@"<[^>]+>", RegexOptions.Compiled);
        private static readonly Regex Space = new(@"\s+", RegexOptions.Compiled);
        private static readonly Regex Clock = new(@"^(\d{1,2})[:.](\d{2})", RegexOptions.Compiled);
        private static readonly Regex Note = new(@"\s*\(.*?\)\s*", RegexOptions.Compiled);   // "Eminönü (K)", "Kadıköy (Eski)"
        private static readonly Regex TitleWords = new(@"\s*\b(Hattı|Seferi)\b\s*", RegexOptions.Compiled);

        // Sitedeki kısaltmalar ve bitişik yazımlar → İBB iskele verisindeki ad
        private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
        {
            ["A.Hisari"] = "Anadolu Hisarı",
            ["A.Hisarı"] = "Anadolu Hisarı",
            ["Anadolukavağı"] = "Anadolu Kavağı",
            ["Rumelikavağı"] = "Rumeli Kavağı"
        };

        private string CacheFolder => Path.Combine(env.ContentRootPath, "App_Data", "vapur");

        // Son okunan tarife (sonuç sayfası bugün çalışmayan hatları buradan alır); okunamadıysa null
        public FerryTimetable? Current { get; private set; }

        // Tarifede süresi olmadığı için eski (elle yazılmış) süresiyle bırakılan hatlar: ekranda "doğrulanmadı" notu
        public IReadOnlySet<string> Unverified { get; set; } = new HashSet<string>();

        public async Task<FerryTimetable?> LoadAsync()
        {
            var files = Directory.Exists(CacheFolder) ? Directory.GetFiles(CacheFolder, "*.html") : Array.Empty<string>();
            DateTime? stamp = files.Length > 0 ? files.Min(File.GetLastWriteTime) : null;
            if (stamp == null || DateTime.Now - stamp > MaxAge)
            {
                try
                {
                    await DownloadAsync();
                    stamp = DateTime.Now;
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or InvalidDataException)
                {
                    if (stamp == null)
                    {
                        logger.LogWarning("Şehir Hatları tarifesi indirilemedi ve diskte yok: {Reason}", e.GetBaseException().Message);
                        return null;
                    }
                    logger.LogWarning("Şehir Hatları tarifesi indirilemedi ({Reason}); {Date:dd.MM.yyyy HH:mm} tarihli son indirme kullanılıyor",
                        e.GetBaseException().Message, stamp);
                }
            }

            var lines = Directory.GetFiles(CacheFolder, "*.html").Order()
                .Select(f => ParsePage(File.ReadAllText(f), Path.GetFileNameWithoutExtension(f)))
                .Where(l => l != null).Select(l => l!).ToList();
            Current = new FerryTimetable(lines, stamp!.Value);
            return Current;
        }

        // Bir hat sayfası → hat (iskele arası süreleri olmayan, iki iskeleli hatlar dahil: günleri kapanış için gerekir).
        // Gün başlığı okunamayan tablo, sayfadaki diğer tabloların günlerini alır; hiçbiri okunamazsa hat her gün çalışır sayılır.
        internal static FerryLine? ParsePage(string html, string fallbackName)
        {
            var title = Title.Match(html);
            string name = title.Success && Text(title.Groups[1].Value) is { Length: > 0 } t ? t : fallbackName;
            name = TitleWords.Replace(name, " ").Trim();
            name = Regex.Replace(name, @"\s*-\s*", "-");

            var samples = new Dictionary<(string From, string To), List<int>>();
            var days = new HashSet<FerryDay>();
            bool unknownDays = false, anyTable = false;
            foreach (Match table in Table.Matches(html))
            {
                var rows = Row.Matches(table.Value).Select(r => (Class: r.Groups[1].Value, Cells: Cell.Matches(r.Groups[2].Value).Select(c => Text(c.Groups[1].Value)).ToList())).ToList();
                var head = rows.FirstOrDefault(r => r.Cells.Count == 1 && Clock.Match(r.Cells[0]) is { Success: false });
                var tableDays = head.Cells == null ? null : Days(head.Cells[0]);
                if (tableDays is { Count: 0 })
                    continue;   // gece seferi
                anyTable = true;
                if (tableDays == null)
                    unknownDays = true;
                else
                    days.UnionWith(tableDays);

                var piers = rows.FirstOrDefault(r => r.Class.Contains("table-head-text")).Cells?.Select(Pier).ToList();
                if (piers == null || piers.Count < 2)
                    continue;   // iki iskeleli hat: sadece kalkış saatleri, süre yok
                foreach (var (_, cells) in rows.Where(r => r.Cells.Count == piers.Count))
                {
                    var stops = cells.Select((c, i) => (Pier: piers[i], Time: Time(c))).Where(x => x.Time != null).ToList();
                    for (int i = 0; i + 1 < stops.Count; i++)
                    {
                        var (a, b) = (stops[i], stops[i + 1]);
                        int minutes = (int)(b.Time!.Value - a.Time!.Value).TotalMinutes;
                        if (minutes < 0)
                            minutes += 24 * 60;   // gece yarısını geçen sefer
                        if (a.Pier == b.Pier || minutes < 1 || minutes > 180)
                            continue;   // ring hattının başı / sonu ya da tablodaki yazım hatası
                        if (!samples.TryGetValue((a.Pier, b.Pier), out var list))
                            samples[(a.Pier, b.Pier)] = list = new List<int>();
                        list.Add(minutes);
                    }
                }
            }
            if (!anyTable)
                return null;
            if (unknownDays && days.Count == 0)
                days.UnionWith(Enum.GetValues<FerryDay>());

            var segments = samples.Select(kv => new FerrySegment(kv.Key.From, kv.Key.To, Median(kv.Value) * 60, kv.Value.Count))
                .OrderBy(s => s.From, StringComparer.Ordinal).ThenBy(s => s.To, StringComparer.Ordinal).ToList();
            return new FerryLine(name, days, segments);
        }

        // Tablo başlığındaki günler. Dipnotlar ("* Pazar günleri yapılmaz") tek tek seferler içindir, ilk yıldızdan öncesine bakılır.
        // Gece seferi → boş küme; okunamazsa null
        internal static HashSet<FerryDay>? Days(string header)
        {
            string h = header.Split('*')[0].ToUpper(Tr);
            if (h.Contains("GECE"))
                return new HashSet<FerryDay>();
            if (h.StartsWith("HER"))
                return new HashSet<FerryDay>(Enum.GetValues<FerryDay>());
            var days = new HashSet<FerryDay>();
            bool weekday = h.Contains("HAFTA İÇİ") || h.Contains("HAFTAİÇİ");
            if (weekday)
                days.Add(FerryDay.Weekday);
            if (h.Contains("YAPILMAZ"))
                return days.Count > 0 ? days : null;   // "Sadece Hafta İçi (Cumartesi, Pazar ve Resmi Tatil günleri yapılmaz)"
            if (h.Contains("CUMARTESİ"))
                days.Add(FerryDay.Saturday);
            if (h.Contains("PAZAR") || h.Contains("TATİL"))
                days.Add(FerryDay.Sunday);
            return days.Count > 0 ? days : null;
        }

        // "KANLICA" → "Kanlıca", "Eminönü (K)" → "Eminönü", "A.Hisarı" → "Anadolu Hisarı"
        internal static string Pier(string name)
        {
            string clean = Note.Replace(name, " ").Trim();
            if (Aliases.TryGetValue(clean, out var alias))
                return alias;
            return clean == clean.ToUpper(Tr) ? IettGtfsService.TitleCase(clean) : clean;
        }

        // "07:20", "7:20 *", "18.10" → saat; "-", "(08:15)" → null
        internal static TimeSpan? Time(string cell)
        {
            var m = Clock.Match(cell.Trim());
            return m.Success ? new TimeSpan(int.Parse(m.Groups[1].Value) % 24, int.Parse(m.Groups[2].Value), 0) : null;
        }

        private static string Text(string html) => Space.Replace(WebUtility.HtmlDecode(Tag.Replace(html, " ")), " ").Trim();

        private static int Median(List<int> values)
        {
            values.Sort();
            return values[values.Count / 2];
        }

        // Liste sayfası ve hat sayfaları önce geçici klasöre indirilir, hepsi inince eski klasörün yerine konur
        private async Task DownloadAsync()
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            var paths = LineLink.Matches(await GetWithRetryAsync(client, BaseUrl + ListPath)).Select(m => m.Groups[1].Value).Distinct().ToList();
            if (paths.Count == 0)
                throw new InvalidDataException("İç hatlar sayfasında hat bağlantısı bulunamadı (sayfa yapısı değişmiş olabilir)");

            string temp = CacheFolder + ".indiriliyor";
            if (Directory.Exists(temp))
                Directory.Delete(temp, recursive: true);
            Directory.CreateDirectory(temp);
            foreach (var path in paths)
            {
                await Task.Delay(PageDelay);
                await File.WriteAllTextAsync(Path.Combine(temp, path.Split('/')[^1] + ".html"), await GetWithRetryAsync(client, BaseUrl + path));
            }
            if (Directory.Exists(CacheFolder))
                Directory.Delete(CacheFolder, recursive: true);
            Directory.Move(temp, CacheFolder);
        }

        private static async Task<string> GetWithRetryAsync(HttpClient client, string url)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return await client.GetStringAsync(url);
                }
                catch (HttpRequestException) when (attempt < DownloadAttempts)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2 * attempt));
                }
            }
        }
    }
}
