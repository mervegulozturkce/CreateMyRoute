// ============================================================
// RangeTests.cs — olağan trafik profili ve sürenin en iyi / en kötü aralığı
// İçindekiler:
//   - TrafficProfile: gün türü + saate göre ortalama, en az, en çok; genel ortalama, gün sayısı
//   - TrafficStatus.UsualAt / Compared: seçilen saatin olağan trafiği, canlı ölçümün 28 günlük ortalamayla karşılaştırılması
//   - RouteResult.Range: karayolu trafiği, raylı sefer aralığı, Marmaray bekleme aralığı; aralıktan uzun bekleme sabit
// ============================================================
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
    }
}
