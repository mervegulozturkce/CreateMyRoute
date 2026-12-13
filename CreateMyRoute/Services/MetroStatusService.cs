// ============================================================
// MetroStatusService.cs — Metro İstanbul'un sefer durumlarını okur (canlı veri)
// İçindekiler:
//   - MetroNotice / MetroStatus: duyurular, kapalı hatlar, kapalı istasyonlar
//   - GetAsync: duyurular (10 dk önbellek)
//   - FetchAsync, Parse: siteden okur, hat ve istasyon numaralarını bizim adlarımıza çevirir
//   - ColorOf: hattın resmî rengi (Metro İstanbul "tumHatlar": RENKR/RENKG/RENKB) ve üstündeki yazının rengi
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
    // Colors: hat kodu → resmî renk ("M4" → "#E91E76"); site okunamazsa son okunanlar kalır
    public record MetroStatus(List<MetroNotice> Notices, bool Available, DateTime CheckedAt,
                              IReadOnlyDictionary<string, string>? Colors = null)
    {
        public static readonly MetroStatus Unknown = new(new List<MetroNotice>(), false, DateTime.MinValue);

        // Rotalarda kullanılmayacak hatlar: tamamen kapalı olanlar
        public List<string> ClosedLines => Notices.Where(n => n.LineClosed).Select(n => n.Line).ToList();

        // Araçların durmadan geçeceği istasyonlar
        public List<string> ClosedStops => Notices.SelectMany(n => n.ClosedStops).Distinct().ToList();

        public bool HasClosures => ClosedLines.Count > 0 || ClosedStops.Count > 0;

        // Hattın rengi ve üstündeki yazının rengi (açık renkte siyah, koyuda beyaz); rengi bilinmeyen hat (otobüs,
        // Marmaray, M11...) null: ekranda varsayılan mavi kalır
        public (string Back, string Text)? ColorOf(string line)
        {
            if (Colors?.GetValueOrDefault(line) is not string hex)
                return null;
            int r = Convert.ToInt32(hex[1..3], 16), g = Convert.ToInt32(hex[3..5], 16), b = Convert.ToInt32(hex[5..7], 16);
            return (hex, 0.299 * r + 0.587 * g + 0.114 * b > 150 ? "#000" : "#fff");   // algılanan parlaklık (ITU-R BT.601)
        }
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
            var colors = new Dictionary<string, string>();
            foreach (var l in lines.RootElement.EnumerateArray())
            {
                string code = l.GetProperty("HATADI").GetString() ?? "";
                lineById[l.GetProperty("METROISTHATID").GetInt32()] = (code, l.GetProperty("EKTANIM").GetString() ?? "");
                if (Channel(l, "RENKR") is int r && Channel(l, "RENKG") is int g && Channel(l, "RENKB") is int b)
                    colors[code] = $"#{r:X2}{g:X2}{b:X2}";
            }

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
            return new MetroStatus(result, true, DateTime.Now, colors);
        }

        // Renk kanalı sitede metin ("233"); yoksa ya da 0–255 dışındaysa null
        private static int? Channel(JsonElement line, string name) =>
            line.TryGetProperty(name, out var v) && int.TryParse(v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText(), out int c)
            && c is >= 0 and <= 255 ? c : null;

        private MetroStatus Failed(string reason)
        {
            logger.LogWarning("Metro İstanbul sefer durumu alınamadı: {Reason}", reason);
            // Başarısız denemede de zaman yazılır: site kapalıyken her arama 5 sn beklemesin, 10 dk sonra tekrar denenir
            return MetroStatus.Unknown with { CheckedAt = DateTime.Now, Colors = _cached.Colors };
        }
    }
}
