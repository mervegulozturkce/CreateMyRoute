// ============================================================
// TaxiFare.cs — taksiyle gidilirse ücret (İBB taksi ücret tarifesi)
// İçindekiler:
//   - TaxiTariff: bir taksi türünün açılış, 100 m, dakika ve en az ücreti
//   - Tariffs: sarı, turkuaz, 8 kişilik sarı, siyah taksi (20.07.2026'dan geçerli tarife)
//   - Estimate: bir taksi yolculuğunun ücreti (taksimetre gibi 100 m / 1 dk birimleriyle), en az / en çok
//   - EstimateRides: art arda ayrı taksilerle gidilirse toplam (gezi: her yer arası ayrı biniş)
// ============================================================
// Kaynak: İBB Toplu Ulaşım Hizmetleri Müdürlüğü, "Taksi Taşımacılığı Segmentleri ve Ücret Tarifesi"
// (https://tuhim.ibb.gov.tr/ucret-tarifeler/), 17.07.2026 tarih ve 813 sayılı İBB Meclis Kararı, 20.07.2026'dan geçerli.
// Tarife değişince buradaki rakamlar elle güncellenir (PDF; okunabilir bir servisi yok).
//
// Taksimetre gibi birimle sayılır: her tamamlanan 100 m'de "birim mesafe ücreti" (sarıda 4,80 TL), hız dönüşüm
// hızının (12,5 km/sa) altındayken her tamamlanan dakikada "birim zaman ücreti" (sarıda 9,98 TL). Yolculukta ne kadar
// yavaş gidileceği bilinmediği için ücret aralıkla verilir:
//   en az  = açılış + 100 m birimleri × birim mesafe ücreti                  (hiç yavaşlamadan)
//   en çok = en az + trafiğin eklediği tam dakikalar × birim zaman ücreti    (trafikteki fazla süre hep yavaş geçerse;
//            bu sürede gidilen mesafe ayrıca sayılmaz ama küçük olduğu için yok sayılır, üst sınır biraz yüksek kalabilir)
// İkisi de tarifenin "yolculuk başına minimum ücret"inden az olamaz; her binişte açılış ve en az ücret yeniden
// uygulanır (gezide her yer arası ayrı taksi: EstimateRides). Köprü / otoyol ücreti dahil değil.
namespace CreateMyRoute.Services
{
    // PerUnitDistance: her 100 m'nin ücreti, PerMinute: yavaşken her dakikanın ücreti (tarifedeki birim ücretler)
    public record TaxiTariff(string Name, decimal Opening, decimal PerUnitDistance, decimal PerMinute, decimal Minimum);

    public static class TaxiFare
    {
        public static readonly IReadOnlyList<TaxiTariff> Tariffs = new[]
        {
            // Açılış, birim mesafe (100 m), birim zaman (1 dk), yolculuk başına en az ücret
            new TaxiTariff("Sarı taksi", 71.94m, 4.80m, 9.98m, 230.00m),
            new TaxiTariff("Turkuaz taksi", 82.73m, 5.51m, 11.47m, 265.00m),
            new TaxiTariff("8 kişilik sarı taksi", 93.52m, 6.23m, 12.97m, 300.00m),
            new TaxiTariff("Siyah taksi", 122.30m, 8.15m, 16.96m, 400.00m)
        };

        // meters: yol mesafesi, freeFlowSeconds: trafiksiz süre, trafficSeconds: trafikle süre. TL, tam sayıya yuvarlı
        public static (int Low, int High) Estimate(TaxiTariff tariff, double meters, double freeFlowSeconds, double trafficSeconds)
        {
            decimal low = tariff.Opening + tariff.PerUnitDistance * (int)Math.Floor(meters / 100);
            int slowMinutes = (int)Math.Floor(Math.Max(0, trafficSeconds - freeFlowSeconds) / 60);
            decimal high = low + tariff.PerMinute * slowMinutes;
            return (Round(Math.Max(low, tariff.Minimum)), Round(Math.Max(high, tariff.Minimum)));
        }

        // Art arda ayrı taksi yolculukları (her birinde açılış ve en az ücret ayrı): toplam en az / en çok
        public static (int Low, int High) EstimateRides(TaxiTariff tariff,
            IEnumerable<(double Meters, double FreeFlowSeconds, double TrafficSeconds)> rides)
        {
            int low = 0, high = 0;
            foreach (var (meters, free, traffic) in rides)
            {
                var (l, h) = Estimate(tariff, meters, free, traffic);
                low += l;
                high += h;
            }
            return (low, high);
        }

        private static int Round(decimal tl) => (int)Math.Round(tl, MidpointRounding.AwayFromZero);
    }
}
