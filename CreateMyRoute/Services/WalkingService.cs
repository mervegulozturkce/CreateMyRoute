// ============================================================
// WalkingService.cs — duraklar arası yürüme süreleri (OpenRouteService, gerçek yaya yolları)
// İçindekiler:
//   - WalkTime: iki nokta arası yürüme süresi ve mesafesi (ORS'nin cevabı), sorulduğu tarih
//   - GetAsync: istenen çiftler önbellekte yoksa ya da eskiyse ORS matrix servisine sorulur, önbellek güncellenir
//   - Batches: soruların ORS'nin sorgu başına 3500 süre sınırına göre gruplanması
// ============================================================
// Kaynak: OpenRouteService (HeiGIT), foot-walking profili, OpenStreetMap yaya yolları.
// Anahtar User Secrets'ta: "OpenRouteService:ApiKey". Yoksa yürüme bağlantısı eklenmez (tahmin yapılmaz).
// Ücretsiz planın sınırı günde 500 matrix sorgusu: sonuçlar App_Data/yurume.json'da saklanır, aynı çift tekrar sorulmaz.
// Sitede "© openrouteservice.org by HeiGIT | Harita verisi © OpenStreetMap katkıcıları" yazmak kullanım şartı (_Layout).
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace CreateMyRoute.Services
{
    // Seconds = null: ORS bu iki nokta arasında yaya yolu bulamadı (bağlantı eklenmez)
    public record WalkTime(double? Seconds, double? Meters, DateTime AskedAt);

    public class WalkingService(IHttpClientFactory httpClientFactory, IConfiguration configuration, IWebHostEnvironment env,
                                ILogger<WalkingService> logger)
    {
        public const string HttpClientName = "OpenRouteService";
        public const string Attribution = "© openrouteservice.org by HeiGIT | Harita verisi © OpenStreetMap katkıcıları";

        // Eski api.openrouteservice.org adresi Kasım 2026'da kapandı (410)
        private const string Url = "https://api.heigit.org/openrouteservice/v2/matrix/foot-walking";

        // ORS'nin sorgu başına sınırı: kaynak × hedef ≤ 3500
        internal const int MaxRoutesPerRequest = 3500;

        // Yaya yolları değişebilir (OSM güncellenir): bundan eski cevaplar yeniden sorulur
        private static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

        private string CacheFile => Path.Combine(env.ContentRootPath, "App_Data", "yurume.json");

        public bool HasKey => !string.IsNullOrWhiteSpace(configuration["OpenRouteService:ApiKey"]);

        // pairs: (başlangıç, varış) konumları. Dönen sözlükte önbellekte / ORS'de cevabı olan her çift var;
        // kota biter ya da servis cevap vermezse eksik çiftler eksik kalır (bir sonraki açılışta sorulur).
        public async Task<Dictionary<(StationPoint From, StationPoint To), WalkTime>> GetAsync(
            IReadOnlyCollection<(StationPoint From, StationPoint To)> pairs)
        {
            var cache = LoadCache();
            var missing = pairs.Where(p => !cache.TryGetValue(Key(p.From, p.To), out var w) || DateTime.Now - w.AskedAt > MaxAge).ToList();

            if (missing.Count > 0 && !HasKey)
                logger.LogWarning("OpenRouteService anahtarı yok (User Secrets: OpenRouteService:ApiKey); {Count} durak çiftinin yürüme süresi sorulamadı",
                    missing.Count);
            else if (missing.Count > 0)
                await AskAsync(missing, cache);

            // Artık istenmeyen kayıtlar (kaldırılan duraklar, eski sürümün fazladan sakladıkları) dosyadan atılır
            var needed = pairs.Select(p => Key(p.From, p.To)).ToHashSet();
            if (cache.Keys.Any(k => !needed.Contains(k)))
            {
                foreach (var k in cache.Keys.Where(k => !needed.Contains(k)).ToList())
                    cache.Remove(k);
                SaveCache(cache);
            }

            var result = new Dictionary<(StationPoint, StationPoint), WalkTime>();
            foreach (var p in pairs)
                if (cache.TryGetValue(Key(p.From, p.To), out var w))
                    result[p] = w;
            return result;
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

        private async Task AskAsync(List<(StationPoint From, StationPoint To)> missing, Dictionary<string, WalkTime> cache)
        {
            var batches = Batches(missing);
            var wanted = missing.Select(p => Key(p.From, p.To)).ToHashSet();   // sorgudaki diğer çiftler saklanmaz (dosya şişmesin)
            logger.LogInformation("Yürüme süreleri OpenRouteService'e soruluyor: {Pairs} durak çifti, {Requests} sorgu (ilk açılışta birkaç dakika sürebilir)",
                missing.Count, batches.Count);

            var client = httpClientFactory.CreateClient(HttpClientName);
            client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", configuration["OpenRouteService:ApiKey"]);
            int done = 0;
            try
            {
                foreach (var (sources, targets) in batches)
                {
                    var answer = await SendAsync(client, sources, targets);
                    if (answer == null)
                        break;   // kota bitti ya da servis cevap vermiyor: kalanlar sonraki açılışta

                    var (durations, distances) = answer.Value;
                    for (int i = 0; i < sources.Count; i++)
                        for (int j = 0; j < targets.Count; j++)
                            if (wanted.Contains(Key(sources[i], targets[j])))
                                cache[Key(sources[i], targets[j])] = new WalkTime(durations[i][j], distances[i][j], DateTime.Now);

                    if (++done % 25 == 0)
                    {
                        logger.LogInformation("Yürüme süreleri: {Done}/{Total} sorgu", done, batches.Count);
                        SaveCache(cache);   // yarıda kesilirse sorulanlar kaybolmasın
                    }
                }
            }
            finally
            {
                SaveCache(cache);
            }
            if (done < batches.Count)
                logger.LogWarning("Yürüme süreleri yarım kaldı ({Done}/{Total} sorgu); kalanlar bir sonraki açılışta sorulacak", done, batches.Count);
        }

        // Tek matrix sorgusu. Dakikalık sınıra takılırsa bekleyip yeniden dener; günlük kota bittiyse null.
        private async Task<(double?[][] Durations, double?[][] Distances)?> SendAsync(HttpClient client, List<StationPoint> sources,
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
                    using var response = await client.PostAsJsonAsync(Url, body);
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

        private Dictionary<string, WalkTime> LoadCache()
        {
            try
            {
                if (File.Exists(CacheFile))
                    return JsonSerializer.Deserialize<Dictionary<string, WalkTime>>(File.ReadAllText(CacheFile)) ?? new();
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                logger.LogWarning("Yürüme önbelleği okunamadı, yeniden sorulacak: {Message}", ex.Message);
            }
            return new();
        }

        private void SaveCache(Dictionary<string, WalkTime> cache)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CacheFile)!);
            string temp = CacheFile + ".yaziliyor";
            File.WriteAllText(temp, JsonSerializer.Serialize(cache));
            File.Move(temp, CacheFile, overwrite: true);
        }

        private static string Short(string text) => text.Length > 300 ? text[..300] : text;

        // Konum ~1 m hassasiyetle: durağın adı değişse de aynı yer aynı cevabı kullanır
        private static string Key(StationPoint a, StationPoint b) =>
            FormattableString.Invariant($"{a.Lat:0.00000},{a.Lon:0.00000}>{b.Lat:0.00000},{b.Lon:0.00000}");

        private record MatrixResponse(
            [property: System.Text.Json.Serialization.JsonPropertyName("durations")] double?[][] Durations,
            [property: System.Text.Json.Serialization.JsonPropertyName("distances")] double?[][] Distances);
    }
}
