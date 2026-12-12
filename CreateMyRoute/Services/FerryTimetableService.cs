// ============================================================
// FerryTimetableService.cs — Şehir Hatları'nın resmî vapur tarifesi (sehirhatlari.istanbul → Seferler → İç Hatlar)
// İçindekiler:
//   - FerrySegment, FerryDeparture, FerryLine, FerryTimetable: hatlar, iskele arası süreler, iskeleden kalkış saatleri,
//     hattın çalıştığı günler (ServiceDay)
//   - LoadAsync: hat sayfaları günde bir indirilir (saniyede bir sayfa), diskte saklanır; indirilemezse diskteki son tarife
//   - ParsePage: bir hat sayfasındaki tablolardan iskele arası süreler ve günler
//   - Pier, Days, Time: iskele adı, gün başlığı ve saat okuma
// ============================================================
// Her hat sayfasında yön ve gün başına bir tablo var: sütunlar iskeleler, satırlar seferler (iskeleden kalkış saati,
// son sütunda varış). İki iskele arası süre = aynı seferde iki iskelenin saat farkı (ara iskeledeki bekleme dahil);
// hattın bütün seferlerinin ortancası alınır. Kalkış saatleri olduğu gibi saklanır (durakta bekleme: gelen ilk vapur). "-" o iskeleye uğranmadığını gösterir: atlanan iskele doğrudan sefer olur.
// Parantezli saatler ("(08:15)") sırasız ve tutarsız (önceki iskeleden erken): kullanılmaz.
// İki iskeleli hatlarda tablo sadece iki ucun kalkış saatlerini veriyor, yolculuk süresi yazmıyor: bu hatlardan süre çıkmaz.
// Gece seferleri ("CUMA'YI CUMARTESİ'YE BAĞLAYAN GECELER") alınmaz: sadece iki gecenin birkaç saati çalışıyor.
// "Pazar ve resmî tatil" tabloları pazar günü sayılır; resmî tatilde hangi günün tarifesinin geçerli olduğuna
// ServiceCalendar.Ferry karar verir (tam gün resmî tatil = pazar).
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using CreateMyRoute.DataStructures;

namespace CreateMyRoute.Services
{
    // Trips: sürenin hesaplandığı sefer sayısı
    public record FerrySegment(string From, string To, int Seconds, int Trips);

    // Bir seferin bir iskeleden sonraki iskeleye kalkışı. Seconds: tablonun gününün gece yarısından saniye
    // (gece yarısını geçen sefer 86400'den büyük). Days: tablonun günleri
    public record FerryDeparture(string From, string To, IReadOnlySet<ServiceDay> Days, int Seconds);

    public record FerryLine(string Name, IReadOnlySet<ServiceDay> Days, List<FerrySegment> Segments,
                            List<FerryDeparture>? Departures = null);

    public record FerryTimetable(List<FerryLine> Lines, DateTime DownloadedAt)
    {
        // Tarifeye göre o tarife gününde hiç seferi olmayan hatlar (rotalarda kullanılmaz).
        // Gün ServiceCalendar.Ferry'den gelir: resmî tatil pazar sayılır.
        public List<string> NotRunningOn(ServiceDay day) =>
            Lines.Where(l => !l.Days.Contains(day)).Select(l => l.Name).ToList();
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

        // Tarife günü → graftaki iskelelerden kalkış saatleri (durakta bekleme için; Program.cs atar)
        public IReadOnlyDictionary<ServiceDay, Timetable> Departures { get; set; } = new Dictionary<ServiceDay, Timetable>();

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
            var departures = new List<(string From, string To, HashSet<ServiceDay>? Days, int Seconds)>();
            var days = new HashSet<ServiceDay>();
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
                if (piers is { Count: 1 })
                {
                    // İki iskeleli hat ("Kadıköy-Beşiktaş"): her tablo bir iskeleden kalkış saatleri, varış saati yok
                    // (süre okunamaz). Varış iskelesi hat adındaki öbür iskele.
                    var ends = name.Split('-').Select(Pier).ToList();
                    if (ends.Count != 2 || !ends.Contains(piers[0]))
                        continue;
                    string to = ends.First(e => e != piers[0]);
                    int last = 0;
                    foreach (var (_, cells) in rows.Where(r => r.Cells.Count == 1))
                        if (Time(cells[0]) is TimeSpan at)
                        {
                            int m = (int)at.TotalMinutes;
                            if (m < last)
                                m += 24 * 60;   // gece yarısını geçen sefer
                            last = m;
                            departures.Add((piers[0], to, tableDays, m * 60));
                        }
                    continue;
                }
                if (piers == null || piers.Count < 2)
                    continue;
                int lastStart = 0;   // önceki seferin ilk kalkışı (dakika): gece yarısından sonraki seferler tablonun sonunda
                foreach (var (_, cells) in rows.Where(r => r.Cells.Count == piers.Count))
                {
                    var stops = cells.Select((c, i) => (Pier: piers[i], Time: Time(c))).Where(x => x.Time != null).ToList();
                    if (stops.Count == 0)
                        continue;
                    // Seferin saatleri, gece yarısını geçince 24 saat eklenerek (23:50 → 00:10 = 1450 dk)
                    int day = (int)stops[0].Time!.Value.TotalMinutes < 4 * 60 && lastStart >= 20 * 60 ? 24 * 60 : 0;
                    var clock = new List<int>();
                    foreach (var s in stops)
                    {
                        int m = (int)s.Time!.Value.TotalMinutes + day;
                        if (clock.Count > 0 && m < clock[^1])
                            m += 24 * 60;
                        clock.Add(m);
                    }
                    lastStart = clock[0];
                    for (int i = 0; i + 1 < stops.Count; i++)
                    {
                        var (a, b) = (stops[i], stops[i + 1]);
                        int minutes = clock[i + 1] - clock[i];
                        if (a.Pier == b.Pier || minutes < 1 || minutes > 180)
                            continue;   // ring hattının başı / sonu ya da tablodaki yazım hatası
                        if (!samples.TryGetValue((a.Pier, b.Pier), out var list))
                            samples[(a.Pier, b.Pier)] = list = new List<int>();
                        list.Add(minutes);
                        departures.Add((a.Pier, b.Pier, tableDays, clock[i] * 60));
                    }
                }
            }
            if (!anyTable)
                return null;
            if (unknownDays && days.Count == 0)
                days.UnionWith(Enum.GetValues<ServiceDay>());

            var segments = samples.Select(kv => new FerrySegment(kv.Key.From, kv.Key.To, Median(kv.Value) * 60, kv.Value.Count))
                .OrderBy(s => s.From, StringComparer.Ordinal).ThenBy(s => s.To, StringComparer.Ordinal).ToList();
            // Gün başlığı okunamayan tablonun kalkışları hattın günlerini alır
            var timed = departures.Select(d => new FerryDeparture(d.From, d.To, d.Days ?? days, d.Seconds)).ToList();
            return new FerryLine(name, days, segments, timed);
        }

        // Tablo başlığındaki günler. Dipnotlar ("* Pazar günleri yapılmaz") tek tek seferler içindir, ilk yıldızdan öncesine bakılır.
        // Gece seferi → boş küme; okunamazsa null
        internal static HashSet<ServiceDay>? Days(string header)
        {
            string h = header.Split('*')[0].ToUpper(Tr);
            if (h.Contains("GECE"))
                return new HashSet<ServiceDay>();
            if (h.StartsWith("HER"))
                return new HashSet<ServiceDay>(Enum.GetValues<ServiceDay>());
            var days = new HashSet<ServiceDay>();
            bool weekday = h.Contains("HAFTA İÇİ") || h.Contains("HAFTAİÇİ");
            if (weekday)
                days.Add(ServiceDay.Weekday);
            if (h.Contains("YAPILMAZ"))
                return days.Count > 0 ? days : null;   // "Sadece Hafta İçi (Cumartesi, Pazar ve Resmi Tatil günleri yapılmaz)"
            if (h.Contains("CUMARTESİ"))
                days.Add(ServiceDay.Saturday);
            if (h.Contains("PAZAR") || h.Contains("TATİL"))
                days.Add(ServiceDay.Sunday);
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
