// ============================================================
// PointAccessService.cs — adres ya da koordinattan rota: noktayı bulur, yakın duraklara yürüme süresini verir
// İçindekiler:
//   - MapPoint: arama kutusundaki "41.02570, 29.01352" ya da "41.02570, 29.01352 (Bağdat Cad. 5, Kadıköy)" yazısı
//   - GeocodeAsync: yazılan adres → nokta (OpenStreetMap Nominatim; önbellek App_Data/adresler.json)
//   - WalksAsync: noktadan yakın duraklara (ya da duraklardan noktaya) yaya yolu süresi (ORS; önbellek
//     App_Data/konum-yurume.json). Rotada evden ilk durağa ve son duraktan gidilecek yere yürüme böyle eklenir.
// ============================================================
// Kaynak: adres için OpenStreetMap Nominatim (kullanım kuralı: saniyede en fazla 1 istek, tanıtıcı User-Agent, sonuç
// önbellekte; OpenRouteService'in adres araması İstanbul'da cadde / kapı numarası bulamıyor, ilçe ortasını veriyordu).
// Yürüme süresi OpenRouteService (HeiGIT); anahtar yoksa noktadan yürüme eklenmez (yerine tahmin konmaz).
// Ücretsiz planda günde 500 matrix sorgusu (açılıştaki yenilemeyle ortak).
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CreateMyRoute.Services
{
    // Haritada bir nokta. Label: bulunan adres (yoksa koordinat gösterilir)
    public record MapPoint(double Lat, double Lon, string? Label = null)
    {
        // İstanbul il sınırını kapsayan dikdörtgen: dışındaki nokta kabul edilmez
        public const double MinLat = 40.75, MaxLat = 41.65, MinLon = 27.95, MaxLon = 29.95;

        private static readonly Regex Pattern =
            new(@"^\s*(\d{1,2}\.\d+)\s*[,;\s]\s*(\d{1,2}\.\d+)\s*(?:\((.+)\))?\s*$");

        // Kutuya yazılacak / adreste taşınacak biçim
        public string Text => Coordinates + (Label == null ? "" : $" ({Label})");

        // Graftaki geçici durak adı (gerçek durak adıyla karışmasın diye işaretli)
        public string NodeName => "📍 " + (Label ?? Coordinates);

        public string Coordinates => string.Create(CultureInfo.InvariantCulture, $"{Lat:0.00000}, {Lon:0.00000}");

        public StationPoint Point => new(NodeName, "", Lat, Lon);

        // "41.02570, 29.01352", "41.02570 29.01352", sonda parantez içinde adres olabilir. İstanbul dışı ya da biçimsiz: null
        public static MapPoint? Parse(string? text)
        {
            var m = Pattern.Match(text ?? "");
            if (!m.Success)
                return null;
            double lat = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            double lon = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            string? label = m.Groups[3].Success ? m.Groups[3].Value.Trim() : null;
            return InIstanbul(lat, lon) ? new MapPoint(lat, lon, string.IsNullOrEmpty(label) ? null : label) : null;
        }

        public static bool InIstanbul(double lat, double lon) => lat is >= MinLat and <= MaxLat && lon is >= MinLon and <= MaxLon;
    }

    public class PointAccessService(OrsMatrixService ors, StopLocations locations, IHttpClientFactory httpClientFactory,
                                    IConfiguration configuration, IWebHostEnvironment env, ILogger<PointAccessService> logger)
    {
        // Noktadan bu kadar uzaktaki (kuş uçuşu) duraklar sorulur; en yakın AccessStops tanesi (tek sorgu)
        public const double AccessMeters = 1000;
        public const int AccessStops = 40;
        // Evden durağa en uzun yürüme (bizim sınırımız, resmî değil): duraklar arası yürümedeki 10 dk'dan uzun,
        // çünkü evin yakınında durak olmayabilir (kuş uçuşu 1 km ≈ 15 dk)
        public const int MaxAccessSeconds = 15 * 60;

        private const string GeocodeUrl = "https://nominatim.openstreetmap.org/search";

        // Evin yeri sayılmayacak kadar geniş yerler (Nominatim addresstype): ilçe / mahalle ortası evin yeri değil
        private static readonly HashSet<string> CoarsePlaces = new()
        {
            "country", "state", "region", "province", "city", "town", "village", "county", "municipality", "district",
            "city_district", "borough", "suburb", "quarter", "neighbourhood", "hamlet", "isolated_dwelling", "postcode"
        };

        private readonly object _lock = new();
        private Dictionary<string, OrsTime>? _walks;
        private Dictionary<string, GeocodeAnswer>? _addresses;
        private readonly SemaphoreSlim _nominatimTurn = new(1, 1);   // Nominatim'e aynı anda tek istek, aralarında ≥ 1 sn
        private DateTime _lastNominatim = DateTime.MinValue;

        private string WalkFile => Path.Combine(env.ContentRootPath, "App_Data", "konum-yurume.json");
        private string AddressFile => Path.Combine(env.ContentRootPath, "App_Data", "adresler.json");

        // Yazılan adresi noktaya çevirir (İstanbul içinde; cadde / sokak, bina, kapı numarası, mekân, durak düzeyinde).
        // Bulunamazsa ya da yalnızca ilçe / mahalle bulunursa null. Nominatim kuralı: saniyede en fazla 1 istek.
        public async Task<MapPoint?> GeocodeAsync(string text)
        {
            string key = text.Trim().ToLowerInvariant();
            lock (_lock)
            {
                _addresses ??= Load<GeocodeAnswer>(AddressFile);
                if (_addresses.TryGetValue(key, out var known) && DateTime.Now - known.AskedAt < OrsMatrixService.MaxAge)
                    return known.Lat is double la && known.Lon is double lo ? new MapPoint(la, lo, known.Label) : null;
            }

            var query = new Dictionary<string, string>
            {
                ["q"] = text.Trim(),
                ["format"] = "jsonv2",
                ["limit"] = "1",
                ["countrycodes"] = "tr",
                ["accept-language"] = "tr",
                ["viewbox"] = string.Join(",", new[] { MapPoint.MinLon, MapPoint.MaxLat, MapPoint.MaxLon, MapPoint.MinLat }.Select(Invariant)),
                ["bounded"] = "1",   // yalnızca İstanbul kutusunun içi
            };
            string url = GeocodeUrl + "?" + string.Join("&", query.Select(q => $"{q.Key}={Uri.EscapeDataString(q.Value)}"));
            var client = httpClientFactory.CreateClient();
            client.DefaultRequestHeaders.UserAgent.ParseAdd("CreateMyRoute/1.0 (ders projesi)");
            GeocodeAnswer answer = new(null, null, null, DateTime.Now);
            await _nominatimTurn.WaitAsync();
            try
            {
                var wait = _lastNominatim + TimeSpan.FromSeconds(1.1) - DateTime.Now;
                if (wait > TimeSpan.Zero)
                    await Task.Delay(wait);
                using var response = await client.GetAsync(url);
                _lastNominatim = DateTime.Now;
                if (!response.IsSuccessStatusCode)
                {
                    logger.LogWarning("Nominatim adres araması {Status}: {Body}", (int)response.StatusCode,
                        Short(await response.Content.ReadAsStringAsync()));
                    return null;   // servis sorunu: önbelleğe "yok" yazılmaz
                }
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                var found = doc.RootElement.EnumerateArray().FirstOrDefault();
                if (found.ValueKind == JsonValueKind.Object)
                {
                    double lat = double.Parse(found.GetProperty("lat").GetString()!, CultureInfo.InvariantCulture);
                    double lon = double.Parse(found.GetProperty("lon").GetString()!, CultureInfo.InvariantCulture);
                    string? kind = found.TryGetProperty("addresstype", out var t) ? t.GetString() : null;
                    string label = Label(found.GetProperty("display_name").GetString() ?? "");
                    logger.LogInformation("Nominatim adres araması: \"{Text}\" → {Label} ({Kind})", text.Trim(), label, kind);
                    if (!CoarsePlaces.Contains(kind ?? "") && MapPoint.InIstanbul(lat, lon))
                        answer = new GeocodeAnswer(lat, lon, label == "" ? null : label, DateTime.Now);
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException
                                           or InvalidOperationException or FormatException)
            {
                logger.LogWarning("Nominatim adres araması yapılamadı: {Message}", ex.Message);
                return null;
            }
            finally
            {
                _nominatimTurn.Release();
            }
            lock (_lock)
            {
                _addresses![key] = answer;
                Save(AddressFile, _addresses);
            }
            return answer.Lat is double a && answer.Lon is double b ? new MapPoint(a, b, answer.Label) : null;
        }

        // Noktadan yakın duraklara (toPoint: duraklardan noktaya) yürüme süreleri, saniye (4 km/sa; en fazla
        // MaxAccessSeconds). Konumu bilinen duraklar arasından kuş uçuşu AccessMeters içindeki en yakın AccessStops tanesi.
        public async Task<List<(string Stop, int Seconds)>> WalksAsync(MapPoint point, bool toPoint)
        {
            var here = point.Point;
            var near = locations.All
                .Select(kv => new StationPoint(kv.Key, "", kv.Value.Lat, kv.Value.Lon))
                .Select(s => (Stop: s, Meters: s.MetersTo(here)))
                .Where(s => s.Meters <= AccessMeters)
                .OrderBy(s => s.Meters).Take(AccessStops)
                .Select(s => s.Stop).ToList();
            if (near.Count == 0)
                return new();

            (StationPoint From, StationPoint To) Pair(StationPoint stop) => toPoint ? (stop, here) : (here, stop);
            var known = new Dictionary<StationPoint, OrsTime>();
            var missing = new List<StationPoint>();
            lock (_lock)
            {
                _walks ??= Load<OrsTime>(WalkFile);
                foreach (var stop in near)
                {
                    var (a, b) = Pair(stop);
                    if (_walks.TryGetValue(OrsMatrixService.Key(a, b), out var w) && DateTime.Now - w.AskedAt < OrsMatrixService.MaxAge)
                        known[stop] = w;
                    else
                        missing.Add(stop);
                }
            }
            if (missing.Count > 0)
            {
                var asked = toPoint
                    ? await ors.AskDirectAsync(OrsMatrixService.Walking, missing, new List<StationPoint> { here })
                    : await ors.AskDirectAsync(OrsMatrixService.Walking, new List<StationPoint> { here }, missing);
                logger.LogInformation("OpenRouteService: {Point} ile {Count} durak arası yürüme soruldu (1 sorgu), {Answered} cevap",
                    point.Coordinates, missing.Count, asked.Count);
                lock (_lock)
                {
                    foreach (var ((a, b), w) in asked)
                    {
                        _walks![OrsMatrixService.Key(a, b)] = w;
                        known[toPoint ? a : b] = w;
                    }
                    if (asked.Count > 0)
                        Save(WalkFile, _walks!);
                }
            }

            var walks = new List<(string, int)>();
            foreach (var (stop, w) in known)
            {
                var (a, b) = Pair(stop);
                if (w.Seconds is not double sec || w.IsImplausible(a, b))
                    continue;
                int seconds = (int)Math.Ceiling(WalkingNetworkBuilder.Seconds(w, sec));
                if (seconds <= MaxAccessSeconds)
                    walks.Add((stop.Name, seconds));
            }
            return walks;
        }

        private Dictionary<string, T> Load<T>(string file)
        {
            try
            {
                if (File.Exists(file))
                    return JsonSerializer.Deserialize<Dictionary<string, T>>(File.ReadAllText(file)) ?? new();
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                logger.LogWarning("{File} okunamadı: {Message}", Path.GetFileName(file), ex.Message);
            }
            return new();
        }

        private void Save<T>(string file, Dictionary<string, T> data)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, JsonSerializer.Serialize(data));
            }
            catch (IOException ex)
            {
                logger.LogWarning("{File} yazılamadı: {Message}", Path.GetFileName(file), ex.Message);
            }
        }

        // "300, Bağdat Caddesi, Caddebostan Mahallesi, Kadıköy, İstanbul, Marmara Bölgesi, 34728, Türkiye" →
        // "300, Bağdat Caddesi, Caddebostan Mahallesi, Kadıköy" (il, bölge, posta kodu, ülke atılır; parantez adreste ayırıcı)
        internal static string Label(string displayName) =>
            string.Join(", ", displayName.Replace("(", "").Replace(")", "").Split(", ")
                .Where(part => part is not ("İstanbul" or "Marmara Bölgesi" or "Türkiye") && !(part.Length == 5 && part.All(char.IsDigit))));

        private static string Invariant(double value) => value.ToString(CultureInfo.InvariantCulture);

        private static string Short(string text) => text.Length > 300 ? text[..300] : text;

        // Lat / Lon null: adres bulunamadı (yeniden sorulmaz, MaxAge dolana kadar)
        private record GeocodeAnswer(double? Lat, double? Lon, string? Label, DateTime AskedAt);
    }
}
