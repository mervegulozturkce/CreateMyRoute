// ============================================================
// FerryStatusService.cs — Şehir Hatları'nın bugünkü duyurularını okur (canlı veri)
// İçindekiler:
//   - GetAsync: duyurular (10 dk önbellek)
//   - FetchAsync, ReadDetail: duyuru listesini ve sayfalarını okur
//   - IsForToday: duyuru bugüne mi ait
//   - FindClosedLines: tamamen iptal edilen vapur hatlarını bulur
//   - FerryLineStops, Parts, ToDate, Decode: yardımcılar
// ============================================================
// Şehir Hatları'nın resmî duyuru sayfasını okur (sehirhatlari.istanbul/tr/duyurular).
// Sitenin API'si yok; duyurular düz yazı. Bu yüzden dikkatli davranılır:
//   - Sadece BUGÜNE ait duyurular dikkate alınır.
//   - Duyuruda saatli sefer listesi varsa sadece bazı seferler iptaldir: rotalar değişmez, duyuru gösterilir.
//   - Saat yoksa ve "X hattı ... iptal" deniyorsa o hat, "tüm seferler iptal" deniyorsa bütün vapurlar kapatılır.
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using CreateMyRoute.DataStructures;

namespace CreateMyRoute.Services
{
    // Bugüne ait bir Şehir Hatları duyurusu. ClosedLines: rotalarda kullanılmayacak vapur hatlarımız
    public record FerryNotice(string Title, string Url, List<string> ClosedLines);

    public record FerryStatus(List<FerryNotice> Notices, DateTime CheckedAt)
    {
        public static readonly FerryStatus Unknown = new(new List<FerryNotice>(), DateTime.MinValue);

        public List<string> ClosedLines => Notices.SelectMany(n => n.ClosedLines).Distinct().ToList();
    }

    public class FerryStatusService(IHttpClientFactory httpClientFactory, Graph graph, ILogger<FerryStatusService> logger)
    {
        public const string HttpClientName = "SehirHatlari";

        private const string BaseUrl = "https://sehirhatlari.istanbul";
        private const string ListUrl = BaseUrl + "/tr/duyurular";

        // Listedeki en yeni kaç duyuru açılıp okunsun (bugüne ait olan bunların içindedir)
        private const int NewestCount = 5;

        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);
        private static readonly CultureInfo Tr = new("tr-TR");

        private static readonly string[] Months =
            { "ocak", "şubat", "mart", "nisan", "mayıs", "haziran", "temmuz", "ağustos", "eylül", "ekim", "kasım", "aralık" };

        // Listede bir duyuru: <a href="/tr/duyurular/...-3825"> <p ...><span>-</span>Başlık</p>
        private static readonly Regex ListItem = new(
            @"<a href=""(/tr/duyurular/[^""]+-(\d+))"">\s*<p[^>]*><span>-</span>([^<]*)</p>", RegexOptions.Compiled);

        // "12-13 Eylül 2026", "19-20-21 Eylül", "6 Aralık 2026"
        private static readonly Regex TextDate = new(
            @"(\d{1,2}(?:\s*(?:[-–,]|ve)\s*\d{1,2})*)\s+(" + string.Join("|", Months) + @")(?:\s+(\d{4}))?",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // "06.12.2026", "6/12/2026"
        private static readonly Regex NumericDate = new(@"\b(\d{1,2})[./](\d{1,2})[./](\d{4})\b", RegexOptions.Compiled);

        // Sefer saati: "07:20" (saatli liste = sadece bazı seferler iptal)
        private static readonly Regex Time = new(@"\b\d{1,2}:\d{2}\b", RegexOptions.Compiled);

        // "Kadıköy-Karaköy-Eminönü hattı", "Haliç Hattı"
        private static readonly Regex LineName = new(
            @"([A-Za-zÇĞİÖŞÜçğıöşü]+(?:\s*[-–]\s*[A-Za-zÇĞİÖŞÜçğıöşü]+)*)\s+hat", RegexOptions.Compiled | RegexOptions.IgnoreCase);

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

                    notices.Add(new FerryNotice(newest[i].Title, BaseUrl + newest[i].Path, FindClosedLines(text)));
                }
                return new FerryStatus(notices, DateTime.Now);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                logger.LogWarning("Şehir Hatları duyuruları alınamadı: {Reason}", e.Message);
                return FerryStatus.Unknown with { CheckedAt = DateTime.Now };   // 10 dk sonra tekrar denenir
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

            var date = NumericDate.Match(part);   // ilk tarih yayın tarihidir
            DateTime? published = date.Success ? ToDate(date, 3) : null;
            string body = date.Success ? part[(date.Index + date.Length)..] : part;
            return (published, body);
        }

        // Metinde tarih geçiyorsa bugün aralarında olmalı; hiç tarih yoksa ("yoğun sis nedeniyle...") bugün yayımlanmış olmalı
        internal static bool IsForToday(string text, DateTime? published, DateTime today)
        {
            var dates = new List<DateTime>();
            foreach (Match m in TextDate.Matches(text))
            {
                int month = Array.IndexOf(Months, m.Groups[2].Value.ToLower(Tr)) + 1;
                int year = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : today.Year;
                foreach (Match day in Regex.Matches(m.Groups[1].Value, @"\d{1,2}"))
                    if (int.Parse(day.Value) is int d and >= 1 and <= 31 && d <= DateTime.DaysInMonth(year, month))
                        dates.Add(new DateTime(year, month, d));
            }
            foreach (Match m in NumericDate.Matches(text))
                if (ToDate(m, 3) is DateTime d)
                    dates.Add(d);

            return dates.Count > 0 ? dates.Contains(today) : published == today;
        }

        // Bugünkü duyurudan kapanacak vapur hatlarımız
        internal List<string> FindClosedLines(string text)
        {
            string lower = text.ToLower(Tr);
            if (!CancelWords.Any(lower.Contains) || Time.IsMatch(text))
                return new List<string>();   // iptal yok ya da sadece bazı saatlerdeki seferler iptal

            var ferryLines = FerryLineStops();
            var named = LineName.Matches(text).Select(m => Parts(m.Groups[1].Value)).ToList();
            var closed = new List<string>();
            foreach (var announced in named)
                foreach (var (line, stops) in ferryLines)
                {
                    // "Kadıköy-Karaköy-Eminönü" hattı bizim "Kadıköy-Karaköy" ve "Kadıköy-Eminönü" hatlarımızı kapsar.
                    // Ama "Maltepe-Adalar" bizim "Adalar" (Kabataş'tan kalkan) hattımız değil: iskelelerden biri hatta olmalı.
                    var ours = Parts(line);
                    if (ours.IsSubsetOf(announced) && (ours.SetEquals(announced) || announced.Overlaps(stops))
                        && !closed.Contains(line))
                        closed.Add(line);
                }

            // Hat adı geçmiyor ama "tüm seferlerimiz / tüm hatlarımız iptal" deniyor: bütün vapurlar
            if (closed.Count == 0 && new[] { "tüm sefer", "bütün sefer", "tüm hat", "bütün hat" }.Any(lower.Contains))
                return ferryLines.Keys.ToList();
            return closed;
        }

        // Vapur hatlarımız ve iskeleleri (normalize adlarla)
        private Dictionary<string, HashSet<string>> FerryLineStops()
        {
            var result = new Dictionary<string, HashSet<string>>();
            foreach (var stop in graph.Stops)
                foreach (var c in graph.GetNeighbors(stop).Where(c => c.Vehicle == "Vapur"))
                {
                    if (!result.TryGetValue(c.Line, out var stops))
                        result[c.Line] = stops = new HashSet<string>();
                    stops.Add(Trie.Normalize(c.From));
                    stops.Add(Trie.Normalize(c.To));
                }
            return result;
        }

        // "Kadıköy-Karaköy" → { "kadikoy", "karakoy" }
        private static HashSet<string> Parts(string name) =>
            name.Split(new[] { '-', '–' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(Trie.Normalize).ToHashSet();

        private static DateTime? ToDate(Match m, int yearGroup)
        {
            int d = int.Parse(m.Groups[1].Value), mo = int.Parse(m.Groups[2].Value), y = int.Parse(m.Groups[yearGroup].Value);
            return mo is >= 1 and <= 12 && d >= 1 && d <= DateTime.DaysInMonth(y, mo) ? new DateTime(y, mo, d) : null;
        }

        // HTML etiketlerini sil, &ouml; gibi kodları çöz
        private static string Decode(string html) =>
            WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " "));
    }
}
