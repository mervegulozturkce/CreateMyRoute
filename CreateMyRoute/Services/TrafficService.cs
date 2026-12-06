// ============================================================
// TrafficService.cs — İBB'nin canlı trafik indeksini okur
// İçindekiler:
//   - TrafficStatus: indeks, son 24 saat ortalaması, yoğunluk puanı (Level), karayolu süre katsayısı (Factor)
//   - GetAsync: indeks (5 dk önbellek)
//   - FetchAsync, Failed: servisten okuma, hata olursa trafiksiz devam
// ============================================================
// İBB'nin canlı trafik indeksi: İstanbul geneli için 0-100 arası tek sayı, 5 dakikada bir güncellenir.
// Kaynak: https://data.ibb.gov.tr/dataset/trafik-indeks-degeri-web-servisi (anahtar / üyelik gerekmez)
// İndeksin anlamı: yolculuğun trafiksiz (serbest akış) süreye göre yüzde kaç uzun sürdüğü (TEPAV, Ekim 2026, İBB verisiyle;
// İBB indeksi ana arterlerdeki ortalama hızdan yüzde olarak hesaplar, formülünü yayımlamıyor). İndeks 54 → trafiksiz sürenin 1,54 katı.
// İETT tarifesindeki sefer süresi gün boyu aynı (ör. 500T her saatte 138 dk): ortalama trafiği temsil eder. Bu yüzden canlı düzeltme
// ortalamaya göredir, trafik iki kez sayılmaz: süre × (1 + anlık/100) ÷ (1 + son 24 saat ortalaması/100). Bizim seçtiğimiz sabit yok.
using System.Text.Json;

namespace CreateMyRoute.Services
{
    // Index = null: servise ulaşılamadı, trafik hesaba katılmaz. Average: son 24 saatin ortalama indeksi
    public record TrafficStatus(int? Index, DateTime MeasuredAt, DateTime CheckedAt, double? Average = null)
    {
        public static readonly TrafficStatus Unknown = new(null, DateTime.MinValue, DateTime.MinValue);

        // Tarife süresine (İETT otobüs) katsayı: ortalamadan yoğunsa > 1 (süre uzar), sakinse < 1 (kısalır). İndeks 54, ortalama 30,6 → 1,18
        public double Factor => Index != null && Average != null ? (1 + Index.Value / 100.0) / (1 + Average.Value / 100.0) : 1;

        // Trafiksiz yol süresine (ORS: minibüs / dolmuş) katsayı: indeks serbest akışa göre yüzde fazla süre. İndeks 54 → 1,54
        public double FreeFlowFactor => Index != null ? 1 + Index.Value / 100.0 : 1;

        // Ekranda gösterilen yoğunluk puanı
        public string Level => Index switch
        {
            null => "bilinmiyor",
            <= 30 => "🟢 akıcı",
            <= 50 => "🟡 normal",
            <= 70 => "🟠 yoğun",
            _ => "🔴 çok yoğun"
        };
    }

    public class TrafficService(IHttpClientFactory httpClientFactory, ILogger<TrafficService> logger)
    {
        public const string HttpClientName = "IbbTraffic";

        // Son 1 günün 5 dakikalık ölçümleri
        private const string Url = "https://api.ibb.gov.tr/tkmservices/api/TrafficData/v1/TrafficIndexHistory/1/5M";

        // Servis 5 dakikada bir güncelleniyor; daha sık sormanın anlamı yok
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

        // Son ölçüm bundan eskiyse canlı sayılmaz (servis takılmış olabilir)
        private static readonly TimeSpan MaxAge = TimeSpan.FromHours(1);

        private readonly SemaphoreSlim _lock = new(1, 1);   // aynı anda gelen aramalar servise tek istek atsın
        private TrafficStatus _cached = TrafficStatus.Unknown;

        public async Task<TrafficStatus> GetAsync()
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

        // Cevap: [{"TrafficIndex":17,"TrafficIndexDate":"2026-12-06T01:38:00"}, ...]
        private async Task<TrafficStatus> FetchAsync()
        {
            try
            {
                var client = httpClientFactory.CreateClient(HttpClientName);
                using var doc = JsonDocument.Parse(await client.GetStringAsync(Url));

                var all = doc.RootElement.EnumerateArray()
                    .Select(x => (Index: x.GetProperty("TrafficIndex").GetInt32(), Date: x.GetProperty("TrafficIndexDate").GetDateTime()))
                    .ToList();

                // En yeni ölçüm (listenin sırasına güvenmeden tarihe göre seçilir)
                var latest = all.MaxBy(x => x.Date);

                if (latest.Date == default)
                    return Failed("cevapta ölçüm yok");
                if (DateTime.Now - latest.Date > MaxAge)
                    return Failed($"son ölçüm eski: {latest.Date:g}");

                return new TrafficStatus(latest.Index, latest.Date, DateTime.Now, all.Average(x => x.Index));
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException
                                          or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                return Failed(e.Message);   // servis kapalı, internet yok, biçim değişti: trafiksiz devam
            }
        }

        private TrafficStatus Failed(string reason)
        {
            logger.LogWarning("İBB trafik indeksi alınamadı: {Reason}", reason);
            // Başarısız denemede de zaman yazılır: servis kapalıyken her arama beklemesin, 5 dk sonra tekrar denenir
            return TrafficStatus.Unknown with { CheckedAt = DateTime.Now };
        }
    }
}
