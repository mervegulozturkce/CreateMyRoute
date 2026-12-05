// ============================================================
// MetroStatusService.cs — Metro İstanbul'un sefer durumlarını okur (canlı veri)
// İçindekiler:
//   - MetroNotice / MetroStatus: duyurular, kapalı hatlar, kapalı istasyonlar
//   - GetAsync: duyurular (10 dk önbellek)
//   - FetchAsync, Parse: siteden okur, hat ve istasyon numaralarını bizim adlarımıza çevirir
// ============================================================
// Metro İstanbul'un sitesindeki "Sefer Durumları" kutusunun verisini okur.
// Resmî kaynak: yapay zekâ ve token gerekmez. Kapalı hatlar rotalarda kendiliğinden kullanılmaz.
using System.Text.Json;
using CreateMyRoute.DataStructures;

namespace CreateMyRoute.Services
{
    // Bir hattaki aksaklık duyurusu. LineClosed: hat tamamen kapalı (Metro İstanbul verisinde HATAKTIF = false)
    // ClosedStops: hat açıkken kapalı olan istasyonlar (bizim durak adlarımızla)
    public record MetroNotice(string Line, string LineName, string Text, bool LineClosed, List<string> ClosedStops);

    // Duyuruların tamamı. Available = false: siteye ulaşılamadı, duyuru bilgisi yok
    public record MetroStatus(List<MetroNotice> Notices, bool Available, DateTime CheckedAt)
    {
        public static readonly MetroStatus Unknown = new(new List<MetroNotice>(), false, DateTime.MinValue);

        // Rotalarda kullanılmayacak hatlar: tamamen kapalı olanlar
        public List<string> ClosedLines => Notices.Where(n => n.LineClosed).Select(n => n.Line).ToList();

        // Araçların durmadan geçeceği istasyonlar
        public List<string> ClosedStops => Notices.SelectMany(n => n.ClosedStops).Distinct().ToList();

        public bool HasClosures => ClosedLines.Count > 0 || ClosedStops.Count > 0;
    }

    public class MetroStatusService(IHttpClientFactory httpClientFactory, Graph graph, StopIndex stops, ILogger<MetroStatusService> logger)
    {
        public const string HttpClientName = "MetroIstanbul";

        // Sitenin "Sefer Durumları" kutusunu dolduran adres
        private const string Url = "https://www.metro.istanbul/Sefer/AJAXArizaListesiGetir";

        // Her aramada siteye gidilmesin: cevap 10 dakika saklanır
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

        private readonly SemaphoreSlim _lock = new(1, 1);   // aynı anda gelen aramalar siteye tek istek atsın
        private MetroStatus _cached = MetroStatus.Unknown;

        public async Task<MetroStatus> GetAsync()
        {
            if (DateTime.Now - _cached.CheckedAt < CacheDuration)
                return _cached;

            await _lock.WaitAsync();
            try
            {
                if (DateTime.Now - _cached.CheckedAt < CacheDuration)
                    return _cached;   // beklerken başka bir istek yeniledi

                _cached = await FetchAsync();
                return _cached;
            }
            finally
            {
                _lock.Release();
            }
        }

        private async Task<MetroStatus> FetchAsync()
        {
            try
            {
                var client = httpClientFactory.CreateClient(HttpClientName);
                using var form = new MultipartFormDataContent { { new StringContent(""), "detail" } };
                using var response = await client.PostAsync(Url, form);
                if (!response.IsSuccessStatusCode)
                    return Failed($"HTTP {(int)response.StatusCode}");

                return Parse(await response.Content.ReadAsStringAsync());
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
            {
                return Failed(e.Message);   // site kapalı, internet yok, biçim değişti: duyurusuz devam
            }
        }

        // Cevaptaki "tumHatlar", "tumIstasyonlar" ve "seferDurumlari" alanları JSON metni olarak geliyor; ikinci kez çözülür.
        internal MetroStatus Parse(string json)
        {
            using var root = JsonDocument.Parse(json);
            using var lines = JsonDocument.Parse(root.RootElement.GetProperty("tumHatlar").GetString() ?? "[]");
            using var stations = JsonDocument.Parse(root.RootElement.GetProperty("tumIstasyonlar").GetString() ?? "[]");
            using var notices = JsonDocument.Parse(root.RootElement.GetProperty("seferDurumlari").GetString() ?? "[]");

            var lineById = new Dictionary<int, (string Code, string Name)>();
            foreach (var l in lines.RootElement.EnumerateArray())
                lineById[l.GetProperty("METROISTHATID").GetInt32()] =
                    (l.GetProperty("HATADI").GetString() ?? "", l.GetProperty("EKTANIM").GetString() ?? "");

            // İstasyon numarası → istasyon adı ("Taksim")
            var stationById = new Dictionary<int, string>();
            foreach (var s in stations.RootElement.EnumerateArray())
                stationById[s.GetProperty("METROISTHATISTASYONID").GetInt32()] = s.GetProperty("EKTANIM").GetString() ?? "";

            var known = graph.GetLines().Select(l => l.Line).ToHashSet();
            var result = new List<MetroNotice>();
            foreach (var n in notices.RootElement.EnumerateArray())
            {
                if (!lineById.TryGetValue(n.GetProperty("HATID").GetInt32(), out var line))
                    continue;

                bool lineClosed = n.GetProperty("HATAKTIF").ValueKind == JsonValueKind.False && known.Contains(line.Code);   // bizim grafta olmayan hat (ör. F4) sadece bilgi olarak gösterilir

                // Hat açıksa duyurudaki istasyonlar ("12,13") kapalıdır; adlarını bizim duraklarımıza çevir
                var closedStops = new List<string>();
                if (!lineClosed && n.TryGetProperty("ISTASYONID", out var ids) && ids.ValueKind == JsonValueKind.String)
                    foreach (var id in (ids.GetString() ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        if (int.TryParse(id, out int stationId) && stationById.TryGetValue(stationId, out var name)
                            && stops.Resolve(name) is string stop && !closedStops.Contains(stop))
                            closedStops.Add(stop);

                result.Add(new MetroNotice(
                    line.Code,
                    line.Name,
                    n.GetProperty("ACIKLAMA").GetString() ?? "",
                    lineClosed,
                    closedStops));
            }
            return new MetroStatus(result, true, DateTime.Now);
        }

        private MetroStatus Failed(string reason)
        {
            logger.LogWarning("Metro İstanbul sefer durumu alınamadı: {Reason}", reason);
            // Başarısız denemede de zaman yazılır: site kapalıyken her arama 5 sn beklemesin, 10 dk sonra tekrar denenir
            return MetroStatus.Unknown with { CheckedAt = DateTime.Now };
        }
    }
}
