// ============================================================
// IettStatusService.cs — İETT'nin bugünkü duyurularını okur (canlı veri: otobüs ve metrobüs)
// İçindekiler:
//   - GetAsync: duyurular (1 dk önbellek: her aramada güncel)
//   - FetchAsync, ReadList, ReadDetail: duyuru listesini ve sayfalarını okur (okunan duyuru bir daha indirilmez)
//   - Evaluate, Listed: bugün geçerli duyurular (tarihli ya da bitişi duyurulmamış geçici); sadece İETT'nin listesindekiler
//   - ReadPageAsync, Limited: liste sayfası okuma, aynı anda indirme sınırı
//   - LoadCache, SaveCache: okunmuş duyurular diskte (App_Data/iett-duyurular.json): açılışta 300+ sayfa yeniden indirilmez
//   - IsOngoing, Ends, LineCodes: geçici değişiklik ve onu bitiren "eski güzergâhına dönmüştür" duyuruları
//   - Analyze: duyurudan kapanacak hatları, hat parçalarını ve uğranmayacak durakları çıkarır ("X yönünde" ise sadece o yön)
//   - AnnouncedDays: bayram duyurularındaki "20 Mart Cuma | Cumartesi Tarifesi" satırları (tarih → tarife günü)
//   - IsActiveNow, Hours: duyurudaki saat aralığı şu anı kapsıyor mu
//   - LinesIn, ResolveEnd, ResolveStart, Sentences: metin okuma yardımcıları
//   - BuildLines, Key, Decode: yardımcılar
// ============================================================
// İETT'nin resmî duyuru sayfasını okur (iett.istanbul/announcement). İBB'nin İETT duyuru servisi
// (api.ibb.gov.tr/iett/UlasimDinamikVeri/Duyurular.asmx) "Policy Falsified" hatası verdiği için sitenin kendisi okunur.
// Duyurular düz yazı. Bu yüzden dikkatli davranılır:
//   - Tarihli duyuru (etkinlik, tören, yarış) sadece o günlerde geçerlidir (FerryStatusService.IsForToday ile aynı kural).
//   - Geçici değişiklik duyurusu ("geçici olarak", bitiş tarihi yok) başladığı günden itibaren geçerlidir; İETT aynı hat
//     için "eski güzergâhına dönmüştür / çalışmalar tamamlanmıştır" diye duyurana kadar sürer. Bu yüzden İETT'nin listesinin
//     tamamı (sitede 306 duyuru, Ağustos 2024'e kadar) ilk açılışta bir kez okunur, sonra sadece yeni duyurular indirilir.
//   - Duyuruda saat aralığı varsa ("18.00–20.00 saatleri arasında") kapanış sadece o saatlerde uygulanır.
//   - Sadece kalıba uyan cümleler rotayı değiştirir; uymayan duyuru ekranda gösterilir, yorum yapılmaz.
//   - Duyurudaki hat kodu veya durak adı bizim grafımızda yoksa o kısım uygulanamaz (ekranda belirtilir).
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using CreateMyRoute.DataStructures;

namespace CreateMyRoute.Services
{
    // Bugün geçerli bir İETT duyurusu.
    // Hours: duyurudaki saat aralıkları ("18.00–20.00"), ActiveNow: şu an geçerli mi, Applied: rotalara uygulananlar,
    // Since: bitişi duyurulmamış geçici değişiklikse başladığı gün
    public record IettNotice(string Title, string Url, string? Hours, bool ActiveNow, List<string> Applied, DateTime? Since = null);

    public record IettStatus(
        List<IettNotice> Notices,
        List<string> ClosedLines,
        List<(string Line, string From, string To, string? Toward)> ClosedSegments,
        List<(string Line, string Stop, string? Toward)> SkippedStops,
        DateTime CheckedAt,
        Dictionary<DateTime, ServiceDay> AnnouncedDays)
    {
        public static readonly IettStatus Unknown = new(new(), new(), new(), new(), DateTime.MinValue, new());

        public bool HasClosures => ClosedLines.Count > 0 || ClosedSegments.Count > 0 || SkippedStops.Count > 0;
    }

    // Okunmuş bir İETT duyurusu (metni değişmez, bir kez indirilir)
    internal record Announcement(int Id, string Title, DateTime? Published, string Body)
    {
        public string Text => Title + "\n" + Body;
    }

    // Bir duyurunun rotalara etkisi (Analyze'ın sonucu).
    // Toward: kapanış sadece hattın bu durağa giden yönünde ("Bakırköy yönünde"); null ise iki yönde
    internal record IettEffects(
        List<string> Lines,
        List<(string Line, string From, string To, string? Toward)> Segments,
        List<(string Line, string Stop, string? Toward)> Stops,
        List<string> Applied);

    public class IettStatusService(IHttpClientFactory httpClientFactory, Graph graph, IWebHostEnvironment env, ILogger<IettStatusService> logger)
    {
        public const string HttpClientName = "Iett";

        private const string BaseUrl = "https://iett.istanbul";
        private const string ListUrl = BaseUrl + "/tr/Announcement";

        // Liste sayfasında kaç duyuru var (İETT sitesi)
        private const int PageSize = 8;

        // Sayfalar aynı anda en fazla kaç tane indirilsin (İETT sitesini yormamak için)
        private const int ParallelDownloads = 8;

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
            @"(.+?)\s+(?:durağına|duraklarına)\s+(?:uğranılmayacak|uğramayacak|hizmet\s+verilmeyecek)|(.+?)\s+(?:durağı|durakları)\s+hizmet\s+dışı" +
            // "... bulunan Bizimköy, Hamitbey ve Yalıkent durakları geçici olarak hizmet veremeyecektir" (Haziran 2025)
            @"|(.+?)\s+(?:durağı|durakları)\s+(?:geçici\s+olarak\s+)?hizmet\s+veremeyecek",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Yön: "Bakırköy yönünde", "Avcılar yönündeki güzergâhlarında", "Kazlıçeşme istikametine". Yön sözcüğünden önceki
        // en fazla 4 kelime; hattın bir durağına (genelde son durak) karşılık gelirse kapanış sadece o yöne uygulanır.
        // "Gidiş / dönüş yönünde", "iki yönde" bir durağa karşılık gelmez: iki yön kapanır.
        private static readonly Regex Direction = new(
            @"(\S+(?:\s+\S+){0,3}?)\s+(?:yönünde|yönündeki|yönüne|yönü|[iİ]stikametinde|[iİ]stikametindeki|[iİ]stikametine|[iİ]stikameti)(?!\p{L})",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Geçici değişikliği bitiren duyuru: "eski güzergâhına dönmüştür", "çalışma öncesi güzergâhında", "eski haline alınacaktır"
        private static readonly Regex Return = new(
            @"eski\s+güzerg[âa]h|çalışma\s+öncesi\s+güzerg[âa]h|eski\s+haline|normal\s+güzerg[âa]h|yeniden\s+hizmete|tamamlan",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Bayram duyurusundaki tarife tablosu (metin küçük harfe çevrilmiş): "20 mart cuma | cumartesi tarifesi",
        // "23 mayıs cumartesi / cumartesi" (Mayıs 2026, iki ayrı hücre), "29 ekim perşembe / cumartesi tarifesi".
        // Gün adı tarihle uyuşmalı (yanlış okumaya karşı).
        private static readonly Regex TarifeRow = new(
            @"(\d{1,2})\s+(ocak|şubat|mart|nisan|mayıs|haziran|temmuz|ağustos|eylül|ekim|kasım|aralık)\s+" +
            @"(pazartesi|salı|çarşamba|perşembe|cumartesi|cuma|pazar)\b\s*\|?\s*(cumartesi|pazar|iş\s*günü|hafta\s*içi)\b",
            RegexOptions.Compiled);

        // Tek günlük duyuru: "Otobüs ve Metrobüs seferleri Cumartesi tarifesi ile çalışacaktır" (tarih başlıkta: "19 Mayıs ...")
        private static readonly Regex TarifeSentence = new(
            @"seferleri\s+(cumartesi|pazar|iş\s*günü|hafta\s*içi)\s+tarifesi\s+ile\s+çalışacak", RegexOptions.Compiled);

        // Listedeki toplam duyuru: <input type="hidden" value="306" id="totalItems" />
        private static readonly Regex TotalItems = new(@"value=""(\d+)""\s+id=""totalItems""", RegexOptions.Compiled);

        // Ay adı: "15 Temmuz" gibi tarihlerdeki sayı hat kodu sanılmasın
        private static readonly Regex MonthAfter = new(
            @"\G\s*(ocak|şubat|mart|nisan|mayıs|haziran|temmuz|ağustos|eylül|ekim|kasım|aralık)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly SemaphoreSlim _lock = new(1, 1);
        private IettStatus _cached = IettStatus.Unknown;
        private bool _cacheLoaded;

        // Okunmuş duyurular (numara → duyuru); duyuru metni değişmediği için bir kez indirilir
        private readonly Dictionary<int, Announcement> _announcements = new();

        // İETT'nin listesinde gösterdiği duyuru sayısı (sayfadaki totalItems; Aralık 2026'da 306, Ağustos 2024'e kadar).
        // Sadece listedeki en yeni bu kadar duyuru dikkate alınır: adresi açılsa da listeden düşmüş eski duyurular sayılmaz.
        private int _listedCount;

        private static readonly string[] Months =
            { "ocak", "şubat", "mart", "nisan", "mayıs", "haziran", "temmuz", "ağustos", "eylül", "ekim", "kasım", "aralık" };

        // Bizim grafımızdaki İETT hatları (otobüs + metrobüs): normalize kod → hat adı, hat → durakları (normalize ad → durak)
        private Dictionary<string, string>? _lineByCode;
        private List<string>? _metrobusLines;
        private Dictionary<string, Dictionary<string, string>>? _stopsByLine;

        public async Task<IettStatus> GetAsync()
        {
            if (DateTime.Now - _cached.CheckedAt < CacheDuration)
                return _cached;

            // Başka bir istek şu an yeniliyorsa beklenmez, son sonuç kullanılır (birkaç saniye eski olabilir).
            // Site ilk açıldığında bütün liste okunurken bu sonuç Unknown'dur; sayfa "yükleniyor" der.
            if (!await _lock.WaitAsync(0))
                return _cached;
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
            // Önceki cümle yönle bitiyorsa (başlık: "Bu kapsamda hattımız Haramidere yönünde;") o yön sonraki cümleye taşınır.
            // Yön cümlenin ortasındaysa ("... Söğütlüçeşme yönündeki güzergâhına bağlanması öngörülmektedir.") taşınmaz.
            List<string> carried = new();

            foreach (string sentence in Sentences(text))
            {
                var matches = Direction.Matches(sentence);
                var ownDirection = matches.Select(m => m.Groups[1].Value).ToList();
                var directions = ownDirection.Count > 0 ? ownDirection : carried;
                carried = matches.Count > 0 && matches[^1].Index + matches[^1].Length == sentence.TrimEnd(' ', ';', ':', ',').Length
                    ? new List<string> { matches[^1].Groups[1].Value }
                    : new List<string>();

                var explicitLines = LinesIn(sentence);
                bool metrobus = explicitLines.Count == 0 && sentence.Contains("metrobüs", StringComparison.OrdinalIgnoreCase);
                if (explicitLines.Count > 0)
                    context = explicitLines;
                var lines = explicitLines.Count > 0 ? explicitLines : metrobus ? _metrobusLines! : context;
                if (lines.Count == 0)
                    continue;

                // Hattın bu cümledeki yönü: yön sözcüğünden önceki ad hattın bir durağıysa o durak
                string? Toward(string line) => directions.Select(d => ResolveEnd(d, line)).FirstOrDefault(s => s != null);
                static string In(string? toward) => toward == null ? "" : $" ({toward} yönünde)";

                bool matched = false;

                // Hattın bir parçası çalışmıyor: "Zincirlikuyu – Söğütlüçeşme istasyonları arasında hizmet veremeyecek"
                var between = Between.Match(sentence);
                if (between.Success && NotServing.IsMatch(sentence[between.Index..]))
                    foreach (var line in lines)
                        if (ResolveEnd(between.Groups[1].Value, line) is string a && ResolveStart(between.Groups[2].Value, line) is string b && a != b)
                        {
                            string? toward = Toward(line);
                            effects.Segments.Add((line, a, b, toward));
                            effects.Applied.Add($"{line}: {a} – {b} arası kapalı{In(toward)}");
                            matched = true;
                        }

                // Güzergâh dışına çıkılan parça: iki durak arası o hatla gidilemez
                var detour = Detour.Match(sentence);
                if (detour.Success)
                {
                    matched = true;   // tanınan kalıp: hat bütünüyle kapatılmaz
                    foreach (var line in lines)
                        // a == b: yolun iki yakasındaki duraklar grafta tek durak, aradaki parça yok (ekranda kapanmış gibi gösterilmez)
                        if (ResolveEnd(detour.Groups[1].Value, line) is string a && ResolveEnd(detour.Groups[2].Value, line) is string b && a != b)
                        {
                            string? toward = Toward(line);
                            effects.Segments.Add((line, a, b, toward));
                            effects.Applied.Add($"{line}: {a} – {b} arası güzergâh dışı{In(toward)}");
                        }
                }

                // Uğranmayacak duraklar
                var skip = Skip.Match(sentence);
                if (skip.Success)
                {
                    matched = true;
                    string names = skip.Groups.Values.Skip(1).First(g => g.Success).Value;
                    foreach (string part in Regex.Split(names, @",|\sve\s|\sile\s|durağına|duraklarına", RegexOptions.IgnoreCase))
                        foreach (var line in lines)
                            if (ResolveEnd(part, line) is string stop)
                            {
                                string? toward = Toward(line);
                                effects.Stops.Add((line, stop, toward));
                                effects.Applied.Add($"{line}: {stop} durağına uğramıyor{In(toward)}");
                            }
                }

                // Hat bütünüyle çalışmıyor ("... hatlarımız hizmet veremeyecektir"): sadece cümlede açıkça anılan hatlar.
                // Cümle durak / istasyondan söz ediyorsa kapanan şey o duraklardır, hat değil: tanınmadıysa hat kapatılmaz.
                if (!matched && NotServing.IsMatch(sentence) && (explicitLines.Count > 0 || metrobus) &&
                    !Regex.IsMatch(sentence, @"\b(?:durak|durağ|istasyon)", RegexOptions.IgnoreCase))
                    foreach (var line in lines)
                        if (!effects.Lines.Contains(line))
                        {
                            effects.Lines.Add(line);
                            effects.Applied.Add($"{line}: hat çalışmıyor");
                        }

                if (matched)
                    carried = new();   // yön bu cümlenin kapanışına aitti, sonrakine taşınmaz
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
                if (!_cacheLoaded)
                {
                    LoadCache();   // önceki açılışlarda okunmuş duyurular: sadece yeniler indirilir
                    _cacheLoaded = true;
                }
                var client = httpClientFactory.CreateClient(HttpClientName);
                using var gate = new SemaphoreSlim(ParallelDownloads);

                // 1. sayfa her seferinde okunur: yeni duyurular ve listedeki toplam sayı
                string first = await ReadPageAsync(client, 1);
                var total = TotalItems.Match(first);
                if (total.Success)
                    _listedCount = int.Parse(total.Groups[1].Value);
                var listed = ReadList(first).ToList();

                if (_announcements.Count == 0)
                {
                    // İlk okuma: listenin bütün sayfaları aynı anda (en fazla ParallelDownloads)
                    int pages = (_listedCount + PageSize - 1) / PageSize;
                    var rest = await Task.WhenAll(Enumerable.Range(2, Math.Max(0, pages - 1))
                        .Select(page => Limited(gate, () => ReadPageAsync(client, page))));
                    listed.AddRange(rest.SelectMany(ReadList));
                }
                else
                {
                    // Sonraki okumalar: bir sayfadaki duyuruların hepsi zaten okunmuşsa gerisi de okunmuştur
                    var items = listed;
                    for (int page = 2; items.Any(i => !_announcements.ContainsKey(i.Id)) && (page - 1) * PageSize < _listedCount; page++)
                    {
                        items = ReadList(await ReadPageAsync(client, page)).ToList();
                        listed.AddRange(items);
                    }
                }

                // Yeni duyuruların sayfaları
                var missing = listed.Where(i => !_announcements.ContainsKey(i.Id)).DistinctBy(i => i.Id);
                var downloads = await Task.WhenAll(missing.Select(item => Limited(gate, async () =>
                {
                    try
                    {
                        var (published, body) = ReadDetail(await client.GetStringAsync($"{BaseUrl}/Announcement/Detail/{item.Id}"));
                        return new Announcement(item.Id, item.Title, published, body);
                    }
                    catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
                    {
                        return null;   // bu duyuru bir sonraki yenilemede tekrar denenir
                    }
                })));
                foreach (var a in downloads)
                    if (a != null)
                        _announcements[a.Id] = a;
                if (downloads.Any(a => a != null))
                    SaveCache();

                return Evaluate(Listed(), DateTime.Now);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                logger.LogWarning("İETT duyuruları alınamadı: {Reason}", e.Message);
                // Liste okunamadıysa daha önce okunmuş duyurularla devam edilir (1 dk sonra tekrar denenir)
                return _announcements.Count > 0
                    ? Evaluate(Listed(), DateTime.Now)
                    : IettStatus.Unknown with { CheckedAt = DateTime.Now };
            }
        }

        private string CacheFile => Path.Combine(env.ContentRootPath, "App_Data", "iett-duyurular.json");

        // Okunmuş duyurular diskten. Duyuru metni yayımlandıktan sonra değişmediği için yeniden indirilmez (eskiden her
        // açılışta 300+ sayfa indiriliyordu, ilk arama ~5 sn bekliyordu). Dosya bozuksa yok sayılır, liste baştan okunur.
        private void LoadCache()
        {
            try
            {
                if (!File.Exists(CacheFile))
                    return;
                foreach (var a in JsonSerializer.Deserialize<List<Announcement>>(File.ReadAllText(CacheFile)) ?? new List<Announcement>())
                    _announcements[a.Id] = a;
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
            {
                logger.LogWarning("Kaydedilmiş İETT duyuruları okunamadı, baştan indirilecek: {Reason}", e.Message);
            }
        }

        private void SaveCache()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CacheFile)!);
                File.WriteAllText(CacheFile, JsonSerializer.Serialize(_announcements.Values.OrderBy(a => a.Id).ToList()));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning("İETT duyuruları diske yazılamadı: {Reason}", e.Message);
            }
        }

        // Listedeki duyurular: numarası en büyük _listedCount tanesi (numara yayın sırasıyla artıyor)
        private IEnumerable<Announcement> Listed() =>
            _announcements.Values.OrderByDescending(a => a.Id).Take(_listedCount > 0 ? _listedCount : int.MaxValue);

        private static async Task<string> ReadPageAsync(HttpClient client, int page)
        {
            var response = await client.PostAsync(ListUrl, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Page"] = page.ToString(),
                ["lngid"] = "1"   // Türkçe
            }));
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync();
        }

        // Aynı anda çalışan indirme sayısını sınırlar
        private static async Task<T> Limited<T>(SemaphoreSlim gate, Func<Task<T>> work)
        {
            await gate.WaitAsync();
            try
            {
                return await work();
            }
            finally
            {
                gate.Release();
            }
        }

        // Bugün geçerli duyurular ve rotalara etkileri
        internal IettStatus Evaluate(IEnumerable<Announcement> announcements, DateTime now)
        {
            var all = announcements.OrderBy(a => a.Id).ToList();
            var notices = new List<IettNotice>();
            var closedLines = new List<string>();
            var segments = new List<(string, string, string, string?)>();
            var skipped = new List<(string, string, string?)>();

            foreach (var a in all)
            {
                string text = a.Text;
                DateTime? since = null;
                if (IsOngoing(a) is DateTime start)
                {
                    if (start > now.Date || all.Any(b => b.Id > a.Id && Ends(b, a, now.Date)))
                        continue;   // henüz başlamadı ya da İETT bittiğini duyurdu
                    since = start;
                }
                else if (!FerryStatusService.IsForToday(text, a.Published, now.Date))
                    continue;

                bool active = IsActiveNow(a.Body, now.TimeOfDay);
                var effects = Analyze(text);
                if (active)
                {
                    closedLines.AddRange(effects.Lines);
                    segments.AddRange(effects.Segments);
                    skipped.AddRange(effects.Stops);
                }
                notices.Add(new IettNotice(a.Title, $"{BaseUrl}/Announcement/Detail/{a.Id}", Hours(a.Body), active, effects.Applied, since));
            }
            notices.Reverse();   // en yeni duyuru en üstte
            return new IettStatus(notices, closedLines.Distinct().ToList(), segments.Distinct().ToList(), skipped.Distinct().ToList(), now,
                                  AnnouncedDays(all));
        }

        // Duyurulardaki tarife günleri: tarih → o gün uygulanacak tarife. Aynı tarih için sonraki duyuru öncekini geçersiz kılar.
        // Hatlara özel istisnalar ("144H ... iş günü tarifesiyle çalışacaktır") okunmaz: bütün hatlar duyurudaki tarifeyle sayılır.
        internal static Dictionary<DateTime, ServiceDay> AnnouncedDays(IEnumerable<Announcement> announcements)
        {
            var days = new Dictionary<DateTime, ServiceDay>();
            foreach (var a in announcements.Where(a => a.Published != null).OrderBy(a => a.Id))
            {
                var published = a.Published!.Value;
                string body = a.Body.ToLower(Tr);
                foreach (Match m in TarifeRow.Matches(body))
                {
                    int month = Array.IndexOf(Months, m.Groups[2].Value) + 1;
                    int day = int.Parse(m.Groups[1].Value);
                    // Yıl yazılmıyor: yayın yılı; Aralık'ta duyurulan Ocak günü sonraki yıl
                    int year = month < published.Month - 6 ? published.Year + 1 : published.Year;
                    if (day < 1 || day > DateTime.DaysInMonth(year, month))
                        continue;
                    var date = new DateTime(year, month, day);
                    if (Tr.DateTimeFormat.GetDayName(date.DayOfWeek).ToLower(Tr) == m.Groups[3].Value)
                        days[date] = Tarife(m.Groups[4].Value);
                }

                var sentence = TarifeSentence.Match(body);
                if (sentence.Success)
                    foreach (var (date, _) in TurkishDates.Find(a.Title, published.Year))
                        days[date] = Tarife(sentence.Groups[1].Value);
            }
            return days;
        }

        // "cumartesi" → cumartesi tarifesi, "pazar" → pazar, "iş günü" / "hafta içi" → hafta içi
        private static ServiceDay Tarife(string word) => word switch
        {
            "cumartesi" => ServiceDay.Saturday,
            "pazar" => ServiceDay.Sunday,
            _ => ServiceDay.Weekday
        };

        // Metninde hiç tarih olmayan geçici değişiklik mi ("... nedeniyle hatlarımızda geçici değişiklik yapılmıştır")?
        // Öyleyse yayın günü başlamıştır ve İETT bittiğini duyurana kadar sürer. Metninde tarih olan duyuru
        // ("20 Eylül Pazar günü ... geçici güzergâh", "15 Temmuz ... saat 03.00'dan itibaren") o tarihlere aittir.
        internal static DateTime? IsOngoing(Announcement a)
        {
            if (a.Published == null || !a.Text.ToLower(Tr).Contains("geçici") || Return.IsMatch(a.Text))
                return null;
            return TurkishDates.Find(a.Text, a.Published.Value.Year).Count == 0 ? a.Published : null;
        }

        // later, earlier'ın geçici değişikliğini bitiriyor mu: sonra yayımlanmış, "eski güzergâhına dönmüştür" diyor,
        // aynı hatlardan en az birini anıyor ve dönüş tarihi (yoksa yayın günü) gelmiş
        internal static bool Ends(Announcement later, Announcement earlier, DateTime today)
        {
            if (!Return.IsMatch(later.Text) || later.Published == null)
                return false;
            var returnDate = TurkishDates.StartDate(later.Text, later.Published.Value.Year) ?? later.Published.Value;
            return returnDate <= today && LineCodes(later.Text).Overlaps(LineCodes(earlier.Text));
        }

        // Metindeki hat kodları (grafımızda olup olmadığına bakılmaz): "41AT", "E-59" → "E59", "300". Tarihlerdeki sayılar hariç.
        internal static HashSet<string> LineCodes(string text) =>
            LineCode.Matches(text)
                .Where(m => !MonthAfter.IsMatch(text, m.Index + m.Length))
                .Select(m => Key(m.Groups[1].Value))
                .Where(c => c.Length >= 2)
                .ToHashSet();

        // Liste sayfasındaki duyurular (numara, başlık)
        internal static IEnumerable<(int Id, string Title)> ReadList(string html) =>
            ListItem.Matches(html).Select(m => (int.Parse(m.Groups[1].Value), WebUtility.HtmlDecode(m.Groups[3].Value).Trim()));

        // Duyuru sayfası: yayın tarihi (<time>28 Ekim 2026</time>) ve metin (news-detail-entry, paylaş kutusuna kadar)
        internal static (DateTime? Published, string Body) ReadDetail(string html)
        {
            var time = Regex.Match(html, @"<time>\s*([^<]*?)\s*</time>");
            DateTime? published = time.Success ? TurkishDates.Parse(WebUtility.HtmlDecode(time.Groups[1].Value)) : null;

            // class="..." ile aranır: aynı ad sayfanın CSS'inde (<style>) daha önce geçiyor
            int start = html.IndexOf("class=\"news-detail-entry\"", StringComparison.Ordinal);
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
                    if (c.Line.EndsWith(BusNetworkBuilder.SameNameSuffix))   // duyuru "M5" yazar, graftaki ad "M5 (İETT)"
                        lineByCode.TryAdd(Key(c.Line[..^BusNetworkBuilder.SameNameSuffix.Length]), c.Line);
                    if (c.Vehicle == "Metrobüs" && !metrobus.Contains(c.Line))
                        metrobus.Add(c.Line);
                    if (!stopsByLine.TryGetValue(c.Line, out var stops))
                        stopsByLine[c.Line] = stops = new Dictionary<string, string>();
                    stops.TryAdd(Key(c.From), c.From);
                    // Aynı adlı duraklar şehirde birden fazla yerdeyse grafta durak koduyla yazılı: "Atatürk Caddesi (100031)".
                    // Duyuru kodsuz yazar; hattın kendi durakları arasında kodsuz ad da aranır (bir hatta aynı ad tek yerde)
                    string bare = Regex.Replace(c.From, @"\s*\(\d+\)$", "");
                    if (bare != c.From)
                        stops.TryAdd(Key(bare), c.From);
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
