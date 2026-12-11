// ============================================================
// RangeTests.cs — olağan trafik profili, yolculuğun sonraki saatlerinin trafiği ve sürenin en iyi / en kötü aralığı
// İçindekiler:
//   - TrafficProfile: gün türü + saate göre ortalama, en az, en çok; genel ortalama, gün sayısı
//   - TrafficStatus.UsualAt / Compared: seçilen saatin olağan trafiği, canlı ölçümün 28 günlük ortalamayla karşılaştırılması
//   - TrafficStatus.IndexAt / HourlyFactors / SpreadAt: yola çıkılan saatte canlı, sonraki saatlerde o saatin olağanı
//   - DepartureBoard.TrafficAt: saate göre karayolu katsayısı; Schedule ve Dijkstra'nın bunu kullanması
//   - RouteResult.Range: karayolu trafiği, raylı sefer aralığı, Marmaray bekleme aralığı; aralıktan uzun bekleme sabit
// ============================================================
using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class RangeTests
    {
        private static int At(int hour, int minute) => hour * 3600 + minute * 60;

        // 7 Aralık 2026 pazartesi, 12 Aralık 2026 cumartesi
        private static TrafficProfile Profile() => new(new[]
        {
            new TrafficSample(60, new DateTime(2026, 12, 7, 8, 0, 0)),
            new TrafficSample(5, new DateTime(2026, 12, 7, 3, 0, 0)),
            new TrafficSample(50, new DateTime(2026, 12, 8, 8, 0, 0)),
            new TrafficSample(70, new DateTime(2026, 12, 9, 8, 0, 0)),
            new TrafficSample(20, new DateTime(2026, 12, 12, 8, 0, 0)),
        });

        [Fact]
        public void Profile_GroupsByDayTypeAndHour()
        {
            var profile = Profile();

            var weekday = profile.At(new DateTime(2026, 12, 10, 8, 30, 0))!;   // perşembe 08:30 → hafta içi 08:00
            Assert.Equal(60, weekday.Mean);
            Assert.Equal(50, weekday.Min);
            Assert.Equal(70, weekday.Max);
            Assert.Equal(3, weekday.Days);
            Assert.Equal(20, profile.At(new DateTime(2026, 12, 19, 8, 10, 0))!.Mean);   // cumartesi
            Assert.Null(profile.At(new DateTime(2026, 12, 13, 8, 0, 0)));                // pazar: ölçüm yok
            Assert.Equal(41, profile.Mean);
            Assert.Equal(4, profile.Days);
        }

        [Fact]
        public void UsualAt_UsesThatHoursMean_ComparedToOverallMean()
        {
            var status = TrafficStatus.UsualAt(Profile(), new DateTime(2026, 12, 10, 8, 30, 0));

            Assert.True(status.Usual);
            Assert.Equal(60, status.Index);
            Assert.Equal(41, status.Average);
            Assert.Equal(1.6 / 1.41, status.Factor, precision: 3);   // otobüs: tarife süresi ortalama trafik
            Assert.Equal(1.6, status.FreeFlowFactor, precision: 3);   // minibüs: trafiksiz süre
            Assert.Null(TrafficStatus.UsualAt(Profile(), new DateTime(2026, 12, 13, 8, 0, 0)).Index);   // o saatte ölçüm yok
            Assert.Null(TrafficStatus.UsualAt(null, DateTime.Now).Index);                             // geçmiş alınamadı
        }

        [Fact]
        public void Compared_LiveIndexAgainstProfileMean()
        {
            var live = new TrafficStatus(54, DateTime.Now, DateTime.Now, 30.6);

            var compared = live.Compared(Profile());
            Assert.Equal(41, compared.Average);
            Assert.Equal(4, compared.AverageDays);
            Assert.False(compared.Usual);
            Assert.Same(live, live.Compared(null));   // geçmiş yoksa son 24 saat ortalaması kalır
        }

        // S →(metro M, 6 dk) X →(otobüs K, 10 dk) Y →(Marmaray, 5 dk) Z; yola çıkış 08:00
        private static RouteResult Route(int metroAt)
        {
            var t = new Timetable();
            t.Add("M", "S", "X", metroAt);
            t.Add("K", "X", "Y", At(8, 20));
            t.Add("K", "X", "Y", At(9, 0));
            var board = new DepartureBoard(new[] { t }, ranges: new Dictionary<string, (int, int)> { ["Marmaray"] = (8, 15) });

            var route = new RouteResult();
            route.Steps.Add(new Connection { From = "S", To = "X", Vehicle = "Metro", Line = "M", DurationSec = 6 * 60 });
            route.Steps.Add(new Connection { From = "X", To = "Y", Vehicle = "Otobüs", Line = "K", DurationSec = 10 * 60 });
            route.Steps.Add(new Connection { From = "Y", To = "Z", Vehicle = "Marmaray", Line = "Marmaray", DurationSec = 5 * 60 });
            Assert.True(route.Schedule(board, At(8, 0)));
            return route;
        }

        [Fact]
        public void Range_AddsEachKnownSpread()
        {
            // Metro 08:05 (5 dk bekleme, sefer aralığı 8 dk) → 08:11 X → otobüs 08:20 (aktarma payıyla 9 dk) → 08:30 Y →
            // Marmaray 8–15 dk (ortası 11,5) → ortadaki tahmin 46,5 dk
            var route = Route(At(8, 5));
            Assert.Equal((int)(46.5 * 60), route.EstimatedSeconds);

            var (best, worst) = route.Range(_ => (0.8, 1.5), line => line == "M" ? 8 * 60 : null);

            // En iyi: metro hemen (0) + 6 + otobüs beklemesi sabit 9 + 10 × 0,8 + Marmaray 8 + 5 = 36 dk
            Assert.Equal(36 * 60, best);
            // En kötü: metro 8 + 6 + 9 + 10 × 1,5 + Marmaray 15 + 5 = 58 dk
            Assert.Equal(58 * 60, worst);
        }

        [Fact]
        public void Range_WaitLongerThanHeadwayIsFixed()
        {
            // Metro ilk treni 08:30: 30 dk bekleme aralıktan (8 dk) uzun, trenin geçişi belirsiz değil → sabit
            var route = Route(At(8, 30));
            var (best, worst) = route.Range(_ => (1, 1), line => line == "M" ? 8 * 60 : null);

            Assert.Equal(route.EstimatedSeconds - (15 * 60 - 8 * 60) / 2, best);    // yalnızca Marmaray payı
            Assert.Equal(route.EstimatedSeconds + (15 * 60 - 8 * 60) / 2, worst);
        }

        [Fact]
        public void LaterHours_UseThatHoursUsualTraffic()
        {
            // Perşembe 07:40, canlı indeks 30; profilde hafta içi 08:00 ortalaması 60 (en az 50, en çok 70), 09:00'da ölçüm yok
            var departAt = new DateTime(2026, 12, 10, 7, 40, 0);
            var live = new TrafficStatus(30, departAt, departAt, 30).Compared(Profile());

            Assert.Equal(30, live.IndexAt(Profile(), departAt, 7));    // yola çıkılan saat: canlı
            Assert.Equal(60, live.IndexAt(Profile(), departAt, 8));    // sonraki saat: o saatin olağanı
            Assert.Equal(30, live.IndexAt(Profile(), departAt, 9));    // ölçüm yok: uygulanan indeks
            var factors = live.HourlyFactors(Profile(), departAt)!;
            Assert.Equal(48, factors.Count);
            Assert.Equal(1, factors[7]);
            Assert.Equal(1.6 / 1.3, factors[8], precision: 3);
            Assert.Equal((1, 1), live.SpreadAt(Profile(), departAt, 7));   // canlı ölçülen saatte aralık yok
            var (low, high) = live.SpreadAt(Profile(), departAt, 8);
            Assert.Equal(1.5 / 1.6, low, precision: 3);
            Assert.Equal(1.7 / 1.6, high, precision: 3);
            Assert.Null(live.HourlyFactors(null, departAt));                // geçmiş yok: saat saat katsayı yok
        }

        private static double[] Factors(int hour, double factor)
        {
            var factors = Enumerable.Repeat(1.0, 48).ToArray();
            factors[hour] = factor;
            return factors;
        }

        [Fact]
        public void DepartureBoard_TrafficOnlyOnRoadByHour()
        {
            var board = new DepartureBoard(roadTraffic: Factors(9, 1.5));
            var bus = new Connection { From = "A", To = "B", Vehicle = "Otobüs", Line = "K", DurationSec = 600 };
            var metro = new Connection { From = "A", To = "B", Vehicle = "Metro", Line = "M", DurationSec = 600 };

            Assert.Equal(1, board.TrafficAt(bus, At(8, 59)));
            Assert.Equal(1.5, board.TrafficAt(bus, At(9, 0)));
            Assert.Equal(1, board.TrafficAt(metro, At(9, 0)));
            Assert.Equal(1, board.MinTraffic);
            Assert.Equal(1, DepartureBoard.Empty.TrafficAt(bus, At(9, 0)));
        }

        [Fact]
        public void Schedule_EachRoadStepAtItsOwnHoursTraffic()
        {
            // 08:40 yola çıkış, otobüs saati bilinmiyor (10 dk bekleme) → 08:50 biniş, ilk adım 08:00 saatinde (katsayı 1),
            // ikinci adım 09:20'de başlar (09:00 saatinin katsayısı 1,5)
            var board = new DepartureBoard(roadTraffic: Factors(9, 1.5));
            var route = new RouteResult();
            route.Steps.Add(new Connection { From = "S", To = "X", Vehicle = "Otobüs", Line = "K", DurationSec = 30 * 60 });
            route.Steps.Add(new Connection { From = "X", To = "Y", Vehicle = "Otobüs", Line = "K", DurationSec = 30 * 60 });
            Assert.True(route.Schedule(board, At(8, 40)));

            Assert.Equal(30 * 60, route.StepSeconds(0));
            Assert.Equal(45 * 60, route.StepSeconds(1));
        }

        [Fact]
        public void Dijkstra_UsesTheHoursTraffic()
        {
            // S → Y: otobüs 40 dk ya da metro 50 dk (ikisinin de saati bilinmiyor, 10 dk bekleme)
            var g = new Graph();
            foreach (var s in new[] { "S", "Y" })
                g.AddStop(s);
            TestData.Add(g, "S", "Y", "Otobüs", "K", 40);
            TestData.Add(g, "S", "Y", "Metro", "M", 50);

            var calm = Dijkstra.FindFastest(g, "S", "Y", departures: new DepartureBoard(), startClock: At(8, 0))!;
            Assert.Equal("K", calm.Steps[0].Line);
            // Binişte (08:10) saat 08:00'in trafiği otobüsü 1,5 katına (60 dk) çıkarıyor: metro daha hızlı
            var busy = Dijkstra.FindFastest(g, "S", "Y", departures: new DepartureBoard(roadTraffic: Factors(8, 1.5)), startClock: At(8, 0))!;
            Assert.Equal("M", busy.Steps[0].Line);
        }
    }
}
