// ============================================================
// RailStationsService.cs — raylı sistem istasyonlarının konumları (İBB Açık Veri, canlı)
// İçindekiler:
//   - StationPoint: istasyon adı, hattı ve konumu; MetersTo (iki istasyon arası kuş uçuşu mesafe)
//   - LoadAsync: İBB'nin "Raylı Sistem İstasyon Noktaları Verisi" (GeoJSON), sadece işletmedeki istasyonlar
//   - Parse, LineKey: GeoJSON okuma, proje adından hat kodu
// ============================================================
// Kaynak: data.ibb.gov.tr → "Raylı Sistem İstasyon Noktaları Verisi" (İBB Raylı Sistemler, Kasım 2026'da güncellenmiş).
// Dosyanın adresi her seferinde veri setinin kaydından (CKAN API) okunur: İBB dosyayı yenileyince adresi değişse de yenisi alınır.
// Metro İstanbul'un hat sayfalarında konum yok; aynı adlı iki istasyonun aynı yer olup olmadığı buradan anlaşılır
// (T3 "Çarşı" ile M5 "Çarşı" 7 km uzakta, M3 ile M9 "İkitelli Sanayi" 19 m).

using System.Text.Json;
using System.Text.RegularExpressions;

namespace CreateMyRoute.Services
{
    // Line: hat kodu ("M4", "T1", "Marmaray"); Lat / Lon: enlem / boylam
    public record StationPoint(string Name, string Line, double Lat, double Lon)
    {
        // Kuş uçuşu mesafe, metre (haversine formülü; yürüme mesafesi değildir)
        public double MetersTo(StationPoint other)
        {
            const double EarthRadius = 6371000;
            double dLat = ToRad(other.Lat - Lat), dLon = ToRad(other.Lon - Lon);
            double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                       Math.Cos(ToRad(Lat)) * Math.Cos(ToRad(other.Lat)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return 2 * EarthRadius * Math.Asin(Math.Sqrt(a));
        }

        private static double ToRad(double degrees) => degrees * Math.PI / 180;
    }

    public class RailStationsService(IHttpClientFactory httpClientFactory, ILogger<RailStationsService> logger)
    {
        public const string HttpClientName = "IbbRailStations";

        private const string DatasetUrl = "https://data.ibb.gov.tr/api/3/action/package_show?id=rayli-sistem-istasyon-noktalari-verisi";

        // Proje adının başındaki hat kodu: "M4 Kadıköy - SGH Metro Hattı" → M4, "TF2 Eyüp - Pier Loti ..." → TF2
        private static readonly Regex LineCode = new(@"^(TF\d+|M\d+[AB]?|T\d+|F\d+)\b", RegexOptions.Compiled);

        // İşletmedeki istasyonlar. Veri alınamazsa boş liste döner (log'a yazılır).
        public async Task<List<StationPoint>> LoadAsync()
        {
            try
            {
                var client = httpClientFactory.CreateClient(HttpClientName);
                using var dataset = JsonDocument.Parse(await client.GetStringAsync(DatasetUrl));
                string? url = dataset.RootElement.GetProperty("result").GetProperty("resources").EnumerateArray()
                    .Where(r => r.GetProperty("format").GetString()?.Equals("GeoJSON", StringComparison.OrdinalIgnoreCase) == true)
                    .Select(r => r.GetProperty("url").GetString())
                    .FirstOrDefault();
                if (url == null)
                {
                    logger.LogWarning("İBB raylı sistem istasyon verisinde GeoJSON dosyası bulunamadı");
                    return new List<StationPoint>();
                }
                return Parse(await client.GetStringAsync(url));
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
            {
                logger.LogWarning("İBB raylı sistem istasyon konumları alınamadı: {Reason}", e.Message);
                return new List<StationPoint>();
            }
        }

        // GeoJSON'daki istasyonlar; inşaat aşamasındakiler ("İnşaat Aşamasında") alınmaz, "Mevcut Hattaki İstasyon" alınır
        internal static List<StationPoint> Parse(string geoJson)
        {
            using var doc = JsonDocument.Parse(geoJson);
            var result = new List<StationPoint>();
            foreach (var feature in doc.RootElement.GetProperty("features").EnumerateArray())
            {
                var p = feature.GetProperty("properties");
                if (p.GetProperty("PROJE_ASAMA").GetString()?.StartsWith("Mevcut") != true)
                    continue;
                var xy = feature.GetProperty("geometry").GetProperty("coordinates");   // [boylam, enlem]
                result.Add(new StationPoint(
                    Regex.Replace(p.GetProperty("ISTASYON").GetString() ?? "", @"\s+", " ").Trim(),
                    LineKey(p.GetProperty("PROJE_ADI").GetString() ?? ""),
                    xy[1].GetDouble(),
                    xy[0].GetDouble()));
            }
            return result;
        }

        // "M4 Kadıköy - SGH Metro Hattı" → "M4", "Halkalı - Gebze (Marmaray) Banliyö Hattı" → "Marmaray";
        // kodu olmayan hatlarda proje adının kendisi
        internal static string LineKey(string project)
        {
            var m = LineCode.Match(project);
            if (m.Success)
                return m.Groups[1].Value;
            return project.Contains("Marmaray", StringComparison.OrdinalIgnoreCase) ? "Marmaray" : project.Trim();
        }
    }
}
