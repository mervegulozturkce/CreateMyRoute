// ============================================================
// IettStatusService.cs — İETT'nin bugünkü duyurularını okur (canlı veri: otobüs ve metrobüs)
// İçindekiler:
//   - GetAsync: duyurular (1 dk önbellek: her aramada güncel)
//   - FetchAsync, ReadList, ReadDetail: duyuru listesini ve sayfalarını okur
//   - Analyze: duyurudan kapanacak hatları, hat parçalarını ve uğranmayacak durakları çıkarır
//   - IsActiveNow, Hours: duyurudaki saat aralığı şu anı kapsıyor mu
//   - LinesIn, ResolveEnd, ResolveStart, Sentences: metin okuma yardımcıları
//   - BuildLines, Key, Decode: yardımcılar
// ============================================================
// İETT'nin resmî duyuru sayfasını okur (iett.istanbul/announcement). İBB'nin İETT duyuru servisi
// (api.ibb.gov.tr/iett/UlasimDinamikVeri/Duyurular.asmx) "Policy Falsified" hatası verdiği için sitenin kendisi okunur.
// Duyurular düz yazı. Bu yüzden dikkatli davranılır:
//   - Sadece BUGÜNE ait duyurular dikkate alınır (tarih kuralı Şehir Hatları ile aynı: FerryStatusService.IsForToday).
//   - Duyuruda saat aralığı varsa ("18.00–20.00 saatleri arasında") kapanış sadece o saatlerde uygulanır.
//   - Sadece kalıba uyan cümleler rotayı değiştirir; uymayan duyuru ekranda gösterilir, yorum yapılmaz.
//   - Duyurudaki hat kodu veya durak adı bizim grafımızda yoksa o kısım uygulanamaz (ekranda belirtilir).
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using CreateMyRoute.DataStructures;

namespace CreateMyRoute.Services
{
    // Bugüne ait bir İETT duyurusu.
    // Hours: duyurudaki saat aralıkları ("18.00–20.00"), ActiveNow: şu an geçerli mi, Applied: rotalara uygulananlar
    public record IettNotice(string Title, string Url, string? Hours, bool ActiveNow, List<string> Applied);

    public record IettStatus(
        List<IettNotice> Notices,
        List<string> ClosedLines,
        List<(string Line, string From, string To)> ClosedSegments,
        List<(string Line, string Stop)> SkippedStops,
        DateTime CheckedAt)
    {
        public static readonly IettStatus Unknown = new(new(), new(), new(), new(), DateTime.MinValue);

        public bool HasClosures => ClosedLines.Count > 0 || ClosedSegments.Count > 0 || SkippedStops.Count > 0;
    }

    // Bir duyurunun rotalara etkisi (Analyze'ın sonucu)
    internal record IettEffects(
        List<string> Lines,
        List<(string Line, string From, string To)> Segments,
        List<(string Line, string Stop)> Stops,
        List<string> Applied);

    public class IettStatusService(IHttpClientFactory httpClientFactory, Graph graph, ILogger<IettStatusService> logger)
    {
        public const string HttpClientName = "Iett";

        private const string BaseUrl = "https://iett.istanbul";
        private const string ListUrl = BaseUrl + "/tr/Announcement";

        // Listenin kaç sayfası okunsun (sayfa başına 8 duyuru; etkinlik duyuruları birkaç gün önceden yayımlanıyor)
        private const int PageCount = 2;

        // Her arama güncel veri görsün; aynı dakikadaki aramalar aynı sonucu paylaşır (İETT sitesini her tıklamada yormamak için)
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(1);
        private static readonly CultureInfo Tr = new("tr-TR");

        // Listede bir duyuru: <a class="mini-news-row" href="/Announcement/Detail/3347"> <div class="date">30 Ekim 2026</div> <div class="info">Başlık</div>
        private static readonly Regex ListItem = new(
            @"href=""/Announcement/Detail/(\d+)""[^>]*>\s*<div class=""date"">\s*([^<]*?)\s*</div>\s*<div class=""info"">\s*([^<]*?)\s*</div>",
            RegexOptions.Compiled);

        // Saat aralığı: "18.00–20.00", "03.00-15.00"
        private static readonly Regex TimeRange = new(@"\b(\d{1,2})[.:](\d{2})\s*[-–]\s*(\d{1,2})[.:](\d{2})\b", RegexOptions.Compiled);

        // Sadece başlangıç: "saat 10.00’dan etkinlik bitimine kadar"
        private static readonly Regex TimeFrom = new(@"saat\s+(\d{1,2})[.:](\d{2})\s*['’]?\s*(?:dan|den|tan|ten)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Hat kodu: 98E, 34AS, E-57, 11ÇB, 500T, 20
        private static readonly Regex LineCode = new(
            @"(?<![\w.\-])([A-ZÇĞİÖŞÜ]{0,4}-?\d{1,3}[A-ZÇĞİÖŞÜ]{0,4}(?:-\d)?)(?![\w.’'\-])", RegexOptions.Compiled);

        // Hizmet yok: "hizmet veremeyecektir", "hizmet vermeyecek", "hizmet verilmeyecek", "seferleri yapılmayacak", "iptal"
        private static readonly Regex NotServing = new(
            @"hizmet\s+ver(?:e|i)?me(?:yecek|mektedir)|hizmet\s+verilmeyecek|sefer\w*\s+yapılmayacak|iptal", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // "Zincirlikuyu – Söğütlüçeşme istasyonları arasında"
        private static readonly Regex Between = new(
            @"(.+?)(?:\s*–\s*|\s+-\s+)(.+?)\s+(?:istasyonları|durakları)\s+arasında", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // "X durağından güzergâh dışına çıkılarak ... Y durağından güzergâha girilecektir"
        private static readonly Regex Detour = new(
            @"(.+?)\s+durağından\s+(?:sonra\s+)?güzerg[âa]h\s+dışına\s+çıkılarak(.+?)\s+durağından\s+güzerg[âa]ha\s+gir",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // "X, Y ve Z duraklarına uğranılmayacak / hizmet verilmeyecek", "X durağı hizmet dışı kalacak"
        private static readonly Regex Skip = new(
            @"(.+?)\s+(?:durağına|duraklarına)\s+(?:uğranılmayacak|uğramayacak|hizmet\s+verilmeyecek)|(.+?)\s+(?:durağı|durakları)\s+hizmet\s+dışı",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly SemaphoreSlim _lock = new(1, 1);
        private IettStatus _cached = IettStatus.Unknown;

        // Bizim grafımızdaki İETT hatları (otobüs + metrobüs): normalize kod → hat adı, hat → durakları (normalize ad → durak)
        private Dictionary<string, string>? _lineByCode;
        private List<string>? _metrobusLines;
        private Dictionary<string, Dictionary<string, string>>? _stopsByLine;

        public async Task<IettStatus> GetAsync()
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

        // Duyurudaki metinden rotaya etkiler. Sadece bizim grafımızda bulunan hat ve duraklar döner.
        internal IettEffects Analyze(string text)
        {
            BuildLines();
            var effects = new IettEffects(new(), new(), new(), new());
            List<string> context = new();   // son anılan hat listesi: sonraki cümleler ("Hattımız ...") ona aittir

            foreach (string sentence in Sentences(text))
            {
                var explicitLines = LinesIn(sentence);
                bool metrobus = explicitLines.Count == 0 && sentence.Contains("metrobüs", StringComparison.OrdinalIgnoreCase);
                if (explicitLines.Count > 0)
                    context = explicitLines;
                var lines = explicitLines.Count > 0 ? explicitLines : metrobus ? _metrobusLines! : context;
                if (lines.Count == 0)
                    continue;

                bool matched = false;

                // Hattın bir parçası çalışmıyor: "Zincirlikuyu – Söğütlüçeşme istasyonları arasında hizmet veremeyecek"
                var between = Between.Match(sentence);
                if (between.Success && NotServing.IsMatch(sentence[between.Index..]))
                    foreach (var line in lines)
                        if (ResolveEnd(between.Groups[1].Value, line) is string a && ResolveStart(between.Groups[2].Value, line) is string b)
                        {
                            effects.Segments.Add((line, a, b));
                            effects.Applied.Add($"{line}: {a} – {b} arası kapalı");
                            matched = true;
                        }

                // Güzergâh dışına çıkılan parça: iki durak arası o hatla gidilemez
                var detour = Detour.Match(sentence);
                if (detour.Success)
                {
                    matched = true;   // tanınan kalıp: hat bütünüyle kapatılmaz
                    foreach (var line in lines)
                        if (ResolveEnd(detour.Groups[1].Value, line) is string a && ResolveEnd(detour.Groups[2].Value, line) is string b)
                        {
                            effects.Segments.Add((line, a, b));
                            effects.Applied.Add($"{line}: {a} – {b} arası güzergâh dışı");
                        }
                }

                // Uğranmayacak duraklar
                var skip = Skip.Match(sentence);
                if (skip.Success)
                {
                    matched = true;
                    string names = skip.Groups[1].Success ? skip.Groups[1].Value : skip.Groups[2].Value;
                    foreach (string part in Regex.Split(names, @",|\sve\s|\sile\s|durağına|duraklarına", RegexOptions.IgnoreCase))
                        foreach (var line in lines)
                            if (ResolveEnd(part, line) is string stop)
                            {
                                effects.Stops.Add((line, stop));
                                effects.Applied.Add($"{line}: {stop} durağına uğramıyor");
                            }
                }

                // Hat bütünüyle çalışmıyor ("... hatlarımız hizmet veremeyecektir"): sadece cümlede açıkça anılan hatlar
                if (!matched && NotServing.IsMatch(sentence) && (explicitLines.Count > 0 || metrobus))
                    foreach (var line in lines)
                        if (!effects.Lines.Contains(line))
                        {
                            effects.Lines.Add(line);
                            effects.Applied.Add($"{line}: hat çalışmıyor");
                        }
            }
            return effects;
        }

        // Duyuruda saat aralığı yoksa bütün gün geçerlidir; varsa şu an aralıklardan birinin içinde olmalı
        internal static bool IsActiveNow(string text, TimeSpan now)
        {
            var ranges = TimeRange.Matches(text)
                .Select(m => (From: Time(m.Groups[1], m.Groups[2]), To: Time(m.Groups[3], m.Groups[4])))
                .Concat(TimeFrom.Matches(text).Select(m => (From: Time(m.Groups[1], m.Groups[2]), To: (TimeSpan?)TimeSpan.FromHours(24))))
                .Where(r => r.From != null && r.To != null)
                .ToList();
            return ranges.Count == 0 || ranges.Any(r => r.From <= now && now <= r.To);
        }

        // Ekranda gösterilecek saatler: "18.00–20.00", "10.00’dan itibaren"
        internal static string? Hours(string text)
        {
            var parts = TimeRange.Matches(text).Select(m => m.Value.Replace(" ", ""))
                .Concat(TimeFrom.Matches(text).Select(m => $"{m.Groups[1].Value}.{m.Groups[2].Value}’dan itibaren"))
                .Distinct().ToList();
            return parts.Count > 0 ? string.Join(", ", parts) : null;
        }

        private async Task<IettStatus> FetchAsync()
        {
            try
            {
                var client = httpClientFactory.CreateClient(HttpClientName);
                var lists = await Task.WhenAll(Enumerable.Range(1, PageCount).Select(page =>
                    client.PostAsync(ListUrl, new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["Page"] = page.ToString(),
                        ["lngid"] = "1"   // Türkçe
                    }))));
                var items = new List<(int Id, string Title)>();
                foreach (var response in lists)
                {
                    response.EnsureSuccessStatusCode();
                    items.AddRange(ReadList(await response.Content.ReadAsStringAsync()));
                }
                items = items.DistinctBy(i => i.Id).ToList();

                var pages = await Task.WhenAll(items.Select(i => client.GetStringAsync($"{BaseUrl}/Announcement/Detail/{i.Id}")));

                var now = DateTime.Now;
                var notices = new List<IettNotice>();
                var closedLines = new List<string>();
                var segments = new List<(string, string, string)>();
                var skipped = new List<(string, string)>();
                for (int i = 0; i < items.Count; i++)
                {
                    var (published, body) = ReadDetail(pages[i]);
                    string text = items[i].Title + "\n" + body;
                    if (!FerryStatusService.IsForToday(text, published, now.Date))
                        continue;

                    bool active = IsActiveNow(body, now.TimeOfDay);
                    var effects = Analyze(text);
                    if (active)
                    {
                        closedLines.AddRange(effects.Lines);
                        segments.AddRange(effects.Segments);
                        skipped.AddRange(effects.Stops);
                    }
                    notices.Add(new IettNotice(items[i].Title, $"{BaseUrl}/Announcement/Detail/{items[i].Id}",
                        Hours(body), active, effects.Applied));
                }
                return new IettStatus(notices, closedLines.Distinct().ToList(), segments.Distinct().ToList(), skipped.Distinct().ToList(), now);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                logger.LogWarning("İETT duyuruları alınamadı: {Reason}", e.Message);
                return IettStatus.Unknown with { CheckedAt = DateTime.Now };   // 1 dk sonra tekrar denenir
            }
        }

        // Liste sayfasındaki duyurular (numara, başlık)
        internal static IEnumerable<(int Id, string Title)> ReadList(string html) =>
            ListItem.Matches(html).Select(m => (int.Parse(m.Groups[1].Value), WebUtility.HtmlDecode(m.Groups[3].Value).Trim()));

        // Duyuru sayfası: yayın tarihi (<time>28 Ekim 2026</time>) ve metin (news-detail-entry, paylaş kutusuna kadar)
        internal static (DateTime? Published, string Body) ReadDetail(string html)
        {
            var time = Regex.Match(html, @"<time>\s*([^<]*?)\s*</time>");
            DateTime? published = time.Success && DateTime.TryParseExact(time.Groups[1].Value, "d MMMM yyyy", Tr, DateTimeStyles.None, out var d)
                ? d : null;

            int start = html.IndexOf("news-detail-entry", StringComparison.Ordinal);
            if (start < 0)
                return (published, "");
            int end = html.IndexOf("share-content", start, StringComparison.Ordinal);
            return (published, Decode(html[start..(end < 0 ? html.Length : end)]));
        }

        // Cümledeki hat kodlarından bizim grafımızda olanlar. Sadece sayıdan oluşan kod ("20") tarih / numara ile
        // karışmasın diye ancak cümlede "hat" kelimesi ya da harfli başka bir kod varsa sayılır.
        private List<string> LinesIn(string sentence)
        {
            var codes = LineCode.Matches(sentence).Select(m => m.Groups[1].Value).ToList();
            bool lineContext = sentence.Contains("hat", StringComparison.OrdinalIgnoreCase) || codes.Any(c => c.Any(char.IsLetter));
            return codes
                .Where(c => lineContext || c.Any(char.IsLetter))
                .Select(c => _lineByCode!.GetValueOrDefault(Key(c)))
                .OfType<string>()
                .Distinct()
                .ToList();
        }

        // Metnin sonundaki durak adı ("... Maraton boyunca Zincirlikuyu" → Zincirlikuyu): en uzun eşleşen son kelimeler
        private string? ResolveEnd(string text, string line)
        {
            var words = Words(text);
            for (int n = Math.Min(6, words.Length); n >= 1; n--)
                if (_stopsByLine!.GetValueOrDefault(line)?.GetValueOrDefault(Key(string.Join(" ", words[^n..]))) is string stop)
                    return stop;
            return null;
        }

        // Metnin başındaki durak adı ("Söğütlüçeşme istasyonları" → Söğütlüçeşme): en uzun eşleşen ilk kelimeler
        private string? ResolveStart(string text, string line)
        {
            var words = Words(text);
            for (int n = Math.Min(6, words.Length); n >= 1; n--)
                if (_stopsByLine!.GetValueOrDefault(line)?.GetValueOrDefault(Key(string.Join(" ", words[..n]))) is string stop)
                    return stop;
            return null;
        }

        private static string[] Words(string text) =>
            text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(w => w.Trim(',', ':', ';', '·', '“', '”', '"'))
                .Where(w => w.Length > 0)
                .ToArray();

        // Cümlelere böler. "Dr. Sadi Konuk" ve "2. Etap" bölünmesin diye noktadan önceki kelime en az 3 harf olmalı.
        private static IEnumerable<string> Sentences(string text) =>
            Regex.Split(text, @"(?<=\p{L}{3}[.!?;])\s+|\n+")
                .Select(s => s.Trim())
                .Where(s => s.Length > 0);

        // Grafımızdaki İETT hatları ve durakları (graf açılışta bir kez yüklenir, değişmez)
        private void BuildLines()
        {
            if (_stopsByLine != null)
                return;

            var lineByCode = new Dictionary<string, string>();
            var metrobus = new List<string>();
            var stopsByLine = new Dictionary<string, Dictionary<string, string>>();
            foreach (var stop in graph.Stops)
                foreach (var c in graph.GetNeighbors(stop).Where(c => c.Vehicle is "Otobüs" or "Metrobüs"))
                {
                    lineByCode.TryAdd(Key(c.Line), c.Line);
                    if (c.Vehicle == "Metrobüs" && !metrobus.Contains(c.Line))
                        metrobus.Add(c.Line);
                    if (!stopsByLine.TryGetValue(c.Line, out var stops))
                        stopsByLine[c.Line] = stops = new Dictionary<string, string>();
                    stops.TryAdd(Key(c.From), c.From);
                }
            _lineByCode = lineByCode;
            _metrobusLines = metrobus;
            _stopsByLine = stopsByLine;
        }

        // Karşılaştırma anahtarı: Türkçe harf / büyük harf / boşluk / noktalama farkı yok ("Beylikdüzü Son Durak" = "Beylikdüzü Sondurak", "E-57" = "E57")
        private static string Key(string s) =>
            new string(Trie.Normalize(s).Where(char.IsLetterOrDigit).ToArray());

        private static TimeSpan? Time(Group hour, Group minute)
        {
            int h = int.Parse(hour.Value), m = int.Parse(minute.Value);
            return h <= 24 && m < 60 ? new TimeSpan(h, m, 0) : null;
        }

        // HTML etiketlerini sil (<br> satır sonu olur), &uuml; gibi kodları çöz
        private static string Decode(string html)
        {
            html = Regex.Replace(html, @"<br\s*/?>|</p>|</li>", "\n", RegexOptions.IgnoreCase);
            html = Regex.Replace(html, "^[^>]*>|<[^>]*$", "");   // kesilen etiketlerin kalıntıları ("news-detail-entry">, <div class=")
            return WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " "));
        }
    }
}
