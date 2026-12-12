// ============================================================
// CarRouteService.cs — arabayla gidilecek yol (OpenRouteService yol tarifi, driving-car)
// İçindekiler:
//   - CarRoute: yolun çizgisi ([enlem, boylam] noktaları), trafiksiz süre ve mesafe, sorulduğu tarih
//   - GetAsync: önbellekte yoksa ya da 30 günden eskiyse ORS'ye sorar (bir arama = en fazla 1 sorgu)
//   - Parse: ORS'nin GeoJSON cevabını okur
// ============================================================
// Kaynak: OpenRouteService (HeiGIT) directions, OpenStreetMap yolları. Süre trafiksizdir (yol türü / hız sınırı);
// sayfa İBB trafik indeksiyle çarpar (TrafficStatus.FreeFlowFactor, minibüsle aynı). Park yeri arama, otoyol /
// köprü ücreti ve trafik ışıklarında bekleme ayrıca bilinmez.
// Kota: directions günde 2000 sorgu (matrix'in 500'lük kotasından ayrı). Cevaplar App_Data/araba-rota.json'da
// saklanır; aynı başlangıç–varış (5 ondalık konum, ~1 m) 30 gün yeniden sorulmaz. Anahtar yoksa null (tahmin konmaz).
using System.Net.Http.Json;
using System.Text.Json;

namespace CreateMyRoute.Services
{
    public record CarRoute(double Seconds, double Meters, List<double[]> Points, DateTime AskedAt);

    public class CarRouteService(IHttpClientFactory httpClientFactory, IConfiguration configuration, IWebHostEnvironment env,
                                 ILogger<CarRouteService> logger)
    {
        private const string Url = "https://api.heigit.org/openrouteservice/v2/directions/driving-car/geojson";

        private readonly SemaphoreSlim _lock = new(1, 1);
        private Dictionary<string, CarRoute>? _cache;

        private string CacheFile => Path.Combine(env.ContentRootPath, "App_Data", "araba-rota.json");

        // Başlangıçtan varışa arabayla yol; anahtar yoksa, ORS yol bulamazsa ya da cevap vermezse null
        public async Task<CarRoute?> GetAsync((double Lat, double Lon) from, (double Lat, double Lon) to)
        {
            string key = Key(from, to);
            await _lock.WaitAsync();
            try
            {
                _cache ??= LoadCache();
                if (_cache.TryGetValue(key, out var cached) && DateTime.Now - cached.AskedAt <= OrsMatrixService.MaxAge)
                    return cached;
                if (string.IsNullOrWhiteSpace(configuration["OpenRouteService:ApiKey"]))
                    return cached;   // eski cevap varsa o, yoksa null

                var asked = await AskAsync(from, to);
                if (asked == null)
                    return cached;   // servis cevap vermedi: eski cevap (varsa) kullanılır
                _cache[key] = asked;
                SaveCache();
                return asked;
            }
            finally
            {
                _lock.Release();
            }
        }

        // ORS GeoJSON cevabı: ilk yolun koordinatları ([boylam, enlem] → [enlem, boylam]), süre (sn) ve mesafe (m)
        internal static CarRoute? Parse(JsonElement root, DateTime askedAt)
        {
            if (!root.TryGetProperty("features", out var features) || features.GetArrayLength() == 0)
                return null;
            var feature = features[0];
            var summary = feature.GetProperty("properties").GetProperty("summary");
            var points = feature.GetProperty("geometry").GetProperty("coordinates").EnumerateArray()
                .Select(c => new[] { Math.Round(c[1].GetDouble(), 5), Math.Round(c[0].GetDouble(), 5) })
                .ToList();
            double seconds = summary.TryGetProperty("duration", out var d) ? d.GetDouble() : 0;
            double meters = summary.TryGetProperty("distance", out var m) ? m.GetDouble() : 0;
            return points.Count < 2 ? null : new CarRoute(seconds, meters, points, askedAt);
        }

        internal static string Key((double Lat, double Lon) from, (double Lat, double Lon) to) =>
            FormattableString.Invariant($"{from.Lat:F5},{from.Lon:F5}|{to.Lat:F5},{to.Lon:F5}");

        private async Task<CarRoute?> AskAsync((double Lat, double Lon) from, (double Lat, double Lon) to)
        {
            var client = httpClientFactory.CreateClient(OrsMatrixService.HttpClientName);
            client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", configuration["OpenRouteService:ApiKey"]);
            var body = new { coordinates = new[] { new[] { from.Lon, from.Lat }, new[] { to.Lon, to.Lat } } };
            try
            {
                // Ortak istemci yalnızca application/json kabul ediyor; GeoJSON cevabı application/geo+json (yoksa 406)
                using var request = new HttpRequestMessage(HttpMethod.Post, Url) { Content = JsonContent.Create(body) };
                request.Headers.Accept.Clear();
                request.Headers.Accept.ParseAdd("application/geo+json");
                request.Headers.Accept.ParseAdd("application/json");
                using var response = await client.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    string text = await response.Content.ReadAsStringAsync();
                    logger.LogWarning("OpenRouteService araba yolu {Status}: {Body}", (int)response.StatusCode, text.Length > 300 ? text[..300] : text);
                    return null;
                }
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                return Parse(doc.RootElement, DateTime.Now);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException
                                           or InvalidOperationException)
            {
                logger.LogWarning("OpenRouteService araba yolu alınamadı: {Message}", ex.Message);
                return null;
            }
        }

        private Dictionary<string, CarRoute> LoadCache()
        {
            try
            {
                if (File.Exists(CacheFile))
                    return JsonSerializer.Deserialize<Dictionary<string, CarRoute>>(File.ReadAllText(CacheFile)) ?? new();
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                logger.LogWarning("Araba yolu önbelleği okunamadı, yeniden sorulacak: {Message}", ex.Message);
            }
            return new();
        }

        private void SaveCache()
        {
            try
            {
                File.WriteAllText(CacheFile, JsonSerializer.Serialize(_cache));
            }
            catch (IOException ex)
            {
                logger.LogWarning("Araba yolu önbelleği yazılamadı: {Message}", ex.Message);
            }
        }
    }
}
