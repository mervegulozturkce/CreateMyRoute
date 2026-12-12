// ============================================================
// TaxiFareTests.cs — taksi ücreti (İBB tarifesi, 20.07.2026)
// İçindekiler:
//   - Trafik yoksa ücret açılış + km × mesafe (alt ve üst uç aynı)
//   - Trafiğin eklediği süre üst uca dakika ücretiyle eklenir
//   - Kısa yolda en az ücret (indi-bindi) alınır
// ============================================================
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class TaxiFareTests
    {
        private static readonly TaxiTariff Yellow = TaxiFare.Tariffs[0];

        [Fact]
        public void NoTraffic_OpeningPlusDistance()
        {
            // 71,94 + 10 × 47,92 = 551,14
            Assert.Equal((551, 551), TaxiFare.Estimate(Yellow, 10_000, 1200, 1200));
        }

        [Fact]
        public void TrafficDelay_AddsTimeChargeToHighEnd()
        {
            // 10 dk fazla süre × 9,98 = 99,80 → 650,94
            Assert.Equal((551, 651), TaxiFare.Estimate(Yellow, 10_000, 1200, 1800));
        }

        [Fact]
        public void ShortTrip_PaysMinimum()
        {
            // 71,94 + 1 × 47,92 = 119,86 < 230
            Assert.Equal((230, 230), TaxiFare.Estimate(Yellow, 1_000, 180, 200));
        }

        [Fact]
        public void BlackTaxi_UsesItsOwnTariff()
        {
            var black = TaxiFare.Tariffs.Single(t => t.Name == "Siyah taksi");
            // 122,30 + 10 × 81,46 = 936,90
            Assert.Equal((937, 937), TaxiFare.Estimate(black, 10_000, 1200, 1200));
        }
    }
}
