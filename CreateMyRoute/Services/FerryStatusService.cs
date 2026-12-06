// ============================================================
// FerryStatusService.cs — Şehir Hatları'nın bugünkü duyurularını okur (canlı veri)
// İçindekiler:
//   - GetAsync: duyurular (1 dk önbellek: her aramada güncel)
//   - FetchAsync, ReadDetail: duyuru listesini ve sayfalarını okur
//   - IsForToday: duyuru bugüne mi ait
//   - FindClosures: iptal edilen vapur hatlarımız ve hangi saatlerde kapalı oldukları
//   - MatchingLines, FerryLines, Parts, Time, Decode: yardımcılar
// ============================================================
// Şehir Hatları'nın resmî duyuru sayfasını okur (sehirhatlari.istanbul/tr/duyurular).
// Sitenin API'si yok; duyurular düz yazı. Bu yüzden dikkatli davranılır:
//   - Sadece BUGÜNE ait duyurular dikkate alınır.
//   - Saatsiz iptal ("Kadıköy-Karaköy hattı seferleri iptal", "tüm seferler iptal"): hat bütün gün kapalı.
//   - Saatli iptal (hat başlığı + iptal edilen kalkış saatleri tablosu): hat, o hat için listelenen ilk saatle
//     son saat arasında kapalı. Grafımızda sefer saati olmadığı için tek tek sefer kapatılamaz; aralığın dışında hat açıktır.
//   - "... TARİHİNDE UYGULANIR" tablosu iptal değil, değişen tarifedir: hat kapatılmaz.
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using CreateMyRoute.DataStructures;

namespace CreateMyRoute.Services
{
    // Vapur hattımızın kapanışı. From / To boşsa bütün gün; doluysa o saatler arasında (iki uç dahil)
    public record FerryClosure(string Line, TimeSpan? From, TimeSpan? To)
    {
        public bool IsActive(TimeSpan now) => From == null || (From <= now && now <= To);

        public string Hours => From == null ? "bütün gün" : $"{From:hh\\:mm}–{To:hh\\:mm}";
    }

    // Bugüne ait bir Şehir Hatları duyurusu. Closures: duyurunun kapattığı vapur hatlarımız
    public record FerryNotice(string Title, string Url, List<FerryClosure> Closures);

    public record FerryStatus(List<FerryNotice> Notices, DateTime CheckedAt)
    {
        public static readonly FerryStatus Unknown = new(new List<FerryNotice>(), DateTime.MinValue);

        // Şu an kapalı olan hatlar (sayfa her açıldığında saat yeniden kontrol edilir)
        public List<string> ClosedLines => ClosedLinesAt(DateTime.Now.TimeOfDay);

        public List<string> ClosedLinesAt(TimeSpan now) =>
            Notices.SelectMany(n => n.Closures).Where(c => c.IsActive(now)).Select(c => c.Line).Distinct().ToList();
    }

    public class FerryStatusService(IHttpClientFactory httpClientFactory, Graph graph, ILogger<FerryStatusService> logger)
    {
        public const string HttpClientName = "SehirHatlari";

        private const string BaseUrl = "https://sehirhatlari.istanbul";
        private const string ListUrl = BaseUrl + "/tr/duyurular";

        // Listedeki en yeni kaç duyuru açılıp okunsun (bugüne ait olan bunların içindedir)
        private const int NewestCount = 5;

        // Her arama güncel veri görsün; aynı dakikadaki aramalar aynı sonucu paylaşır
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(1);
        private static readonly CultureInfo Tr = new("tr-TR");

        // Listede bir duyuru: <a href="/tr/duyurular/...-3825"> <p ...><span>-</span>Başlık</p>
        private static readonly Regex ListItem = new(
            @"<a href=""(/tr/duyurular/[^""]+-(\d+))"">\s*<p[^>]*><span>-</span>([^<]*)</p>", RegexOptions.Compiled);

        // Sefer saati: "07:20", "7:45"
        private static readonly Regex TimeOfDay = new(@"\b(\d{1,2}):(\d{2})\b", RegexOptions.Compiled);

        // "Kadıköy-Karaköy-Eminönü hattı", "Haliç Hattı", "KADIKÖY-BEŞİKTAŞ HATTI"
        private static readonly Regex LineName = new(
            @"([A-Za-zÇĞİÖŞÜçğıöşü.]+(?:\s*[-–]\s*[A-Za-zÇĞİÖŞÜçğıöşü.]+)*)\s+hat", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly string[] CancelWords =
            { "iptal", "yapılamayacak", "gerçekleştirilemeyecek", "yapılamamaktadır", "durduruldu", "durdurulmuştur" };

        private readonly SemaphoreSlim _lock = new(1, 1);
        private FerryStatus _cached = FerryStatus.Unknown;

        public async Task<FerryStatus> GetAsync()
        {
            if (DateTime.Now - _cached.CheckedAt < CacheDuration)
                return _cached;

            await _lock.WaitAsync();
            try
            {
                if (DateTime.Now - _cached.CheckedAt < CacheDuration)
                    return _cached;

                _cached = await FetchAsync();
                return _cached;
            }
            finally
            {
                _lock.Release();
            }
        }

        // Metinde tarih geçiyorsa bugün aralarında olmalı; hiç tarih yoksa ("yoğun sis nedeniyle...") bugün yayımlanmış olmalı
        internal static bool IsForToday(string text, DateTime? published, DateTime today)
        {
            var dates = TurkishDates.Find(text, today.Year);
            return dates.Count > 0 ? dates.Any(d => d.Date == today) : published == today;
        }

        // Bugünkü duyurudan kapanacak vapur hatlarımız ve saatleri
        internal List<FerryClosure> FindClosures(string text, DateTime today)
        {
            string lower = text.ToLower(Tr);
            if (!CancelWords.Any(lower.Contains))
                return new List<FerryClosure>();

            var lines = FerryLines();
            var headers = LineName.Matches(text).ToList();
            var closures = new List<FerryClosure>();

            if (!TimeOfDay.IsMatch(text))
            {
                // Saatsiz iptal: anılan hatlar bütün gün kapalı
                foreach (var header in headers)
                    foreach (var line in MatchingLines(Parts(header.Groups[1].Value), lines))
                        closures.Add(new FerryClosure(line, null, null));

                // Hat adı geçmiyor ama "tüm seferlerimiz / tüm hatlarımız iptal" deniyor: bütün vapurlar
                if (closures.Count == 0 && new[] { "tüm sefer", "bütün sefer", "tüm hat", "bütün hat" }.Any(lower.Contains))
                    closures.AddRange(lines.Keys.Select(l => new FerryClosure(l, null, null)));
            }
            else
            {
                // Saatli iptal: her hat başlığından sonraki saatler (bir sonraki başlığa kadar) o hattın iptal seferleri
                for (int i = 0; i < headers.Count; i++)
                {
                    int end = i + 1 < headers.Count ? headers[i + 1].Index : text.Length;
                    string block = text[headers[i].Index..end];
                    string blockLower = block.ToLower(Tr);

                    // "16.08.2026 TARİHİNDE UYGULANIR": iptal değil, değişen tarife
                    if (blockLower.Contains("uygulanır") && !blockLower.Contains("iptal"))
                        continue;
                    // "20.09.2025 TARİHLİ İPTAL SEFERLER" başka bir güne ait
                    var blockDates = TurkishDates.Numeric.Matches(block).Select(TurkishDates.ToDate).OfType<DateTime>().ToList();
                    if (blockDates.Count > 0 && !blockDates.Contains(today))
                        continue;

                    var times = TimeOfDay.Matches(block).Select(Time).OfType<TimeSpan>().ToList();
                    if (times.Count == 0)
                        continue;

                    foreach (var line in MatchingLines(Parts(headers[i].Groups[1].Value), lines))
                        closures.Add(new FerryClosure(line, times.Min(), times.Max()));
                }
            }

            // Aynı hat birden fazla başlıkta geçebilir (gidiş / dönüş tabloları): saat aralıkları birleştirilir
            return closures
                .GroupBy(c => c.Line)
                .Select(g => g.Any(c => c.From == null)
                    ? new FerryClosure(g.Key, null, null)
                    : new FerryClosure(g.Key, g.Min(c => c.From), g.Max(c => c.To)))
                .ToList();
        }

        private async Task<FerryStatus> FetchAsync()
        {
            try
            {
                var client = httpClientFactory.CreateClient(HttpClientName);
                string list = await client.GetStringAsync(ListUrl);

                // Liste tarihe göre sıralı değil; numarası büyük olan daha yeni
                var newest = ListItem.Matches(list)
                    .Select(m => (Path: m.Groups[1].Value, Id: int.Parse(m.Groups[2].Value), Title: Decode(m.Groups[3].Value)))
                    .DistinctBy(x => x.Id)
                    .OrderByDescending(x => x.Id)
                    .Take(NewestCount)
                    .ToList();

                var pages = await Task.WhenAll(newest.Select(n => client.GetStringAsync(BaseUrl + n.Path)));

                var today = DateTime.Today;
                var notices = new List<FerryNotice>();
                for (int i = 0; i < newest.Count; i++)
                {
                    var (published, body) = ReadDetail(pages[i]);
                    string text = newest[i].Title + "\n" + body;
                    if (!IsForToday(text, published, today))
                        continue;

                    notices.Add(new FerryNotice(newest[i].Title, BaseUrl + newest[i].Path, FindClosures(text, today)));
                }
                return new FerryStatus(notices, DateTime.Now);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                logger.LogWarning("Şehir Hatları duyuruları alınamadı: {Reason}", e.Message);
                return FerryStatus.Unknown with { CheckedAt = DateTime.Now };   // 1 dk sonra tekrar denenir
            }
        }

        // Duyuru sayfası: yayın tarihi (news-detail-date) ve ardından gelen metin (paylaş kutusuna kadar)
        private static (DateTime? Published, string Body) ReadDetail(string html)
        {
            int start = html.IndexOf("news-detail-date", StringComparison.Ordinal);
            if (start < 0)
                return (null, "");
            int end = html.IndexOf("detail-text-share", start, StringComparison.Ordinal);
            string part = Decode(html[start..(end < 0 ? html.Length : end)]);

            var date = TurkishDates.Numeric.Match(part);   // ilk tarih yayın tarihidir
            DateTime? published = date.Success ? TurkishDates.ToDate(date) : null;
            string body = date.Success ? part[(date.Index + date.Length)..] : part;
            return (published, body);
        }

        // Duyurudaki hat adına karşılık gelen vapur hatlarımız
        private static IEnumerable<string> MatchingLines(HashSet<string> announced, Dictionary<string, (HashSet<string> Stops, HashSet<string> Ends)> lines)
        {
            foreach (var (line, (stops, ends)) in lines)
            {
                var ours = Parts(line);
                // "Kadıköy-Karaköy-Eminönü" hattı bizim "Kadıköy-Karaköy" ve "Kadıköy-Eminönü" hatlarımızı kapsar.
                // Ama "Maltepe-Adalar" bizim "Adalar" (Kabataş'tan kalkan) hattımız değil: iskelelerden biri hatta olmalı.
                bool byName = ours.IsSubsetOf(announced) && (ours.SetEquals(announced) || announced.Overlaps(stops));
                // "Eyüpsultan-Üsküdar hattı" bizim "Haliç" hattımız: duyurudaki iki uç, hattımızın iki ucu
                bool byEnds = announced.Count == 2 && announced.SetEquals(ends);
                if (byName || byEnds)
                    yield return line;
            }
        }

        // Vapur hatlarımız: iskeleleri ve iki ucu (normalize adlarla)
        private Dictionary<string, (HashSet<string> Stops, HashSet<string> Ends)> FerryLines()
        {
            var degree = new Dictionary<string, Dictionary<string, int>>();
            foreach (var stop in graph.Stops)
                foreach (var c in graph.GetNeighbors(stop).Where(c => c.Vehicle == "Vapur"))
                {
                    if (!degree.TryGetValue(c.Line, out var stops))
                        degree[c.Line] = stops = new Dictionary<string, int>();
                    string key = Trie.Normalize(c.From);
                    stops[key] = stops.GetValueOrDefault(key) + 1;
                }
            return degree.ToDictionary(
                d => d.Key,
                d => (d.Value.Keys.ToHashSet(), d.Value.Where(s => s.Value == 1).Select(s => s.Key).ToHashSet()));
        }

        // "Kadıköy-Karaköy" → { "kadikoy", "karakoy" }
        private static HashSet<string> Parts(string name) =>
            name.Split(new[] { '-', '–' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(Trie.Normalize).ToHashSet();

        private static TimeSpan? Time(Match m)
        {
            int h = int.Parse(m.Groups[1].Value), min = int.Parse(m.Groups[2].Value);
            return h < 24 && min < 60 ? new TimeSpan(h, min, 0) : null;
        }

        // HTML etiketlerini sil, &ouml; gibi kodları çöz
        private static string Decode(string html) =>
            WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " "));
    }
}
