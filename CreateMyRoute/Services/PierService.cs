// ============================================================
// PierService.cs — İstanbul'daki iskelelerin konumları (İBB Açık Veri)
// İçindekiler:
//   - LoadAsync: günde bir indirilir, diskte saklanır; indirilemezse diskteki son dosya
//   - Parse: GeoJSON'daki iskele noktaları, işletme adı atılır ("Beşiktaş ŞH. (Barbaros)" → "Beşiktaş")
//   - Locate: graftaki iskele duraklarının konumu (aynı adlı iskelelerin ortası)
// ============================================================
// Veri seti: deniz-ulasim-istasyonlari-vektor-verisi (GeoJSON, Kasım 2026): Şehir Hatları, İDO, Turyol, Dentur vb.
// bütün işletmelerin iskeleleri. Aynı adlı yerde Şehir Hatları iskelesi varsa o alınır (tarife Şehir Hatları'nın);
// yoksa diğer işletmelerinki (Pendik ve Tuzla seferleri İDO iskelelerinden yapılır). Arabalı vapur / feribot iskeleleri alınmaz.
// Konum bilinince otobüs / minibüs durağı iskeleyle konuma göre birleşir (400 m), iskeleden yürüme bağlantısı kurulur.
using System.Text.Json;
using System.Text.RegularExpressions;
using CreateMyRoute.DataStructures;

namespace CreateMyRoute.Services
{
    public class PierService(IHttpClientFactory httpClientFactory, IWebHostEnvironment env, ILogger<PierService> logger)
    {
        public const string HttpClientName = "IbbPiers";

        private const string DatasetUrl = "https://data.ibb.gov.tr/api/3/action/package_show?id=deniz-ulasim-istasyonlari-vektor-verisi";
        private const string SehirHatlari = "ŞH";

        private const int DownloadAttempts = 4;

        private static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

        // "Beşiktaş ŞH.", "Pendik İDO", "Büyükada Mavi Marmara" → ad ve işletme
        private static readonly Regex Operator = new(@"^(.*?)\s+(ŞH\.?|İDO|Turyol|Dentur|Prenstur|Mavi Marmara|BUDO|Beyden|Seyrüsefa)$", RegexOptions.Compiled);
        private static readonly Regex Note = new(@"\s*\(.*?\)", RegexOptions.Compiled);   // "(Barbaros)", "(Eski)"
        private static readonly Regex CarFerry = new(@"Arabalı|Feribot", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Verideki ad → tarifedeki ad
        private static readonly Dictionary<string, string> Aliases = new() { ["Eyüp"] = "Eyüpsultan" };

        private string CacheFile => Path.Combine(env.ContentRootPath, "App_Data", "iskeleler.geojson");

        // İskele noktaları; indirilemezse diskteki son dosya; o da yoksa boş liste
        public async Task<List<StationPoint>> LoadAsync()
        {
            DateTime? stamp = File.Exists(CacheFile) ? File.GetLastWriteTime(CacheFile) : null;
            if (stamp == null || DateTime.Now - stamp > MaxAge)
            {
                try
                {
                    await DownloadAsync();
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or IOException)
                {
                    logger.LogWarning(stamp == null
                        ? "İBB iskele konumları indirilemedi ve diskte yok: {Reason}"
                        : "İBB iskele konumları indirilemedi ({Reason}); diskteki son dosya kullanılıyor", e.GetBaseException().Message);
                }
            }
            return File.Exists(CacheFile) ? Parse(await File.ReadAllTextAsync(CacheFile)) : new List<StationPoint>();
        }

        // Aynı adlı yerde Şehir Hatları iskelesi varsa sadece onlar; yoksa diğer işletmelerinkiler
        internal static List<StationPoint> Parse(string geoJson)
        {
            using var doc = JsonDocument.Parse(geoJson);
            var all = new List<(StationPoint Point, bool SehirHatlari)>();
            foreach (var feature in doc.RootElement.GetProperty("features").EnumerateArray())
            {
                string raw = feature.GetProperty("properties").TryGetProperty("ISKELE_AD", out var n) ? n.GetString() ?? "" : "";
                var geometry = feature.GetProperty("geometry");
                if (raw == "" || CarFerry.IsMatch(raw) || geometry.ValueKind != JsonValueKind.Object
                    || geometry.GetProperty("type").GetString() != "Point")
                    continue;
                var m = Operator.Match(Note.Replace(raw, "").Trim());
                string name = m.Success ? m.Groups[1].Value : Note.Replace(raw, "").Trim();
                name = Aliases.GetValueOrDefault(name, name);
                var xy = geometry.GetProperty("coordinates");   // [boylam, enlem]
                all.Add((new StationPoint(name, "Vapur", xy[1].GetDouble(), xy[0].GetDouble()), m.Success && m.Groups[2].Value.StartsWith(SehirHatlari)));
            }
            return all.GroupBy(p => Key(p.Point.Name))
                .SelectMany(g => g.Any(p => p.SehirHatlari) ? g.Where(p => p.SehirHatlari) : g)
                .Select(p => p.Point).ToList();
        }

        // Graftaki iskelelerin (vapur bağlantısı olan durakların) konumu: aynı adlı iskele noktalarının ortası.
        // Ad boşluksuz karşılaştırılır ("Eyüp Sultan" = "Eyüpsultan"). Bulunamayan iskele listede yer almaz.
        public static Dictionary<string, StationPoint> Locate(Graph graph, IEnumerable<StationPoint> piers)
        {
            var byName = piers.GroupBy(p => Key(p.Name)).ToDictionary(g => g.Key, g => g.ToList());
            var result = new Dictionary<string, StationPoint>();
            foreach (var stop in PierStops(graph))
                if (byName.TryGetValue(Key(stop), out var points))
                    result[stop] = new StationPoint(stop, "Vapur", points.Average(p => p.Lat), points.Average(p => p.Lon));
            return result;
        }

        public static List<string> PierStops(Graph graph) =>
            graph.Stops.Where(s => graph.GetNeighbors(s).Any(c => c.Vehicle == "Vapur")).Order().ToList();

        // Harf ve rakam (boşluk, tire yok); "Bostancı İskelesi" (aynı adlı uzak istasyondan ayrılan iskele) = "BOSTANCI"
        private static string Key(string name) => FerryNetworkBuilder.Key(name);

        private async Task DownloadAsync()
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            using var info = JsonDocument.Parse(await GetWithRetryAsync(client, DatasetUrl));
            string url = info.RootElement.GetProperty("result").GetProperty("resources").EnumerateArray()
                .Select(r => r.GetProperty("url").GetString() ?? "")
                .FirstOrDefault(u => u.EndsWith(".geojson", StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException("İskele veri setinde GeoJSON yok");

            Directory.CreateDirectory(Path.GetDirectoryName(CacheFile)!);
            string temp = CacheFile + ".indiriliyor";
            await File.WriteAllTextAsync(temp, await GetWithRetryAsync(client, url));
            File.Move(temp, CacheFile, overwrite: true);
        }

        // İBB sunucusu indirmeyi ara sıra yarıda kesiyor ("Error while copying content to a stream"); birkaç kez denenir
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
