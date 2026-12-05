// ============================================================
// TrafficService.cs — İBB'nin canlı trafik indeksini okur
// İçindekiler:
//   - TrafficStatus: indeks, yoğunluk puanı (Level), karayolu süre katsayısı (Factor)
//   - GetAsync: indeks (5 dk önbellek)
//   - FetchAsync, Failed: servisten okuma, hata olursa trafiksiz devam
// ============================================================
// İBB'nin canlı trafik indeksi: İstanbul geneli için 0-100 arası tek sayı, 5 dakikada bir güncellenir.
// Kaynak: https://data.ibb.gov.tr/dataset/trafik-indeks-degeri-web-servisi (anahtar / üyelik gerekmez)
using System.Text.Json;

namespace CreateMyRoute.Services
{
    // Index = null: servise ulaşılamadı, trafik hesaba katılmaz
    public record TrafficStatus(int? Index, DateTime MeasuredAt, DateTime CheckedAt)
    {
        // Bu indekse kadar trafik akıcı sayılır: CSV'deki süreler trafik akıcıyken geçen süreler
        public const int FreeFlowIndex = 30;

        public static readonly TrafficStatus Unknown = new(null, DateTime.MinValue, DateTime.MinValue);

        // Karayolu süre katsayısı (bizim modelimiz): 30'un üstündeki her puan süreyi %1 uzatır. İndeks 70 → 1,4 kat
        public double Factor => Index > FreeFlowIndex ? 1 + (Index.Value - FreeFlowIndex) / 100.0 : 1;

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

                // En yeni ölçüm (listenin sırasına güvenmeden tarihe göre seçilir)
                var latest = doc.RootElement.EnumerateArray()
                    .Select(x => (Index: x.GetProperty("TrafficIndex").GetInt32(), Date: x.GetProperty("TrafficIndexDate").GetDateTime()))
                    .MaxBy(x => x.Date);

                if (latest.Date == default)
                    return Failed("cevapta ölçüm yok");
                if (DateTime.Now - latest.Date > MaxAge)
                    return Failed($"son ölçüm eski: {latest.Date:g}");

                return new TrafficStatus(latest.Index, latest.Date, DateTime.Now);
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
