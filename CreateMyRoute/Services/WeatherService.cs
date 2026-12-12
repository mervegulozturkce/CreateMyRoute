// ============================================================
// WeatherService.cs — yola çıkış saatinde hava durumu (Open-Meteo)
// İçindekiler:
//   - WeatherHour: o saatin sıcaklığı, hava kodu, yağış olasılığı / miktarı, rüzgâr ve hamle
//   - Describe: WMO hava kodunun Türkçesi ve simgesi
//   - GetAsync: bir konumun o saatteki tahmini (30 dk önbellek)
//   - Parse: Open-Meteo cevabından istenen saat
// ============================================================
// Kaynak: Open-Meteo (https://open-meteo.com, CC BY 4.0; ulusal meteoroloji servislerinin modelleri), anahtarsız.
// Meteoroloji Genel Müdürlüğü'nün (MGM) servisi dışarıdan istekleri reddediyor ("Not allowed by MGM"); tarayıcı
// taklidiyle aşılmadı. Saatlik tahmin, en fazla 16 gün sonrası; daha ilerisi için null.
using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;

namespace CreateMyRoute.Services
{
    public record WeatherHour(DateTime Time, double Temperature, int Code, int? RainChance, double Precipitation, double Wind, double Gusts)
    {
        public (string Icon, string Text) Description => WeatherService.Describe(Code);
        public bool Rainy => Precipitation >= 0.2 || RainChance >= 50 || Code is >= 51 and <= 67 or >= 80 and <= 82 or >= 95;
        public bool Snowy => Code is >= 71 and <= 77 or 85 or 86;
        // Sert rüzgâr eşiği bizim seçimimiz (resmî değil): hamle 50 km/sa üstü
        public bool Windy => Gusts >= WeatherService.WindyGustKmh;
    }

    public class WeatherService(IHttpClientFactory httpClientFactory, ILogger<WeatherService> logger)
    {
        public const string HttpClientName = "OpenMeteo";
        public const double WindyGustKmh = 50;
        private const string Url = "https://api.open-meteo.com/v1/forecast";
        private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(30);

        private readonly ConcurrentDictionary<string, (DateTime At, string Json)> _cache = new();

        // Konumun (lat, lon) at saatindeki tahmini; servis cevap vermezse ya da tarih çok ileriyse null
        public async Task<WeatherHour?> GetAsync(double lat, double lon, DateTime at)
        {
            if (at.Date > DateTime.Today.AddDays(15) || at.Date < DateTime.Today.AddDays(-1))
                return null;
            string date = at.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string key = FormattableString.Invariant($"{lat:F2},{lon:F2},{date}");   // ~1 km
            try
            {
                if (!_cache.TryGetValue(key, out var hit) || DateTime.Now - hit.At > CacheFor)
                {
                    string url = FormattableString.Invariant(
                        $"{Url}?latitude={lat:F4}&longitude={lon:F4}&hourly=temperature_2m,weather_code,precipitation_probability,precipitation,wind_speed_10m,wind_gusts_10m&timezone=Europe%2FIstanbul&start_date={date}&end_date={date}");
                    var client = httpClientFactory.CreateClient(HttpClientName);
                    hit = (DateTime.Now, await client.GetStringAsync(url));
                    _cache[key] = hit;
                }
                using var doc = JsonDocument.Parse(hit.Json);
                return Parse(doc.RootElement, at);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                logger.LogWarning("Hava durumu alınamadı (Open-Meteo): {Message}", ex.Message);
                return null;
            }
        }

        // Saatlik tahminden at'in saati
        internal static WeatherHour? Parse(JsonElement root, DateTime at)
        {
            var hourly = root.GetProperty("hourly");
            var times = hourly.GetProperty("time").EnumerateArray().Select(t => t.GetString()).ToList();
            string wanted = at.ToString("yyyy-MM-dd'T'HH':00'", CultureInfo.InvariantCulture);
            int i = times.IndexOf(wanted);
            if (i < 0)
                return null;
            double Num(string name) => hourly.GetProperty(name)[i].ValueKind == JsonValueKind.Number ? hourly.GetProperty(name)[i].GetDouble() : 0;
            var chance = hourly.GetProperty("precipitation_probability")[i];
            return new WeatherHour(
                DateTime.Parse(times[i]!, CultureInfo.InvariantCulture),
                Num("temperature_2m"), (int)Num("weather_code"),
                chance.ValueKind == JsonValueKind.Number ? chance.GetInt32() : null,
                Num("precipitation"), Num("wind_speed_10m"), Num("wind_gusts_10m"));
        }

        // WMO hava kodları (Open-Meteo belgesindeki tablo)
        public static (string Icon, string Text) Describe(int code) => code switch
        {
            0 => ("☀️", "açık"),
            1 => ("🌤️", "çoğunlukla açık"),
            2 => ("⛅", "parçalı bulutlu"),
            3 => ("☁️", "kapalı"),
            45 or 48 => ("🌫️", "sisli"),
            51 or 53 or 55 => ("🌦️", "çisenti"),
            56 or 57 => ("🌧️", "donan çisenti"),
            61 => ("🌦️", "hafif yağmurlu"),
            63 => ("🌧️", "yağmurlu"),
            65 => ("🌧️", "kuvvetli yağmurlu"),
            66 or 67 => ("🌧️", "donan yağmur"),
            71 => ("🌨️", "hafif karlı"),
            73 => ("🌨️", "karlı"),
            75 => ("❄️", "yoğun karlı"),
            77 => ("🌨️", "kar taneli"),
            80 => ("🌦️", "hafif sağanak"),
            81 => ("🌧️", "sağanak"),
            82 => ("⛈️", "şiddetli sağanak"),
            85 or 86 => ("🌨️", "kar sağanağı"),
            95 => ("⛈️", "gök gürültülü fırtına"),
            96 or 99 => ("⛈️", "dolulu fırtına"),
            _ => ("🌡️", "bilinmiyor")
        };
    }
}
