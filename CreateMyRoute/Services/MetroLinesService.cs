// ============================================================
// MetroLinesService.cs — Metro İstanbul'un hatlarını resmî sitesinden okur (canlı veri)
// İçindekiler:
//   - LoadAsync: bütün hatlar (ana sayfadaki hat listesi + her hattın sayfası)
//   - Parse: hat sayfasından sıralı istasyonlar, istasyon sayısı ve sefer süresi; işletme saatleri ve sefer sıklığı
//   - ParseService: "İşletme Saatleri" ve "Sefer Sıklığı" (durakta bekleme için)
//   - VehicleOf, Decode: yardımcılar
// Grafa uygulanması (istasyonların konumla eşleştirilmesi): RailNetworkBuilder
// ============================================================
// Metro İstanbul'un her hat sayfasında (metro.istanbul/Hatlarimiz/HatDetay?hat=M4) şunlar yazar:
//   - istasyonlar sırasıyla (hat haritası), "İstasyon Sayısı: 23", "Sefer Süresi: 52 Dakika (Tek Yönde)"
// İki istasyon arası süre = resmî sefer süresi ÷ istasyon arası sayısı (M4: 52 / 22 = 2,36 dk).
// Bu hattın ortalamasıdır; gerçek istasyon arası süreler resmî olarak yayımlanmıyor.
// Okunan istasyon sayısı resmî sayıyla tutmazsa o hat kullanılmaz (sayfa yapısı değişmiş olabilir), eski verisi kalır.
// Sayfada ayrıca "İşletme Saatleri: 06.00 - 00.00" ve "Sefer Sıklığı: 5 Dakika (Pik Saatte)" yazar. Raylıda sefer saatleri
// yayımlanmıyor; durakta bekleme için trenlerin işletme açılışından itibaren bu sıklıkla kalktığı varsayılır
// (kullanıcının kararı, Aralık 2026: sayfadaki sıklık; çoğu hatta pik saat için yazılı). Sayfasında bu bilgiler
// olmayan hatta (M12, M14) bekleme bilinmez; F4 ve M11'inki duyurulmuş değerlerden (StatedTripTimes.StatedServices).
using System.Net;
using System.Text.RegularExpressions;
using CreateMyRoute.DataStructures;

namespace CreateMyRoute.Services
{
    // Metro İstanbul'un bir hattı. SegmentMinutes: iki istasyon arası ortalama süre
    // Hattın işletmesi: iki tren arası (saniye, sayfada yazdığı gibi metniyle) ve tarife gününe göre açılış / kapanış
    // (gece yarısından saniye; "00.00" kapanış = 86400)
    public record MetroService(int HeadwaySec, string HeadwayText, IReadOnlyDictionary<ServiceDay, (int Open, int Close)> Hours);

    public record MetroLine(string Code, string Vehicle, List<string> Stations, double TripMinutes)
    {
        // İşletme saatleri ve sefer sıklığı; sayfada yoksa null (bekleme bilinmez)
        public MetroService? Service { get; init; }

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

        // Tarife günü → trenlerin istasyonlardan geçiş saatleri (RailNetworkBuilder.AddTrains; Program.cs atar)
        public IReadOnlyDictionary<ServiceDay, Timetable> Departures { get; set; } = new Dictionary<ServiceDay, Timetable>();

        // Hat kodu → işletme saatleri ve sefer sıklığı (ekranda bekleme notu için)
        public IReadOnlyDictionary<string, MetroService> Services { get; set; } = new Dictionary<string, MetroService>();

        // Aktarma istasyonunda (durak, gelinen hat, binilecek hat) → peronlar arası yaya yolu süresi (saniye; OpenRouteService,
        // açılışta Program.cs doldurur). Olmayan çiftte 0: hatların İBB noktası aynı yerde ya da süre alınamadı.
        public IReadOnlyDictionary<(string Stop, string FromLine, string ToLine), int> StationWalks { get; set; } =
            new Dictionary<(string, string, string), int>();

        // ORS'un yolu güvenilmediği (MaxTransferDetour) ya da süresi alınamadığı için peron yürüyüşü bilinmeyen hat çiftleri
        public IReadOnlySet<(string Stop, string FromLine, string ToLine)> UnknownStationWalks { get; set; } =
            new HashSet<(string, string, string)>();

        private const string BaseUrl = "https://www.metro.istanbul";

        // Ana sayfadaki hat bağlantıları: href="/Hatlarimiz/HatDetay?hat=M4"
        private static readonly Regex LineLink = new(@"href=""/Hatlarimiz/HatDetay\?hat=([A-Z0-9]+)""", RegexOptions.Compiled);

        // Hat haritasındaki istasyonlar, sırasıyla: <a class="point" href="javascript:void(0)">Kadıköy</a>
        private static readonly Regex Station = new(@"<a class=""point""[^>]*>([^<]*)</a>", RegexOptions.Compiled);

        private static readonly Regex StationCount = new(@"İstasyon Sayısı\s*:\s*(\d+)", RegexOptions.Compiled);

        // "52 Dakika (Tek Yönde)", "2,5 Dk", "26 Dk. tek yönde", "3,25 Dakika"
        private static readonly Regex TripTime = new(@"Sefer Süresi\s*:\s*(\d+(?:[.,]\d+)?)\s*(?:dakika|dk)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // "Sefer Sıklığı: 5 Dakika (Pik Saatte)", "Sefer Sıklığı (pik saatte): 9 dakika", "7 Daika" (sitede yazım hatası),
        // "Sefer Sıklığı: Yenikapı - Hacıosman Arası 3 dk. 55 sn." (ilki: ana hat)
        private static readonly Regex Headway = new(@"Sefer Sıklığı[^:\d]*:\s*([^\d]*?)(\d+(?:[.,]\d+)?)\s*(?:dakika|daika|dk)\.?(?:\s*(\d+)\s*sn)?([^\n]*)",
                                                    RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // "06.00 - 00.00", "06.00-24.00", "10:00 – 20:00"
        private static readonly Regex HourRange = new(@"(\d{1,2})[.:](\d{2})\s*[-–]\s*(\d{1,2})[.:](\d{2})", RegexOptions.Compiled);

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
            return minutes > 0 ? new MetroLine(code, VehicleOf(code), stations, minutes) { Service = ParseService(text) } : null;
        }

        // İşletme saatleri ve sefer sıklığı; ikisinden biri okunamazsa null. Sayfadaki yazımlar:
        //   - "İşletme Saatleri: 06.00 - 00.00" → her gün
        //   - "Hafta İçi : 06.55 – 21.00 Cumartesi : 08.30 – 21.00 Pazar: 10:00 – 20:00" (T3) → güne göre
        //   - "Hafta Sonu İşletme Saatleri: Gece Metrosu ... cuma günü 06.00 ile pazar günü 00.00 arasında kesintisiz" (M5)
        //     → cumartesi bütün gün (cuma gecesi dahil); pazar için saat yazmıyor, hafta içi saatleri alınır
        //   - "Yaz Tarifesi: 08:00 - 20:00 Kış Tarifesi: 08:00 - 19:00" (teleferik): hangi ayların yaz sayıldığı yazmıyor,
        //     en erken açılış ile en geç kapanış alınır
        // Gün belirtilmeyen saat bütün günlere; belirtilen gün kendi saatini alır.
        internal static MetroService? ParseService(string text)
        {
            text = Regex.Replace(text, @"\s+", " ");
            var headway = Headway.Match(text);
            int start = text.IndexOf("İşletme Saatleri", StringComparison.Ordinal);
            if (!headway.Success || start < 0)
                return null;

            var inv = System.Globalization.CultureInfo.InvariantCulture;
            double mins = double.Parse(headway.Groups[2].Value.Replace(',', '.'), inv);
            int seconds = (int)Math.Round(mins * 60) + (headway.Groups[3].Success ? int.Parse(headway.Groups[3].Value) : 0);
            if (seconds <= 0)
                return null;
            string note = headway.Groups[4].Value.Trim();
            string headwayText = $"{headway.Groups[1].Value}{headway.Groups[2].Value} dk" + (headway.Groups[3].Success ? $" {headway.Groups[3].Value} sn" : "")
                                 + (note.StartsWith('(') ? " " + note[..(note.IndexOf(')') + 1)] : "");

            // İşletme saatleri bölümü: sonraki başlığa kadar
            int end = new[] { "Günlük", "Sefer Sıklığı" }.Select(h => text.IndexOf(h, start + 1, StringComparison.Ordinal))
                                                          .Where(i => i > 0).DefaultIfEmpty(text.Length).Min();
            string part = text[start..end];
            // M5: "Hafta İçi İşletme Saatleri: ... Hafta Sonu İşletme Saatleri: ..." başlık öncesinde
            if (start >= 10 && text[(start - 10)..start].Contains("Hafta İçi"))
                part = "Hafta İçi " + part;

            var hours = new Dictionary<ServiceDay, (int Open, int Close)>();
            (int, int)? all = null;
            int previous = 0;   // önceki saat aralığının bittiği yer: aradaki yazı bu aralığın günü
            foreach (Match m in HourRange.Matches(part))
            {
                int open = Clock(m.Groups[1].Value, m.Groups[2].Value), close = Clock(m.Groups[3].Value, m.Groups[4].Value);
                if (close <= open)
                    close += DepartureBoard.Day;   // "06.00 - 00.00": gece yarısı kapanış
                string label = part[previous..m.Index];
                previous = m.Index + m.Length;
                var day = label.Contains("Cumartesi") ? ServiceDay.Saturday
                        : label.Contains("Pazar") ? ServiceDay.Sunday
                        : label.Contains("Hafta İçi") ? ServiceDay.Weekday
                        : (ServiceDay?)null;
                if (day != null)
                    hours[day.Value] = (open, close);
                else
                    all = all is var (o, c) ? (Math.Min(o, open), Math.Max(c, close)) : (open, close);   // yaz / kış: en geniş
            }
            if (part.Contains("kesintisiz") && part.Contains("Hafta Sonu"))
                hours[ServiceDay.Saturday] = (0, DepartureBoard.Day);
            var fallback = all ?? (hours.TryGetValue(ServiceDay.Weekday, out var w) ? w : ((int, int)?)null);
            if (fallback is not (int, int) f)
                return hours.Count == 3 ? new MetroService(seconds, headwayText, hours) : null;
            foreach (var day in Enum.GetValues<ServiceDay>())
                hours.TryAdd(day, f);
            return new MetroService(seconds, headwayText, hours);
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

        private static int Clock(string hour, string minute) => int.Parse(hour) * 3600 + int.Parse(minute) * 60;

        private static string Decode(string html) =>
            WebUtility.HtmlDecode(Regex.Replace(Regex.Replace(html, @"<script.*?</script>|<style.*?</style>", "", RegexOptions.Singleline), "<[^>]+>", "\n"));
    }
}
