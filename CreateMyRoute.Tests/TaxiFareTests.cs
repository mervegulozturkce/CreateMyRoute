// ============================================================
// TaxiFareTests.cs — taksi ücreti (İBB tarifesi, 20.07.2026), taksimetre gibi birimle
// İçindekiler:
//   - Trafik yoksa açılış + tamamlanan 100 m birimleri × birim ücret (alt ve üst uç aynı)
//   - Trafiğin eklediği tam dakikalar üst uca birim zaman ücretiyle eklenir
//   - Kısa yolda en az ücret (indi-bindi) alınır
//   - Gezide her yer arası ayrı taksi: açılış ve en az ücret her binişte
// ============================================================
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class TaxiFareTests
    {
        private static readonly TaxiTariff Yellow = TestData.Fares.Taxi[0];

        [Fact]
        public void NoTraffic_OpeningPlusDistanceUnits()
        {
            // 71,94 + 100 birim × 4,80 = 551,94
            Assert.Equal((552, 552), TaxiFare.Estimate(Yellow, 10_000, 1200, 1200));
        }

        [Fact]
        public void UnfinishedUnit_IsNotCharged()
        {
            // 10.090 m = 100 tam birim (taksimetre birim dolunca ekler)
            Assert.Equal(TaxiFare.Estimate(Yellow, 10_000, 1200, 1200), TaxiFare.Estimate(Yellow, 10_090, 1200, 1200));
        }

        [Fact]
        public void TrafficDelay_AddsFullMinutesToHighEnd()
        {
            // 10 dk 30 sn fazla → 10 tam dakika × 9,98 = 99,80 → 651,74
            Assert.Equal((552, 652), TaxiFare.Estimate(Yellow, 10_000, 1200, 1830));
        }

        [Fact]
        public void ShortTrip_PaysMinimum()
        {
            // 71,94 + 10 × 4,80 = 119,94 < 230
            Assert.Equal((230, 230), TaxiFare.Estimate(Yellow, 1_000, 180, 200));
        }

        [Fact]
        public void BlackTaxi_UsesItsOwnTariff()
        {
            var black = TestData.Fares.Taxi.Single(t => t.Name == "Siyah taksi");
            // 122,30 + 100 × 8,15 = 937,30
            Assert.Equal((937, 937), TaxiFare.Estimate(black, 10_000, 1200, 1200));
        }

        [Fact]
        public void SeparateRides_EachPaysOpeningAndMinimum()
        {
            // İki kısa yolculuk: ikisi de en az 230 → 460 (tek taksiyle 2 km olsa 230 olurdu)
            var rides = new[] { (1_000.0, 180.0, 200.0), (1_000.0, 180.0, 200.0) };
            Assert.Equal((460, 460), TaxiFare.EstimateRides(Yellow, rides));
            Assert.Equal((230, 230), TaxiFare.Estimate(Yellow, 2_000, 360, 400));
        }
    }
}
