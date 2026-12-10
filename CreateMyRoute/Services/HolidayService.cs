// ============================================================
// HolidayService.cs — resmî tatiller (Diyanet İşleri Başkanlığı, "Resmi Tatiller Listesi")
// İçindekiler:
//   - GetAsync: bu yılın resmî tatilleri (bellekte 1 saat; sayfa günde bir indirilir, diskte saklanır)
//   - FindPageUrl: ana sayfanın menüsünden "{yıl} Yılı Resmi Tatiller" sayfasının adresi
//   - Parse: tablodaki tatil günleri (ad, tarihler, yarım gün mü)
// ============================================================
// Kaynak: vakithesaplama.diyanet.gov.tr → Önemli Günler → Resmi Tatiller Listesi. Dini bayramların tarihi her yıl
// değiştiği için kodda sabit yazılmaz. Tabloda satır başına: ad | süre ("1. GÜN", "1/2 GÜN", "1,5 GÜN") | tarih(ler) | gün.
// "1,5 GÜN 28 EKİM 29 EKİM": ilk gün yarım, ikincisi tam gün.
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace CreateMyRoute.Services
{
    public class HolidayService(IHttpClientFactory httpClientFactory, IWebHostEnvironment env, ILogger<HolidayService> logger)
    {
        public const string HttpClientName = "Diyanet";

        private const string BaseUrl = "https://vakithesaplama.diyanet.gov.tr/";

        private static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);
        private static readonly TimeSpan MemoryAge = TimeSpan.FromHours(1);
        private static readonly CultureInfo Tr = new("tr-TR");

        private static readonly Regex Row = new(@"<tr[^>]*>(.*?)</tr>", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex Cell = new(@"<t[dh][^>]*>(.*?)</t[dh]>", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);

        private readonly SemaphoreSlim _lock = new(1, 1);
        private (int Year, List<Holiday> Days, DateTime LoadedAt) _cached = (0, new(), DateTime.MinValue);

        private string CacheFolder => Path.Combine(env.ContentRootPath, "App_Data", "tatiller");

        // Bu yılın resmî tatilleri; alınamazsa boş liste (bütün günler normal gün sayılır, log'a yazılır)
        public async Task<IReadOnlyList<Holiday>> GetAsync()
        {
            int year = DateTime.Today.Year;
            if (_cached.Year == year && DateTime.Now - _cached.LoadedAt < MemoryAge)
                return _cached.Days;

            await _lock.WaitAsync();
            try
            {
                if (_cached.Year == year && DateTime.Now - _cached.LoadedAt < MemoryAge)
                    return _cached.Days;
                _cached = (year, await LoadAsync(year), DateTime.Now);
                return _cached.Days;
            }
            finally
            {
                _lock.Release();
            }
        }

        // Ana sayfanın menüsündeki bağlantı: <a href=icerik.php?icerik=159>2027 Yılı Resmi Tatiller</a>
        internal static string? FindPageUrl(string html, int year)
        {
            var m = Regex.Match(html, $@"href=[""']?([^""'\s>]+)[""']?\s*>\s*{year}\s+Yılı\s+Resmi\s+Tatiller\s*<", RegexOptions.IgnoreCase);
            return m.Success ? new Uri(new Uri(BaseUrl), WebUtility.HtmlDecode(m.Groups[1].Value)).ToString() : null;
        }

        // Tablodaki tatil günleri. Tarih sütununda tarih olmayan satırlar (başlık, sayfadaki başka tablolar) atlanır.
        internal static List<Holiday> Parse(string html, int year)
        {
            var days = new List<Holiday>();
            foreach (Match row in Row.Matches(html))
            {
                var cells = Cell.Matches(row.Groups[1].Value).Select(c => Text(c.Groups[1].Value)).ToList();
                if (cells.Count < 3)
                    continue;
                var dates = TurkishDates.Find(cells[2].ToLower(Tr), year).Select(d => d.Date).ToList();
                if (dates.Count == 0)
                    continue;

                string name = Tr.TextInfo.ToTitleCase(cells[0].Replace("*", "").Trim().ToLower(Tr));
                string length = cells[1];
                for (int i = 0; i < dates.Count; i++)
                {
                    bool half = length.Contains("1/2") || (length.Contains("1,5") && i == 0);
                    days.Add(new Holiday(dates[i], name, half));
                }
            }
            return days;
        }

        private async Task<List<Holiday>> LoadAsync(int year)
        {
            Directory.CreateDirectory(CacheFolder);
            string path = Path.Combine(CacheFolder, $"{year}.html");
            if (!File.Exists(path) || DateTime.Now - File.GetLastWriteTime(path) > MaxAge)
            {
                try
                {
                    var client = httpClientFactory.CreateClient(HttpClientName);
                    string url = FindPageUrl(await client.GetStringAsync(BaseUrl), year)
                                 ?? throw new KeyNotFoundException($"Diyanet'in sayfasında {year} yılının resmî tatil listesi yok");
                    string html = await client.GetStringAsync(url);
                    if (Parse(html, year).Count == 0)
                        throw new FormatException("Resmî tatil tablosu okunamadı (sayfanın biçimi değişmiş olabilir)");
                    await File.WriteAllTextAsync(path, html);
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException or KeyNotFoundException or FormatException or IOException)
                {
                    if (!File.Exists(path))
                    {
                        logger.LogWarning("Resmî tatil listesi alınamadı, bütün günler normal gün sayılıyor: {Reason}", e.Message);
                        return new List<Holiday>();
                    }
                    logger.LogWarning("Resmî tatil listesi alınamadı ({Reason}); {Date:dd.MM.yyyy} tarihli son indirme kullanılıyor",
                        e.Message, File.GetLastWriteTime(path));
                }
            }
            var days = Parse(await File.ReadAllTextAsync(path), year);
            logger.LogInformation("Resmî tatiller ({Year}, Diyanet): {Count} gün", year, days.Count);
            return days;
        }

        private static string Text(string html) =>
            Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " ")), @"\s+", " ").Trim();
    }
}
