// ============================================================
// MinibusService.cs — İBB Açık Veri'den minibüs ve taksi dolmuş hatları ile durakları
// İçindekiler:
//   - MinibusLine: hat kodu, araç türü, resmî güzergâh çizgisi (bir ya da birkaç parça)
//   - MinibusStop: durak adı, konumu; taksi dolmuşta durağın ait olduğu hat kodu
//   - LoadAsync: günde bir indirilir, diskte saklanır; indirilemezse diskteki son veri
//   - Parse: GeoJSON → hatlar ve duraklar
// ============================================================
// İBB veri setleri: minibus-hatlari-verisi, minibus-duraklari-verisi, taksi-dolmus-hatlari-verisi,
// taksi-dolmus-duraklari-verisi. Süre bilgisi yok: süre OpenRouteService'in araç süresinden gelir (MinibusNetworkBuilder).
// Minibüs duraklarında hangi hattın durduğu yazmıyor; durak, güzergâh çizgisinin üstündeyse o hattın durağı sayılır.
// Taksi dolmuş duraklarının açıklamasında hat kodu var ("KADIKÖY GRUBU/D34 KADIKÖY-BOSTANCI").
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CreateMyRoute.Services
{
    public record GeoPoint(double Lat, double Lon);

    // Parts: güzergâh çizgisi (MultiLineString'de birden çok parça); Route: İBB'nin güzergâh adı ("1.Güzergâh:" öneki atılmış)
    public record MinibusLine(string Code, string Vehicle, List<List<GeoPoint>> Parts, string Route = "");

    // Line: sadece taksi dolmuş duraklarında (açıklamadaki hat kodu)
    public record MinibusStop(string Name, GeoPoint At, string? Line);

    public record MinibusData(List<MinibusLine> Lines, List<MinibusStop> Stops, DateTime DownloadedAt);

    public class MinibusService(IHttpClientFactory httpClientFactory, IWebHostEnvironment env, ILogger<MinibusService> logger)
    {
        public const string HttpClientName = "IbbMinibus";

        private const string DatasetUrl = "https://data.ibb.gov.tr/api/3/action/package_show?id=";

        private static readonly string[] Datasets =
        {
            "minibus-hatlari-verisi", "minibus-duraklari-verisi", "taksi-dolmus-hatlari-verisi", "taksi-dolmus-duraklari-verisi"
        };

        private static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

        private static readonly System.Globalization.CultureInfo Tr = new("tr-TR");

        // "KADIKÖY GRUBU/D34 KADIKÖY-BOSTANCI" → D34
        private static readonly Regex DolmusLine = new(@"/\s*(\S+)", RegexOptions.Compiled);

        // Taksi dolmuş durak adındaki kapasite notu: "Kadıköy İskele ( 8 araç)", "K.M.Paşa (1 ara.)", "(2 araçlık cep)"
        private static readonly Regex Capacity = new(@"\(\s*\d+\s*ara[^)]*\)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Araç bekleme yeri, yolcu durağı değil: "Depolama", "Üsküdar Şemsipaşa (depolama)"
        private static readonly Regex Storage = new(@"depolama", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private string CacheFolder => Path.Combine(env.ContentRootPath, "App_Data", "minibus");

        // Güncel veri; indirilemezse diskteki son veri; o da yoksa null
        public async Task<MinibusData?> LoadAsync()
        {
            Directory.CreateDirectory(CacheFolder);
            var files = Datasets.Select(d => Path.Combine(CacheFolder, d + ".geojson")).ToList();
            DateTime? stamp = files.All(File.Exists) ? files.Min(File.GetLastWriteTime) : null;

            if (stamp == null || DateTime.Now - stamp > MaxAge)
            {
                try
                {
                    await DownloadAsync();
                    stamp = DateTime.Now;
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or IOException)
                {
                    if (stamp == null)
                    {
                        logger.LogWarning("İBB minibüs / dolmuş verisi indirilemedi ve diskte yok: {Reason}", e.Message);
                        return null;
                    }
                    logger.LogWarning("İBB minibüs / dolmuş verisi indirilemedi ({Reason}); {Date:dd.MM.yyyy HH:mm} tarihli son indirme kullanılıyor",
                        e.Message, stamp);
                }
            }

            try
            {
                var texts = files.Select(File.ReadAllText).ToList();
                return Parse(texts[0], texts[1], texts[2], texts[3], stamp!.Value);
            }
            catch (Exception e) when (e is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                logger.LogWarning("İBB minibüs / dolmuş dosyaları okunamadı (biçim değişmiş olabilir): {Reason}", e.Message);
                return null;
            }
        }

        internal static MinibusData Parse(string minibusLines, string minibusStops, string dolmusLines, string dolmusStops, DateTime downloadedAt)
        {
            var lines = ReadLines(minibusLines, "HATNO", "Minibüs").Concat(ReadLines(dolmusLines, "HAT_NO", "Dolmuş")).ToList();
            var stops = ReadStops(minibusStops, dolmus: false).Concat(ReadStops(dolmusStops, dolmus: true)).ToList();
            return new MinibusData(lines, stops, downloadedAt);
        }

        // Dört dosya birlikte yerine konur (yarım güncelleme olmasın)
        private async Task DownloadAsync()
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            var temp = new List<(string Temp, string Final)>();
            foreach (var dataset in Datasets)
            {
                using var info = JsonDocument.Parse(await client.GetStringAsync(DatasetUrl + dataset));
                string url = info.RootElement.GetProperty("result").GetProperty("resources").EnumerateArray()
                    .Where(r => r.GetProperty("format").GetString()?.Equals("GeoJSON", StringComparison.OrdinalIgnoreCase) == true)
                    .Select(r => r.GetProperty("url").GetString())
                    .FirstOrDefault() ?? throw new KeyNotFoundException($"{dataset} veri setinde GeoJSON yok");

                string path = Path.Combine(CacheFolder, dataset + ".geojson.indiriliyor");
                await using (var source = await client.GetStreamAsync(url))
                await using (var target = File.Create(path))
                    await source.CopyToAsync(target);
                temp.Add((path, Path.Combine(CacheFolder, dataset + ".geojson")));
            }
            foreach (var (path, final) in temp)
                File.Move(path, final, overwrite: true);
        }

        private static IEnumerable<MinibusLine> ReadLines(string geoJson, string codeField, string vehicle)
        {
            using var doc = JsonDocument.Parse(geoJson);
            foreach (var feature in doc.RootElement.GetProperty("features").EnumerateArray())
            {
                var properties = feature.GetProperty("properties");
                string code = properties.GetProperty(codeField).GetString()?.Trim() ?? "";
                string route = properties.TryGetProperty("GUZERGAH", out var g) && g.ValueKind == JsonValueKind.String
                    ? Regex.Replace(g.GetString()!, @"^\s*\d+\s*\.\s*g[üu]zerg[âa]h\s*:?\s*", "", RegexOptions.IgnoreCase).Trim()
                    : "";
                if (code == "" || feature.GetProperty("geometry").ValueKind != JsonValueKind.Object)
                    continue;
                var geometry = feature.GetProperty("geometry");
                var coordinates = geometry.GetProperty("coordinates");
                var parts = geometry.GetProperty("type").GetString() == "MultiLineString"
                    ? coordinates.EnumerateArray().Select(Points).ToList()
                    : new List<List<GeoPoint>> { Points(coordinates) };
                yield return new MinibusLine(code, vehicle, parts.Where(p => p.Count >= 2).ToList(), route);
            }
        }

        private static IEnumerable<MinibusStop> ReadStops(string geoJson, bool dolmus)
        {
            using var doc = JsonDocument.Parse(geoJson);
            var result = new List<MinibusStop>();
            foreach (var feature in doc.RootElement.GetProperty("features").EnumerateArray())
            {
                var p = feature.GetProperty("properties");
                string name = p.TryGetProperty("DURAK_ADI", out var n) ? n.GetString() ?? "" : "";
                if (dolmus)
                {
                    if (Storage.IsMatch(name))
                        continue;
                    name = Capacity.Replace(name, "");
                }
                else if (name == name.ToUpper(Tr))
                    name = IettGtfsService.TitleCase(name);   // "KARŞI MAHALLE ÇEŞME" → "Karşı Mahalle Çeşme" (İETT duraklarıyla aynı)
                name = Regex.Replace(name, @"\s+", " ").Trim();
                if (name == "" || feature.GetProperty("geometry").ValueKind != JsonValueKind.Object)
                    continue;
                var xy = feature.GetProperty("geometry").GetProperty("coordinates");
                string? line = null;
                if (dolmus && p.TryGetProperty("ACIKLAMA", out var note) && DolmusLine.Match(note.GetString() ?? "") is { Success: true } m)
                    line = m.Groups[1].Value;
                result.Add(new MinibusStop(name, new GeoPoint(xy[1].GetDouble(), xy[0].GetDouble()), line));
            }
            return result;
        }

        // GeoJSON'da konum [boylam, enlem]
        private static List<GeoPoint> Points(JsonElement line) =>
            line.EnumerateArray().Select(xy => new GeoPoint(xy[1].GetDouble(), xy[0].GetDouble())).ToList();
    }
}
