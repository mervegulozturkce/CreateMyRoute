// ============================================================
// TrafficService.cs — İBB'nin trafik indeksini okur (canlı ve son 28 günün saatlik geçmişi)
// İçindekiler:
//   - TrafficStatus: uygulanan indeks, karşılaştırılan ortalama, yoğunluk puanı (Level), karayolu süre katsayıları;
//     IndexAt / HourlyFactors / SpreadAt: yolculuğun sonraki saatlerinde o saatin olağan trafiği ve en iyi / en kötü payı
//   - TrafficSample, HourTraffic, TrafficProfile: saatlik ölçümler ve gün türü + saate göre olağan trafik (ortalama, en az, en çok)
//   - GetAsync: canlı indeks (5 dk önbellek)
//   - GetProfileAsync: son 28 günün saatlik indeksi (günde bir istek, diskte App_Data/trafik-profil.json)
//   - FetchAsync, FetchProfileAsync, Failed: servisten okuma, hata olursa trafiksiz (ya da eski profille) devam
// ============================================================
// İBB'nin trafik indeksi: İstanbul geneli için 0-100 arası tek sayı, 5 dakikada bir güncellenir.
// Kaynak: https://data.ibb.gov.tr/dataset/trafik-indeks-degeri-web-servisi (anahtar / üyelik gerekmez)
// İndeksin anlamı: yolculuğun trafiksiz (serbest akış) süreye göre yüzde kaç uzun sürdüğü (TEPAV, Ekim 2026, İBB verisiyle;
// İBB indeksi ana arterlerdeki ortalama hızdan yüzde olarak hesaplar, formülünü yayımlamıyor). İndeks 54 → trafiksiz sürenin 1,54 katı.
// İETT tarifesindeki sefer süresi gün boyu aynı (GTFS'teki 2.687 güzergâhın hepsinde 08:00 / 18:00 seferi 12:00'dekiyle aynı süre):
// ortalama trafiği temsil eder. Bu yüzden düzeltme ortalamaya göredir, trafik iki kez sayılmaz:
// süre × (1 + uygulanan indeks/100) ÷ (1 + son 28 günün ortalaması/100). Bizim seçtiğimiz sabit yok.
// Uygulanan indeks: şimdi yola çıkılıyorsa canlı ölçüm; ileri bir saat seçildiyse o gün türünün (hafta içi / cumartesi / pazar)
// o saatteki son 28 gün ortalaması. Yolculuk sonraki bir saate taşarsa o saatteki adımlarda o saatin olağan trafiği
// (canlı ölçüm sadece ölçüldüğü saat için bilinir; geçiş için ayrıca bir süre seçilmedi, saat değişince değişir).
using System.Text.Json;

namespace CreateMyRoute.Services
{
    // Index = null: trafik bilinmiyor, hesaba katılmaz. Average: tarife süresinin karşılığı sayılan ortalama indeks,
    // AverageDays: o ortalamanın kaç günden olduğu (28: saatlik geçmiş, 1: geçmiş alınamadı, son 24 saat).
    // Usual: Index canlı değil, seçilen saatin olağan (geçmiş ortalaması) indeksi
    public record TrafficStatus(int? Index, DateTime MeasuredAt, DateTime CheckedAt, double? Average = null, int AverageDays = 1, bool Usual = false)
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

        // Yola çıkış gününün gece yarısından itibaren hour. saatte uygulanan indeks: yola çıkılan saatte Index (canlı ya da
        // olağan), sonraki saatlerde o gün türü ve saatin olağanı (o saatte ölçüm yoksa Index). Trafik bilinmiyorsa null
        public double? IndexAt(TrafficProfile? profile, DateTime departAt, int hour)
        {
            if (Index == null)
                return null;
            if (hour == departAt.Hour || profile == null)
                return Index;
            return profile.At(departAt.Date.AddHours(hour))?.Mean ?? Index;
        }

        // Karayolu süresine saat saat katsayı (DepartureBoard roadTraffic): o saatin indeksi ÷ grafa uygulanan indeks
        // (otobüste de minibüste de oran aynı çıkar). Yarının sonuna kadar 48 saat; geçmiş ya da trafik yoksa null
        public IReadOnlyList<double>? HourlyFactors(TrafficProfile? profile, DateTime departAt)
        {
            if (Index == null || profile == null)
                return null;
            double applied = 1 + Index.Value / 100.0;
            return Enumerable.Range(0, 48).Select(h => (1 + IndexAt(profile, departAt, h)!.Value / 100.0) / applied).ToList();
        }

        // hour. saatteki karayolu adımı için en iyi / en kötü katsayı: o saatin son 28 gündeki en sakin / en yoğun günü, o saatte
        // uygulanan indekse oranlanır. Canlı ölçümün uygulandığı saatte (şimdi) ve geçmiş yokken aralık yok (1, 1)
        public (double Low, double High) SpreadAt(TrafficProfile? profile, DateTime departAt, int hour)
        {
            if (Index == null || profile == null || (hour == departAt.Hour && !Usual))
                return (1, 1);
            if (profile.At(departAt.Date.AddHours(hour)) is not HourTraffic usual)
                return (1, 1);
            double used = 1 + IndexAt(profile, departAt, hour)!.Value / 100.0;
            return (Math.Min(1, (1 + usual.Min / 100.0) / used), Math.Max(1, (1 + usual.Max / 100.0) / used));
        }

        // Canlı ölçüm; saatlik geçmiş varsa ortalama olarak son 28 günün ortalaması (yoksa son 24 saatinki kalır)
        public TrafficStatus Compared(TrafficProfile? profile) =>
            profile == null || Index == null ? this : this with { Average = profile.Mean, AverageDays = profile.Days };

        // İleri bir saat: o gün türünün o saatteki olağan indeksi (geçmiş yoksa trafik bilinmiyor)
        public static TrafficStatus UsualAt(TrafficProfile? profile, DateTime at) =>
            profile?.At(at) is HourTraffic hour
                ? new TrafficStatus((int)Math.Round(hour.Mean), at, DateTime.Now, profile.Mean, profile.Days, Usual: true)
                : Unknown;
    }

    // İBB'nin bir saatlik ölçümü
    public record TrafficSample(int Index, DateTime Date);

    // Bir gün türünün bir saatindeki trafik: ortalama, en sakin ve en yoğun gün, kaç günlük ölçüm
    public record HourTraffic(double Mean, int Min, int Max, int Days);

    // Son günlerin saatlik ölçümlerinden gün türü (hafta içi / cumartesi / pazar) + saate göre olağan trafik.
    // Gün türü haftanın gününe göre (resmî tatil ayrıca ayrılmaz: 28 günde bir iki tatil olur, ayırmaya yetecek ölçüm yok).
    public class TrafficProfile
    {
        private readonly Dictionary<(ServiceDay Day, int Hour), HourTraffic> _hours;

        public TrafficProfile(IReadOnlyCollection<TrafficSample> samples)
        {
            Samples = samples;
            Mean = samples.Count > 0 ? samples.Average(s => s.Index) : 0;
            Days = samples.Select(s => s.Date.Date).Distinct().Count();
            _hours = samples
                .GroupBy(s => (DayOf(s.Date), s.Date.Hour))
                .ToDictionary(g => g.Key, g => new HourTraffic(g.Average(s => s.Index), g.Min(s => s.Index), g.Max(s => s.Index), g.Count()));
        }

        public IReadOnlyCollection<TrafficSample> Samples { get; }

        // Bütün ölçümlerin ortalaması: tarife süresinin karşılığı sayılan trafik
        public double Mean { get; }

        // Ölçümlerin kaç güne yayıldığı
        public int Days { get; }

        // Saatin gün türü ve saatindeki trafik; o saatte hiç ölçüm yoksa null
        public HourTraffic? At(DateTime time) => _hours.GetValueOrDefault((DayOf(time), time.Hour));

        public static ServiceDay DayOf(DateTime date) => date.DayOfWeek switch
        {
            DayOfWeek.Saturday => ServiceDay.Saturday,
            DayOfWeek.Sunday => ServiceDay.Sunday,
            _ => ServiceDay.Weekday
        };
    }

    public class TrafficService(IHttpClientFactory httpClientFactory, IWebHostEnvironment env, ILogger<TrafficService> logger)
    {
        public const string HttpClientName = "IbbTraffic";

        // Son 1 günün 5 dakikalık ölçümleri
        private const string Url = "https://api.ibb.gov.tr/tkmservices/api/TrafficData/v1/TrafficIndexHistory/1/5M";

        // Son 28 günün saatlik ölçümleri (olağan trafik profili)
        private const string ProfileUrl = "https://api.ibb.gov.tr/tkmservices/api/TrafficData/v1/TrafficIndexHistory/28/H";

        // Servis 5 dakikada bir güncelleniyor; daha sık sormanın anlamı yok
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

        // Son ölçüm bundan eskiyse canlı sayılmaz (servis takılmış olabilir)
        private static readonly TimeSpan MaxAge = TimeSpan.FromHours(1);

        // Profil günde bir yenilenir (bir günlük ekleme 28 günün ortalamasını az değiştirir); alınamazsa 1 saat sonra yeniden denenir
        private static readonly TimeSpan ProfileAge = TimeSpan.FromDays(1);
        private static readonly TimeSpan ProfileRetry = TimeSpan.FromHours(1);

        private readonly SemaphoreSlim _lock = new(1, 1);   // aynı anda gelen aramalar servise tek istek atsın
        private readonly SemaphoreSlim _profileLock = new(1, 1);
        private TrafficStatus _cached = TrafficStatus.Unknown;
        private TrafficProfile? _profile;
        private DateTime _profileFetchedAt = DateTime.MinValue;   // profilin İBB'den alındığı an (diskten okunan dahil)
        private DateTime _profileTriedAt = DateTime.MinValue;     // son deneme (başarısız olsa da)

        private string ProfileFile => Path.Combine(env.ContentRootPath, "App_Data", "trafik-profil.json");

        // Son 28 günün saatlik profili; hiç alınamadıysa null (ileri saatte trafik bilinmez, canlıda son 24 saat ortalaması kullanılır)
        public async Task<TrafficProfile?> GetProfileAsync()
        {
            if (!ProfileStale())
                return _profile;

            await _profileLock.WaitAsync();
            try
            {
                if (_profile == null && _profileTriedAt == DateTime.MinValue)
                    LoadProfile();   // açılışta önce disk
                if (!ProfileStale())
                    return _profile;

                _profileTriedAt = DateTime.Now;
                if (await FetchProfileAsync() is List<TrafficSample> samples)
                {
                    _profile = new TrafficProfile(samples);
                    _profileFetchedAt = DateTime.Now;
                    SaveProfile(samples);
                }
                return _profile;   // alınamadıysa eski profil (varsa) kullanılmaya devam eder
            }
            finally
            {
                _profileLock.Release();
            }
        }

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

        // Profil yenilenmeli mi: hiç yoksa ya da bir günden eskiyse (son başarısız denemeden 1 saat geçmeden tekrar sorulmaz)
        private bool ProfileStale() =>
            (_profile == null || DateTime.Now - _profileFetchedAt > ProfileAge) && DateTime.Now - _profileTriedAt > ProfileRetry;

        // Cevap canlıyla aynı biçimde, saatlik: [{"TrafficIndex":62,"TrafficIndexDate":"2026-12-08T08:00:00"}, ...]
        private async Task<List<TrafficSample>?> FetchProfileAsync()
        {
            try
            {
                var client = httpClientFactory.CreateClient(HttpClientName);
                using var doc = JsonDocument.Parse(await client.GetStringAsync(ProfileUrl));
                var samples = doc.RootElement.EnumerateArray()
                    .Select(x => new TrafficSample(x.GetProperty("TrafficIndex").GetInt32(), x.GetProperty("TrafficIndexDate").GetDateTime()))
                    .ToList();
                if (samples.Count == 0)
                {
                    logger.LogWarning("İBB trafik geçmişi boş geldi");
                    return null;
                }
                return samples;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException
                                          or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                logger.LogWarning("İBB trafik geçmişi alınamadı: {Reason}", e.Message);
                return null;
            }
        }

        // Diskteki profil: dosyanın yazılma zamanı alınma zamanı sayılır (eskiyse ilk aramada yenilenir)
        private void LoadProfile()
        {
            try
            {
                if (!File.Exists(ProfileFile))
                    return;
                var samples = JsonSerializer.Deserialize<List<TrafficSample>>(File.ReadAllText(ProfileFile));
                if (samples is { Count: > 0 })
                {
                    _profile = new TrafficProfile(samples);
                    _profileFetchedAt = File.GetLastWriteTime(ProfileFile);
                }
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
            {
                logger.LogWarning("Trafik profili diskten okunamadı: {Reason}", e.Message);
            }
        }

        private void SaveProfile(List<TrafficSample> samples)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ProfileFile)!);
                File.WriteAllText(ProfileFile, JsonSerializer.Serialize(samples));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning("Trafik profili diske yazılamadı: {Reason}", e.Message);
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
