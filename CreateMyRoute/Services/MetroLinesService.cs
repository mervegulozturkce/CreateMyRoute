// ============================================================
// MetroLinesService.cs — Metro İstanbul'un hatlarını resmî sitesinden okur (canlı veri)
// İçindekiler:
//   - LoadAsync: bütün hatlar (ana sayfadaki hat listesi + her hattın sayfası)
//   - Parse: hat sayfasından sıralı istasyonlar, istasyon sayısı ve sefer süresi
//   - VehicleOf, Decode: yardımcılar
// Grafa uygulanması (istasyonların konumla eşleştirilmesi): RailNetworkBuilder
// ============================================================
// Metro İstanbul'un her hat sayfasında (metro.istanbul/Hatlarimiz/HatDetay?hat=M4) şunlar yazar:
//   - istasyonlar sırasıyla (hat haritası), "İstasyon Sayısı: 23", "Sefer Süresi: 52 Dakika (Tek Yönde)"
// İki istasyon arası süre = resmî sefer süresi ÷ istasyon arası sayısı (M4: 52 / 22 = 2,36 dk).
// Bu hattın ortalamasıdır; gerçek istasyon arası süreler resmî olarak yayımlanmıyor.
// Okunan istasyon sayısı resmî sayıyla tutmazsa o hat kullanılmaz (sayfa yapısı değişmiş olabilir), eski verisi kalır.
using System.Net;
using System.Text.RegularExpressions;

namespace CreateMyRoute.Services
{
    // Metro İstanbul'un bir hattı. SegmentMinutes: iki istasyon arası ortalama süre
    public record MetroLine(string Code, string Vehicle, List<string> Stations, double TripMinutes)
    {
        public double SegmentMinutes => TripMinutes / (Stations.Count - 1);

        // Bölüm bölüm açıklanmış süre varsa her istasyon arası için dakika (M11); yoksa hepsi SegmentMinutes
        public IReadOnlyList<double>? Segments { get; init; }

        // Eski verimizdeki adı bilinen istasyonlar, resmî ad → eski ad ("Yeni Havalimanı - 1" → "İstanbul Havalimanı")
        public IReadOnlyDictionary<string, string>? KnownOldNames { get; init; }

        public double MinutesOf(int segment) => Segments?[segment] ?? SegmentMinutes;
    }

    public class MetroLinesService(IHttpClientFactory httpClientFactory, ILogger<MetroLinesService> logger)
    {
        public const string HttpClientName = "MetroIstanbulLines";

        private const string BaseUrl = "https://www.metro.istanbul";

        // Ana sayfadaki hat bağlantıları: href="/Hatlarimiz/HatDetay?hat=M4"
        private static readonly Regex LineLink = new(@"href=""/Hatlarimiz/HatDetay\?hat=([A-Z0-9]+)""", RegexOptions.Compiled);

        // Hat haritasındaki istasyonlar, sırasıyla: <a class="point" href="javascript:void(0)">Kadıköy</a>
        private static readonly Regex Station = new(@"<a class=""point""[^>]*>([^<]*)</a>", RegexOptions.Compiled);

        private static readonly Regex StationCount = new(@"İstasyon Sayısı\s*:\s*(\d+)", RegexOptions.Compiled);

        // "52 Dakika (Tek Yönde)", "2,5 Dk", "26 Dk. tek yönde", "3,25 Dakika"
        private static readonly Regex TripTime = new(@"Sefer Süresi\s*:\s*(\d+(?:[.,]\d+)?)\s*(?:dakika|dk)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Bütün hatlar. Okunamayan hat atlanır (log'a yazılır); site hiç açılmazsa boş liste döner.
        public async Task<List<MetroLine>> LoadAsync()
        {
            try
            {
                var client = httpClientFactory.CreateClient(HttpClientName);
                string home = await client.GetStringAsync(BaseUrl + "/");
                var codes = LineLink.Matches(home).Select(m => m.Groups[1].Value).Distinct().ToList();

                var pages = await Task.WhenAll(codes.Select(async code =>
                {
                    try
                    {
                        return (code, Html: await client.GetStringAsync($"{BaseUrl}/Hatlarimiz/HatDetay?hat={code}"));
                    }
                    catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
                    {
                        logger.LogWarning("Metro İstanbul {Line} hat sayfası alınamadı: {Reason}", code, e.Message);
                        return (code, Html: "");
                    }
                }));

                var lines = new List<MetroLine>();
                foreach (var (code, html) in pages)
                {
                    if (html == "")
                        continue;
                    if (Parse(code, html) is MetroLine line)
                        lines.Add(line);
                    else
                        logger.LogWarning("Metro İstanbul {Line} hat sayfası okunamadı (istasyon listesi / sayısı / sefer süresi)", code);
                }
                return lines;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                logger.LogWarning("Metro İstanbul hat listesi alınamadı: {Reason}", e.Message);
                return new List<MetroLine>();
            }
        }

        // Hat sayfasından hat bilgisi; istasyon listesi resmî sayıyla tutmazsa null
        internal static MetroLine? Parse(string code, string html)
        {
            var stations = Station.Matches(html).Select(m => WebUtility.HtmlDecode(m.Groups[1].Value).Trim()).Where(s => s != "").ToList();
            string text = Decode(html);
            var count = StationCount.Match(text);
            var time = TripTime.Match(text);
            if (!count.Success || !time.Success || stations.Count < 2 || stations.Count != int.Parse(count.Groups[1].Value))
                return null;

            double minutes = double.Parse(time.Groups[1].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture);
            return minutes > 0 ? new MetroLine(code, VehicleOf(code), stations, minutes) : null;
        }

        // Hat kodundan araç türü: M → Metro, T → Tramvay, F → Füniküler, TF → Teleferik
        internal static string VehicleOf(string code) =>
            code.StartsWith("TF") ? "Teleferik" : code[0] switch
            {
                'M' => "Metro",
                'T' => "Tramvay",
                'F' => "Füniküler",
                _ => "Metro"
            };

        private static string Decode(string html) =>
            WebUtility.HtmlDecode(Regex.Replace(Regex.Replace(html, @"<script.*?</script>|<style.*?</style>", "", RegexOptions.Singleline), "<[^>]+>", "\n"));
    }
}
