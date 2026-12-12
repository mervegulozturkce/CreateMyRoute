// ============================================================
// TransitFareTests.cs — toplu taşıma ücreti (İstanbulkart tam, İBB tarifesi 20.07.2026)
// İçindekiler:
//   - Aktarma basamakları ve 120 dk aktarma süresi
//   - Metrobüs / Marmaray durak sayısına göre, aktarma indirimi almaz ama aktarma sayılır
//   - Vapur: iskele çifti, aktarmayla deniz aktarma ücreti, Adalar, tabloda olmayan çift
//   - Tarifesi farklı otobüs hatları (aralık), minibüs km, dolmuş hattı
//   - LegsOf: rotayı binişlere böler, yürüme ücretsiz
// ============================================================
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class TransitFareTests
    {
        private static FareLeg Leg(string vehicle, string line, int start = 0, int hops = 1, string from = "A", string to = "B", double? km = null) =>
            new(vehicle, line, from, to, hops, start, km);

        private static decimal Total(params FareLeg[] legs) => TransitFare.Compute(legs, TestData.Fares).Low;

        [Fact]
        public void Transfers_GetCheaper()
        {
            // 46,20 + 34,40 + 26,42 + 17,18 + 17,18
            Assert.Equal(141.38m, Total(Leg("Otobüs", "500"), Leg("Metro", "M2", 10), Leg("Tramvay", "T1", 20), Leg("Otobüs", "28", 30), Leg("Metro", "M1A", 40)));
        }

        [Fact]
        public void AfterTransferWindow_FullFareAgain() =>
            Assert.Equal(92.40m, Total(Leg("Otobüs", "500"), Leg("Otobüs", "28", 130)));

        [Fact]
        public void Metrobus_ByStopCount_CountsAsTransferForNext() =>
            Assert.Equal(52.81m + 34.40m, Total(Leg("Metrobüs", "34", hops: 5), Leg("Otobüs", "28", 20)));

        [Fact]
        public void Marmaray_ByStationCount_NoDiscount() =>
            Assert.Equal(46.20m + 47.74m, Total(Leg("Metro", "M4"), Leg("Marmaray", "Marmaray", 10, hops: 10)));

        [Fact]
        public void Ferry_PairFare_TransferFare_Islands_Unknown()
        {
            Assert.Equal(65.21m, Total(Leg("Vapur", "x", from: "Kadıköy", to: "Karaköy")));
            Assert.Equal(46.20m + 41.43m, Total(Leg("Metro", "M4"), Leg("Vapur", "x", 10, from: "Üsküdar", to: "Karaköy")));
            Assert.Equal(151.23m, Total(Leg("Vapur", "x", from: "Kabataş", to: "Büyükada")));

            var unknown = TransitFare.Compute(new[] { Leg("Vapur", "x", from: "Üsküdar", to: "Karaköy") }, TestData.Fares);
            Assert.Equal(0m, unknown.Low);
            Assert.Single(unknown.Unknown);
        }

        [Fact]
        public void SpecialBus_OwnFare_AndRangeWhenFareChangesOnTheWay()
        {
            Assert.Equal(46.20m + 92.40m, Total(Leg("Metro", "M2"), Leg("Otobüs", "25G", 10)));
            var r = TransitFare.Compute(new[] { Leg("Otobüs", "76D") }, TestData.Fares);
            Assert.Equal((46.20m, 79.28m), (r.Low, r.High));
            Assert.True(r.HasRange);
        }

        [Fact]
        public void Minibus_ByKm_DolmusByLine_NotInTransferChain()
        {
            Assert.Equal(45m, Total(Leg("Minibüs", "x", km: 5)));
            Assert.Equal(52m + 1.50m * 5, Total(Leg("Minibüs", "x", km: 24.2)));
            Assert.Equal(130m, Total(Leg("Dolmuş", "D31")));
            // minibüsten sonra otobüs yine ilk biniş
            Assert.Equal(43m + 46.20m, Total(Leg("Minibüs", "x", km: 2), Leg("Otobüs", "500", 10)));
            Assert.Single(TransitFare.Compute(new[] { Leg("Dolmuş", "BŞK3") }, TestData.Fares).Unknown);
        }

        [Fact]
        public void LegsOf_GroupsStepsAndSkipsWalking()
        {
            var route = new RouteResult();
            foreach (var (from, to, vehicle, line) in new[]
                     { ("A", "B", "Metrobüs", "34"), ("B", "C", "Metrobüs", "34"), ("C", "D", WalkingNetworkBuilder.Vehicle, ""), ("D", "E", "Otobüs", "28") })
                route.Steps.Add(new Connection { From = from, To = to, Vehicle = vehicle, Line = line, DurationSec = 120 });

            var legs = TransitFare.LegsOf(route, _ => null);

            Assert.Equal(2, legs.Count);
            Assert.Equal(("Metrobüs", 2, "A", "C"), (legs[0].Vehicle, legs[0].Hops, legs[0].From, legs[0].To));
            Assert.Equal(39.57m + 34.40m, TransitFare.Compute(legs, TestData.Fares).Low);
        }
    }
}
