// ============================================================
// OrsMatrixService.cs — iki nokta arası yol süreleri (OpenRouteService matrix servisi)
// İçindekiler:
//   - Profiller: Walking (yaya yolları: aktarma yürüyüşü), Driving (araç: minibüs / dolmuş, resmî süresi yok)
//   - OrsTime: iki nokta arası süre ve mesafe (ORS'nin cevabı), sorulduğu tarih
//   - Preload: önbelleği arka planda okumaya başlar (açılışta, graf kurulurken)
//   - GetAsync: önbellekte olmayan çiftler ve en eski birkaç bin kayıt (yenileme günlere yayılır) ORS'ye sorulur
//   - AskDirectAsync: önbelleğe yazmadan tek sorgu (adres / koordinat noktası ile yakın duraklar; PointAccessService)
//   - Batches: soruların ORS'nin sorgu başına 3500 süre sınırına göre gruplanması
// ============================================================
// Kaynak: OpenRouteService (HeiGIT), OpenStreetMap yolları. Araç süresi trafiksiz yol süresidir (yol türü / hız sınırı).
// Anahtar User Secrets'ta: "OpenRouteService:ApiKey". Yoksa bağlantı eklenmez (yerine tahmin konmaz).
// Ücretsiz planın sınırı günde 500 matrix sorgusu (iki profil toplam): sonuçlar App_Data'da profil başına bir dosyada
// saklanır (yurume.json, arac.json), aynı çift tekrar sorulmaz. Kota biterse kalanlar sonraki açılışta sorulur.
// Sitede "© openrouteservice.org by HeiGIT | Harita verisi © OpenStreetMap katkıcıları" yazmak kullanım şartı (_Layout).
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace CreateMyRoute.Services
{
    // Seconds = null: ORS bu iki nokta arasında yaya yolu bulamadı (bağlantı eklenmez)
    public record OrsTime(double? Seconds, double? Meters, DateTime AskedAt)
    {
        // ORS noktaları yola oturturken birbirinden uzak iki durağı aynı noktaya koyabiliyor: süre 1–2 sn çıkıyor
        // (25 m yürümeye 1 sn, 400 m minibüse 1 sn). Kullanıcının kararı (Aralık 2026): bu sonuçlar kullanılmaz.
        // Aynı yerdeki duraklar (10 m'den yakın) için 1–2 sn gerçektir, onlar kullanılır.
        // Aynı sebeple ORS'un yol mesafesi kuş uçuşu mesafeden kısa çıkabiliyor; yol kuş uçuşundan kısa olamaz, bu sonuç da
        // kullanılmaz (10 m pay: noktanın yola oturtulması; yürümede 327 bin sonucun 74'ü, araçta 13 binin 2'si).
        public const double ImplausibleSeconds = 2;
        public const double SamePlaceMeters = 10;

        public bool IsImplausible(StationPoint from, StationPoint to)
        {
            double straight = from.MetersTo(to);
            return (Seconds is double s && s <= ImplausibleSeconds && straight > SamePlaceMeters)
                   || (Meters is double path && path + SamePlaceMeters < straight);
        }
    }

    public class OrsMatrixService(IHttpClientFactory httpClientFactory, IConfiguration configuration, IWebHostEnvironment env,
                                  ILogger<OrsMatrixService> logger)
    {
        public const string Walking = "foot-walking";
        public const string Driving = "driving-car";

        public const string HttpClientName = "OpenRouteService";
        public const string Attribution = "© openrouteservice.org by HeiGIT | Harita verisi © OpenStreetMap katkıcıları";

        // Eski api.openrouteservice.org adresi Kasım 2026'da kapandı (410)
        private const string Url = "https://api.heigit.org/openrouteservice/v2/matrix/";

        // ORS'nin sorgu başına sınırı: kaynak × hedef ≤ 3500
        internal const int MaxRoutesPerRequest = 3500;

        // Yollar değişebilir (OSM güncellenir): bundan eski cevaplar yenilenir. Yenilenene kadar eski cevap kullanılır.
        internal static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

        // Bir açılışta yenilenecek en fazla eski çift (en eskiler önce, ~25-40 sorgu). Hepsinin süresi aynı gün dolar;
        // bir günde yenilenseler ~600 sorguyla günlük 500'lük kota aşılırdı. Günde bir açılışla ~340 bin çift 30 günde döner.
        internal const int RefreshPerRun = 15_000;

        // Bu kadar eski ve artık istenmeyen kayıt dosyadan silinir (kaldırılan duraklar). Taze kayıt hiç silinmez:
        // kaynak geçici olarak okunamadığında durak listesi kısalır, silinirse sonra yeniden sorulup kota boşa giderdi.
        private static readonly TimeSpan DropAfter = TimeSpan.FromDays(90);

        private string CacheFile(string profile) =>
            Path.Combine(env.ContentRootPath, "App_Data", profile == Walking ? "yurume.json" : "arac.json");

        public bool HasKey => !string.IsNullOrWhiteSpace(configuration["OpenRouteService:ApiKey"]);

        // Arka planda okunmaya başlanmış önbellekler (Preload): GetAsync okumayı beklemek yerine bunu alır
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Task<Dictionary<string, OrsTime>>> _preloaded = new();

        // Önbelleği arka planda okumaya başlar (açılışta graf kurulurken; yürüme önbelleği büyük)
        public void Preload(string profile) => _preloaded.GetOrAdd(profile, p => Task.Run(() => LoadCache(p)));

        // pairs: (başlangıç, varış) konumları. Dönen sözlükte önbellekte / ORS'de cevabı olan her çift var;
        // kota biter ya da servis cevap vermezse eksik çiftler eksik kalır (bir sonraki açılışta sorulur).
        public async Task<Dictionary<(StationPoint From, StationPoint To), OrsTime>> GetAsync(string profile,
            IReadOnlyCollection<(StationPoint From, StationPoint To)> pairs)
        {
            var cache = _preloaded.TryRemove(profile, out var loading) ? await loading : LoadCache(profile);
            var missing = ToAsk(pairs, cache, DateTime.Now);

            if (missing.Count > 0 && !HasKey)
                logger.LogWarning("OpenRouteService anahtarı yok (User Secrets: OpenRouteService:ApiKey); {Count} durak çiftinin {Profile} süresi sorulamadı",
                    missing.Count, profile);
            else if (missing.Count > 0)
                await AskAsync(profile, missing, cache);

            var needed = pairs.Select(p => Key(p.From, p.To)).ToHashSet();
            var dropped = cache.Where(kv => DateTime.Now - kv.Value.AskedAt > DropAfter && !needed.Contains(kv.Key)).Select(kv => kv.Key).ToList();
            if (dropped.Count > 0)
            {
                foreach (var k in dropped)
                    cache.Remove(k);
                SaveCache(profile, cache);
            }

            var result = new Dictionary<(StationPoint, StationPoint), OrsTime>();
            foreach (var p in pairs)
                if (cache.TryGetValue(Key(p.From, p.To), out var w))
                    result[p] = w;
            return result;
        }

        // Önbelleğe yazmadan tek matrix sorgusu (sources × targets ≤ MaxRoutesPerRequest). Anahtar yoksa ya da cevap
        // alınamazsa boş sözlük.
        public async Task<Dictionary<(StationPoint From, StationPoint To), OrsTime>> AskDirectAsync(string profile,
            List<StationPoint> sources, List<StationPoint> targets)
        {
            var result = new Dictionary<(StationPoint, StationPoint), OrsTime>();
            if (!HasKey || sources.Count == 0 || targets.Count == 0)
                return result;
            var client = httpClientFactory.CreateClient(HttpClientName);
            client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", configuration["OpenRouteService:ApiKey"]);
            var answer = await SendAsync(client, profile, sources, targets);
            if (answer == null)
                return result;
            var (durations, distances) = answer.Value;
            for (int i = 0; i < sources.Count; i++)
                for (int j = 0; j < targets.Count; j++)
                    result[(sources[i], targets[j])] = new OrsTime(durations[i][j], distances[i][j], DateTime.Now);
            return result;
        }

        // Sorulacak çiftler: önbellekte hiç olmayanların hepsi, eskimişlerden en eski RefreshPerRun tanesi
        internal static List<(StationPoint From, StationPoint To)> ToAsk(IEnumerable<(StationPoint From, StationPoint To)> pairs,
                                                                         IReadOnlyDictionary<string, OrsTime> cache, DateTime now)
        {
            var absent = new List<(StationPoint, StationPoint)>();
            var stale = new List<((StationPoint, StationPoint) Pair, DateTime AskedAt)>();
            foreach (var p in pairs)
            {
                if (!cache.TryGetValue(Key(p.From, p.To), out var w))
                    absent.Add(p);
                else if (now - w.AskedAt > MaxAge)
                    stale.Add((p, w.AskedAt));
            }
            return absent.Concat(stale.OrderBy(s => s.AskedAt).Take(RefreshPerRun).Select(s => s.Pair)).ToList();
        }

        // Aynı kaynaktan çıkan sorular birlikte; bir sorgudaki kaynak × hedef sayısı sınırı aşmaz.
        // Bir kaynağın hedefleri sınırı tek başına aşarsa hedefleri bölünür.
        internal static List<(List<StationPoint> Sources, List<StationPoint> Targets)> Batches(
            IEnumerable<(StationPoint From, StationPoint To)> pairs, int max = MaxRoutesPerRequest)
        {
            var batches = new List<(List<StationPoint>, List<StationPoint>)>();
            // Konuma göre sırala: yakın kaynakların hedefleri büyük ölçüde ortak, sorgu boşa harcanmaz
            var bySource = pairs.GroupBy(p => p.From)
                .OrderBy(g => Math.Round(g.Key.Lat, 2)).ThenBy(g => g.Key.Lon)
                .Select(g => (Source: g.Key, Targets: g.Select(p => p.To).Distinct().ToList()));

            var sources = new List<StationPoint>();
            var targets = new HashSet<StationPoint>();
            foreach (var (source, own) in bySource)
            {
                foreach (var chunk in own.Chunk(max))
                {
                    int newTargets = targets.Count + chunk.Count(t => !targets.Contains(t));
                    if (sources.Count > 0 && (sources.Count + 1) * newTargets > max)
                    {
                        batches.Add((sources, targets.ToList()));
                        sources = new();
                        targets = new();
                    }
                    sources.Add(source);
                    targets.UnionWith(chunk);
                }
            }
            if (sources.Count > 0)
                batches.Add((sources, targets.ToList()));
            return batches;
        }

        private async Task AskAsync(string profile, List<(StationPoint From, StationPoint To)> missing, Dictionary<string, OrsTime> cache)
        {
            var batches = Batches(missing);
            var wanted = missing.Select(p => Key(p.From, p.To)).ToHashSet();   // sorgudaki diğer çiftler saklanmaz (dosya şişmesin)
            logger.LogInformation("OpenRouteService'e {Profile} süreleri soruluyor: {Pairs} durak çifti, {Requests} sorgu (ilk açılışta birkaç dakika sürebilir)",
                profile, missing.Count, batches.Count);

            var client = httpClientFactory.CreateClient(HttpClientName);
            client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", configuration["OpenRouteService:ApiKey"]);
            int done = 0;
            try
            {
                foreach (var (sources, targets) in batches)
                {
                    var answer = await SendAsync(client, profile, sources, targets);
                    if (answer == null)
                        break;   // kota bitti ya da servis cevap vermiyor: kalanlar sonraki açılışta

                    var (durations, distances) = answer.Value;
                    for (int i = 0; i < sources.Count; i++)
                        for (int j = 0; j < targets.Count; j++)
                            if (wanted.Contains(Key(sources[i], targets[j])))
                                cache[Key(sources[i], targets[j])] = new OrsTime(durations[i][j], distances[i][j], DateTime.Now);

                    if (++done % 25 == 0)
                    {
                        logger.LogInformation("OpenRouteService {Profile}: {Done}/{Total} sorgu", profile, done, batches.Count);
                        SaveCache(profile, cache);   // yarıda kesilirse sorulanlar kaybolmasın
                    }
                }
            }
            finally
            {
                SaveCache(profile, cache);
            }
            if (done < batches.Count)
                logger.LogWarning("OpenRouteService {Profile} süreleri yarım kaldı ({Done}/{Total} sorgu); kalanlar bir sonraki açılışta sorulacak",
                    profile, done, batches.Count);
        }

        // Tek matrix sorgusu. Dakikalık sınıra takılırsa bekleyip yeniden dener; günlük kota bittiyse null.
        private async Task<(double?[][] Durations, double?[][] Distances)?> SendAsync(HttpClient client, string profile, List<StationPoint> sources,
                                                                                     List<StationPoint> targets)
        {
            var locations = sources.Concat(targets).Select(p => new[] { p.Lon, p.Lat }).ToList();
            var body = new
            {
                locations,
                sources = Enumerable.Range(0, sources.Count),
                destinations = Enumerable.Range(sources.Count, targets.Count),
                metrics = new[] { "duration", "distance" }
            };

            for (int attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    using var response = await client.PostAsJsonAsync(Url + profile, body);
                    if (response.StatusCode == HttpStatusCode.TooManyRequests)
                    {
                        if (response.Headers.TryGetValues("X-Ratelimit-Remaining", out var left) && left.First() == "0")
                        {
                            logger.LogWarning("OpenRouteService günlük kotası bitti");
                            return null;
                        }
                        await Task.Delay(TimeSpan.FromSeconds(60));   // dakikalık sınır
                        continue;
                    }
                    if (!response.IsSuccessStatusCode)
                    {
                        logger.LogWarning("OpenRouteService {Status}: {Body}", (int)response.StatusCode,
                            Short(await response.Content.ReadAsStringAsync()));
                        return null;
                    }
                    var matrix = await response.Content.ReadFromJsonAsync<MatrixResponse>();
                    return (matrix!.Durations, matrix.Distances);
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
                {
                    logger.LogWarning("OpenRouteService'e ulaşılamadı ({Attempt}/3): {Message}", attempt, ex.Message);
                }
            }
            return null;
        }

        private Dictionary<string, OrsTime> LoadCache(string profile)
        {
            try
            {
                if (File.Exists(CacheFile(profile)))
                    return JsonSerializer.Deserialize<Dictionary<string, OrsTime>>(File.ReadAllText(CacheFile(profile))) ?? new();
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                logger.LogWarning("OpenRouteService {Profile} önbelleği okunamadı, yeniden sorulacak: {Message}", profile, ex.Message);
            }
            return new();
        }

        // Dosya o an başka bir programca tutuluyorsa (virüs tarayıcı) birkaç kez denenir; olmazsa uygulama çökmez,
        // cevaplar bellekte kullanılır, dosyaya bir sonraki kayıtta yazılır
        private void SaveCache(string profile, Dictionary<string, OrsTime> cache)
        {
            string file = CacheFile(profile);
            string temp = file + ".yaziliyor";
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    File.WriteAllText(temp, JsonSerializer.Serialize(cache));
                    File.Move(temp, file, overwrite: true);
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (attempt == 3)
                    {
                        logger.LogWarning("OpenRouteService {Profile} önbelleği diske yazılamadı: {Message}", profile, ex.Message);
                        return;
                    }
                    Thread.Sleep(500 * attempt);
                }
            }
        }

        private static string Short(string text) => text.Length > 300 ? text[..300] : text;

        // Konum ~1 m hassasiyetle: durağın adı değişse de aynı yer aynı cevabı kullanır
        internal static string Key(StationPoint a, StationPoint b) =>
            FormattableString.Invariant($"{a.Lat:0.00000},{a.Lon:0.00000}>{b.Lat:0.00000},{b.Lon:0.00000}");

        private record MatrixResponse(
            [property: System.Text.Json.Serialization.JsonPropertyName("durations")] double?[][] Durations,
            [property: System.Text.Json.Serialization.JsonPropertyName("distances")] double?[][] Distances);
    }
}
