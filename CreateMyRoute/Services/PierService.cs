// ============================================================
// PierService.cs — Şehir Hatları iskelelerinin konumları (İBB Açık Veri)
// İçindekiler:
//   - LoadAsync: günde bir indirilir, diskte saklanır; indirilemezse diskteki son dosya
//   - Parse: KML'deki iskele noktaları ("EMİNÖNÜ-2" → "Eminönü")
//   - Locate: graftaki iskele duraklarının konumu (aynı adlı iskelelerin ortası)
// ============================================================
// Veri seti: istanbul-sehir-hatlari-iskeleleri (KML). Vapur seferlerinin durakları (iskeleler) CSV'den geliyor ve
// konumları yoktu: otobüs durağıyla sadece ad tuttuğu için birleşiyor, yürüme bağlantısı kurulamıyordu.
// Konum bilinince otobüs / minibüs durağı iskeleyle konuma göre birleşir (400 m), iskeleden yürüme bağlantısı kurulur.
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CreateMyRoute.DataStructures;

namespace CreateMyRoute.Services
{
    public class PierService(IHttpClientFactory httpClientFactory, IWebHostEnvironment env, ILogger<PierService> logger)
    {
        public const string HttpClientName = "IbbPiers";

        private const string DatasetUrl = "https://data.ibb.gov.tr/api/3/action/package_show?id=istanbul-sehir-hatlari-iskeleleri";

        private const int DownloadAttempts = 4;

        private static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

        private static readonly Regex Placemark = new(@"<Placemark[^>]*>(.*?)</Placemark>", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex Name = new(@"<name>\s*(.*?)\s*</name>", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex Coordinates = new(@"<coordinates>\s*([^<]+?)\s*</coordinates>", RegexOptions.Compiled);

        // "EMİNÖNÜ-2" → aynı yerin ikinci iskelesi
        private static readonly Regex Number = new(@"-\d+$", RegexOptions.Compiled);

        private string CacheFile => Path.Combine(env.ContentRootPath, "App_Data", "iskeleler.kml");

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

        internal static List<StationPoint> Parse(string kml)
        {
            var result = new List<StationPoint>();
            foreach (Match m in Placemark.Matches(kml))
            {
                var name = Name.Match(m.Groups[1].Value);
                var xy = Coordinates.Match(m.Groups[1].Value);
                if (!name.Success || !xy.Success)
                    continue;
                var parts = xy.Groups[1].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)[0].Split(',');   // ilk nokta: boylam,enlem
                if (parts.Length < 2 || !double.TryParse(parts[0], CultureInfo.InvariantCulture, out var lon)
                                     || !double.TryParse(parts[1], CultureInfo.InvariantCulture, out var lat))
                    continue;
                string clean = Number.Replace(name.Groups[1].Value.Trim(), "");
                result.Add(new StationPoint(IettGtfsService.TitleCase(clean), "Vapur", lat, lon));
            }
            return result;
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

        private static string Key(string name) => RailNetworkBuilder.Norm(name);   // harf ve rakam: boşluk, tire yok

        private async Task DownloadAsync()
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            using var info = JsonDocument.Parse(await GetWithRetryAsync(client, DatasetUrl));
            string url = info.RootElement.GetProperty("result").GetProperty("resources").EnumerateArray()
                .Select(r => r.GetProperty("url").GetString() ?? "")
                .FirstOrDefault(u => u.EndsWith(".kml", StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException("İskele veri setinde KML yok");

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
