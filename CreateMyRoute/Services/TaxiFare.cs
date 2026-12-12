// ============================================================
// TaxiFare.cs — taksiyle gidilirse ücret (İBB taksi ücret tarifesi)
// İçindekiler:
//   - TaxiTariff: bir taksi türünün açılış, km, dakika ve en az ücreti
//   - Tariffs: sarı, turkuaz, 8 kişilik sarı, siyah taksi (20.07.2026'dan geçerli tarife)
//   - Estimate: arabayla yolun mesafesi ve süresinden en az / en çok ücret
// ============================================================
// Kaynak: İBB Toplu Ulaşım Hizmetleri Müdürlüğü, "Taksi Taşımacılığı Segmentleri ve Ücret Tarifesi"
// (https://tuhim.ibb.gov.tr/ucret-tarifeler/), 17.07.2026 tarih ve 813 sayılı İBB Meclis Kararı, 20.07.2026'dan geçerli.
// Tarife değişince buradaki rakamlar elle güncellenir (PDF; okunabilir bir servisi yok).
//
// Taksimetre hız dönüşüm hızının (12,5 km/sa) altına düşünce mesafe yerine zamana göre işler. Yolculukta ne kadar
// yavaş gidileceği bilinmediği için ücret aralıkla verilir:
//   en az  = açılış + km × mesafe                        (hiç yavaşlamadan)
//   en çok = en az + dakika ücreti × trafiğin eklediği süre  (trafikteki fazla süre hep yavaş geçerse; bu sürede
//            gidilen mesafe ayrıca sayılmaz ama küçük olduğu için yok sayılır, üst sınır biraz yüksek kalabilir)
// İkisi de tarifenin "yolculuk başına minimum ücret"inden az olamaz. Köprü / otoyol ücreti dahil değil.
namespace CreateMyRoute.Services
{
    public record TaxiTariff(string Name, decimal Opening, decimal PerKm, decimal PerMinute, decimal Minimum);

    public static class TaxiFare
    {
        public static readonly IReadOnlyList<TaxiTariff> Tariffs = new[]
        {
            new TaxiTariff("Sarı taksi", 71.94m, 47.92m, 9.98m, 230.00m),
            new TaxiTariff("Turkuaz taksi", 82.73m, 55.10m, 11.47m, 265.00m),
            new TaxiTariff("8 kişilik sarı taksi", 93.52m, 62.29m, 12.97m, 300.00m),
            new TaxiTariff("Siyah taksi", 122.30m, 81.46m, 16.96m, 400.00m)
        };

        // meters: yol mesafesi, freeFlowSeconds: trafiksiz süre, trafficSeconds: trafikle süre. TL, tam sayıya yuvarlı
        public static (int Low, int High) Estimate(TaxiTariff tariff, double meters, double freeFlowSeconds, double trafficSeconds)
        {
            decimal low = tariff.Opening + tariff.PerKm * (decimal)(meters / 1000);
            decimal slowMinutes = (decimal)(Math.Max(0, trafficSeconds - freeFlowSeconds) / 60);
            decimal high = low + tariff.PerMinute * slowMinutes;
            return (Round(Math.Max(low, tariff.Minimum)), Round(Math.Max(high, tariff.Minimum)));
        }

        private static int Round(decimal tl) => (int)Math.Round(tl, MidpointRounding.AwayFromZero);
    }
}
