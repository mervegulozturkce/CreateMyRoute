// ============================================================
// WaitingTests.cs — durakta bekleme: durağa varış saatinden sonra gelen ilk araç
// İçindekiler:
//   - Searching.LowerBound: aranandan küçük olmayan ilk eleman
//   - Timetable.Next: sonraki sefer, yön ayrımı, saati olmayan bağlantıda durağın saatleri
//   - GtfsTrip.PassAt: ara durağa geliş seferin kendi süresiyle (sabah / akşam farklı)
//   - DistanceShare: sefer süresinin duraklar arasına mesafeyle orantılı payı, konum yoksa eşit
//   - DepartureBoard: bilinmeyen hat, gece yarısını geçen sefer (dünün tablosu), seferi kalmayan hat
//   - Dijkstra: bekleme seçimi değiştirir, aynı hatta devam eden beklemez, aktarmada bekler, seferi kalmayan hat kullanılmaz
//   - RouteResult.Schedule: binişler ve parçalardaki bekleme; bilinmeyen beklemeye 10 dk tahmin
//   - Ride: binilen seferin kendi süresi (sabah / akşam farklı), aynı araçta devam, trafik katsayısı
//   - BusNetworkBuilder / FerryTimetableService: geçiş saatleri tabloya
// ============================================================
using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class WaitingTests
    {
        private static int At(int hour, int minute) => hour * 3600 + minute * 60;

        [Fact]
        public void LowerBound_FindsFirstNotSmaller()
        {
            var list = new List<int> { 10, 20, 20, 30 };

            Assert.Equal(0, Searching.LowerBound(list, 5));
            Assert.Equal(1, Searching.LowerBound(list, 20));    // eşitlerin ilki
            Assert.Equal(3, Searching.LowerBound(list, 21));
            Assert.Equal(4, Searching.LowerBound(list, 31));    // hepsi küçük
            Assert.Equal(0, Searching.LowerBound(new List<int>(), 1));
        }

        [Fact]
        public void Timetable_NextIsFirstAtOrAfter_DirectionSeparate()
        {
            var t = new Timetable();
            t.Add("30D", "A", "B", At(8, 30));
            t.Add("30D", "A", "B", At(8, 10));   // sırasız eklenir
            t.Add("30D", "A", "Z", At(8, 12));   // karşı yön aynı durakta

            Assert.Equal(At(8, 10), t.Next("30D", "A", "B", At(8, 0)));
            Assert.Equal(At(8, 10), t.Next("30D", "A", "B", At(8, 10)));   // tam o anda gelen
            Assert.Equal(At(8, 30), t.Next("30D", "A", "B", At(8, 11)));   // karşı yöndeki 08:12 sayılmaz
            Assert.Null(t.Next("30D", "A", "B", At(9, 0)));               // son sefer geçti
            Assert.Equal(At(8, 10), t.Next("30D", "A", "Q", At(8, 0)));   // bu bağlantının saati yok: duraktan geçişler
            Assert.True(t.HasLine("30D"));
            Assert.False(t.Knows("30D", "B", "A"));
        }

        [Fact]
        public void PassAt_UsesEachTripsOwnDuration()
        {
            // Sabah seferi 40 dk, akşam seferi 80 dk sürüyor; ara durak yolun yarısında
            var morning = new GtfsTrip(At(7, 0), 40 * 60, null);
            var evening = new GtfsTrip(At(18, 0), 80 * 60, null);

            Assert.Equal(At(7, 20), morning.PassAt(0.5));    // 40 dk'nın yarısı
            Assert.Equal(At(18, 40), evening.PassAt(0.5));   // 80 dk'nın yarısı
            Assert.Equal(At(7, 0), morning.PassAt(0));
            Assert.Equal(At(7, 40), morning.PassAt(1));
        }

        [Fact]
        public void DistanceShare_ProportionalOrEqual()
        {
            Assert.Equal(new[] { 0.1, 0.9 }, DistanceShare.Shares(new double?[] { 2000, 18000 }));   // 2 km ve 20 km'lik ekspres
            Assert.Equal(new[] { 0.0, 0.1, 1.0 }, DistanceShare.Cumulative(new double?[] { 2000, 18000 }));
            Assert.Equal(new[] { 0.5, 0.5 }, DistanceShare.Shares(new double?[] { 2000, null }));     // konum yok: eşit
            Assert.Equal(new[] { 0.5, 0.5 }, DistanceShare.Shares(new double?[] { 0, 0 }));          // hepsi aynı yerde: eşit
            Assert.Empty(DistanceShare.Shares(new double?[0]));
        }

        [Fact]
        public void DepartureBoard_KnownUnknownNoService()
        {
            var t = new Timetable();
            t.Add("30D", "A", "B", At(8, 10));
            var board = new DepartureBoard(new[] { t });

            var bus = new Connection { From = "A", To = "B", Line = "30D", Vehicle = "Otobüs" };
            var metro = new Connection { From = "A", To = "B", Line = "M2", Vehicle = "Metro" };

            Assert.Equal(new Boarding(BoardingKind.Timed, 6 * 60, At(8, 10)), board.Board(bus, At(8, 4)));
            Assert.Equal(BoardingKind.Unknown, board.Board(metro, At(8, 4)).Kind);
            Assert.Equal(BoardingKind.NoService, board.Board(bus, At(8, 11)).Kind);
        }

        [Fact]
        public void DepartureBoard_RangeLineWaitsMiddle()
        {
            var board = new DepartureBoard(ranges: new Dictionary<string, (int, int)> { ["Marmaray"] = (8, 15) });

            var b = board.Board(new Connection { From = "A", To = "B", Line = "Marmaray" }, At(9, 0));

            Assert.Equal(BoardingKind.Range, b.Kind);
            Assert.Equal(690, b.WaitSec);   // 8 ile 15 dk'nın ortası: 11,5 dk
            Assert.Equal((8 * 60, 15 * 60), (b.MinSec, b.MaxSec));
            Assert.Equal(BoardingKind.Unknown, board.Board(new Connection { From = "A", To = "B", Line = "M11" }, At(9, 0)).Kind);
        }

        [Fact]
        public void DepartureBoard_NoMinibusOrDolmusBoardingAtNight()
        {
            var board = new DepartureBoard();
            var dolmus = new Connection { From = "A", To = "B", Line = "D31", Vehicle = "Dolmuş" };
            var minibus = new Connection { From = "A", To = "B", Line = "M1", Vehicle = "Minibüs" };
            var bus = new Connection { From = "A", To = "B", Line = "N1", Vehicle = "Otobüs" };

            Assert.Equal(BoardingKind.Unknown, board.Board(dolmus, At(22, 59)).Kind);
            Assert.Equal(BoardingKind.NoService, board.Board(dolmus, At(23, 0)).Kind);
            Assert.Equal(BoardingKind.NoService, board.Board(minibus, At(3, 0)).Kind);
            Assert.Equal(BoardingKind.NoService, board.Board(minibus, DepartureBoard.Day + At(1, 0)).Kind);   // ertesi gece
            Assert.Equal(BoardingKind.Unknown, board.Board(minibus, At(6, 0)).Kind);
            Assert.Equal(BoardingKind.Unknown, board.Board(bus, At(3, 0)).Kind);   // kural yalnız dolmuş / minibüs
        }

        // Halkalı ─20 dk─ X ─40 dk─ Gebze. Halkalı'dan 05:58–23:28, Gebze'den 06:05–23:20 kalkış.
        [Fact]
        public void Marmaray_BoardingOnlyBetweenFirstAndLastTrainAtThatStation()
        {
            var g = new Graph();
            foreach (var s in new[] { "Halkalı", "X", "Gebze" })
                g.AddStop(s);
            TestData.Add(g, "Halkalı", "X", "Marmaray", "Marmaray", 20);
            TestData.Add(g, "X", "Gebze", "Marmaray", "Marmaray", 40);
            var windows = StatedTripTimes.ServiceWindows(g);
            var board = new DepartureBoard(ranges: new Dictionary<string, (int, int)> { ["Marmaray"] = (8, 15) }, windows: windows);
            var toGebze = new Connection { From = "X", To = "Gebze", Line = "Marmaray", Vehicle = "Marmaray" };
            var toHalkali = new Connection { From = "X", To = "Halkalı", Line = "Marmaray", Vehicle = "Marmaray" };

            Assert.Equal((At(6, 18), At(23, 48)), windows[("X", "Gebze")]);      // Halkalı'dan + 20 dk
            Assert.Equal((At(6, 45), DepartureBoard.Day + At(0, 0)), windows[("X", "Halkalı")]);   // Gebze'den + 40 dk

            var first = board.Board(toGebze, At(6, 0));
            Assert.Equal(BoardingKind.Range, first.Kind);
            Assert.Equal(18 * 60, first.WaitSec);          // ilk tren 06:18'de geçer
            Assert.Equal(At(6, 18), first.At);
            Assert.Equal(690, board.Board(toGebze, At(12, 0)).WaitSec);   // gündüz 8–15 dk'nın ortası
            Assert.Equal(BoardingKind.NoService, board.Board(toGebze, At(23, 50)).Kind);   // son tren geçti
            Assert.Equal(BoardingKind.Range, board.Board(toHalkali, At(23, 55)).Kind);    // son tren 00:00'da geçer
            Assert.Equal(DepartureBoard.Day + At(6, 45), board.Board(toHalkali, DepartureBoard.Day + At(3, 0)).At);   // ertesi sabah
        }

        [Fact]
        public void F4_HoursFromMetroIstanbulAnnouncement()
        {
            var f4 = StatedTripTimes.WithStatedService(new MetroLine("F4", "Füniküler", new List<string> { "Aşiyan", "Hisarüstü" }, 2.5));
            var m4 = new MetroLine("M4", "Metro", new List<string> { "A", "B" }, 2);

            Assert.Equal(8 * 60, f4.Service!.HeadwaySec);
            Assert.Equal((6 * 3600, 24 * 3600), f4.Service.Hours[ServiceDay.Sunday]);
            Assert.Null(StatedTripTimes.WithStatedService(m4).Service);   // duyurusu olmayan hat değişmez
        }

        // F2 CSV'deki hat: graftaki süresiyle, 5 dk sıklık, pazar 07:30'da açılır (Time Out / Moovit, resmî değil)
        [Fact]
        public void F2_CsvLine_StatedHeadwayAndSundayHours()
        {
            var g = new Graph();
            foreach (var s in new[] { "Karaköy", "Tünel" })
                g.AddStop(s);
            TestData.Add(g, "Karaköy", "Tünel", "Füniküler", "F2", 1);

            var f2 = StatedTripTimes.CsvLine(g, "F2")!;
            Assert.Equal(new List<string> { "Karaköy", "Tünel" }, f2.Stations);
            Assert.Equal(5 * 60, f2.Service!.HeadwaySec);
            Assert.Equal(7 * 3600 + 30 * 60, f2.Service.Hours[ServiceDay.Sunday].Open);

            var departures = Enum.GetValues<ServiceDay>().ToDictionary(d => d, _ => new Timetable());
            RailNetworkBuilder.AddTrains(departures, f2, f2.Stations);
            var board = new DepartureBoard(new[] { departures[ServiceDay.Weekday] });
            var up = new Connection { From = "Karaköy", To = "Tünel", Line = "F2", Vehicle = "Füniküler", DurationSec = 60 };
            Assert.Equal(At(7, 5), board.Board(up, At(7, 2)).At);   // 07:00, 07:05... kalkışlar
            Assert.Null(StatedTripTimes.CsvLine(g, "F9"));               // grafta olmayan hat
        }

        // S ─A (10 dk, 08:00)─ X ─B (5 dk; 08:11 ve 08:20)─ T. A X'e 08:10'da varır: 08:11'deki B'ye 1 dk kalır.
        [Fact]
        public void Transfer_NeedsAtLeastThreeMinutesToTheNextTimedVehicle()
        {
            var g = new Graph();
            foreach (var s in new[] { "S", "X", "T" })
                g.AddStop(s);
            TestData.Add(g, "S", "X", "Otobüs", "A", 10);
            TestData.Add(g, "X", "T", "Otobüs", "B", 5);
            var t = new Timetable();
            t.Add("A", "S", "X", At(8, 0));
            t.Add("B", "X", "T", At(8, 11));
            t.Add("B", "X", "T", At(8, 20));
            var board = new DepartureBoard(new[] { t });

            var route = Dijkstra.FindFastest(g, "S", "T", departures: board, startClock: At(8, 0))!;
            route.Schedule(board, At(8, 0));

            Assert.Equal(At(8, 20), route.Boardings[1].At);   // 08:11'deki B'ye 1 dk kalıyordu: pay 3 dk
            Assert.Equal(10 * 60, route.Boardings[1].WaitSec);
            Assert.Equal(25, route.EstimatedMinutes);
            Assert.Equal(60, board.Board(g.GetNeighbors("X").First(c => c.To == "T"), At(8, 10)).WaitSec);   // ilk binişte pay yok
        }

        [Fact]
        public void Boards_UTurnOnTheSameLineIsANewBoarding()
        {
            var ab = new Connection { From = "A", To = "B", Line = "Marmaray", Vehicle = "Marmaray" };
            var bc = new Connection { From = "B", To = "C", Line = "Marmaray", Vehicle = "Marmaray" };
            var ba = new Connection { From = "B", To = "A", Line = "Marmaray", Vehicle = "Marmaray" };

            Assert.False(RouteResult.Boards(bc, "Marmaray", false, ab));   // aynı yöne devam: araçta kalır
            Assert.True(RouteResult.Boards(ba, "Marmaray", false, ab));    // geri dönüş: inip karşı yöndeki treni bekler
        }

        [Fact]
        public void DepartureBoard_YesterdaysAfterMidnightTrip()
        {
            // Dünün tarifesinde 24:20 (bugün 00:20) seferi
            var yesterday = new Timetable();
            yesterday.Add("N1", "A", "B", DepartureBoard.Day + At(0, 20));
            var board = new DepartureBoard(today: null, yesterday: new[] { yesterday });

            var b = board.Board(new Connection { From = "A", To = "B", Line = "N1" }, At(0, 5));

            Assert.Equal(15 * 60, b.WaitSec);
            Assert.Equal(At(0, 20), b.At);
        }

        // S ─A(10 dk)─ T: A 08:30'da geçiyor;  S ─B(20 dk)─ T: B 08:05'te geçiyor. Yola çıkış 08:01.
        private static (Graph Graph, DepartureBoard Board) TwoBuses()
        {
            var g = new Graph();
            g.AddStop("S");
            g.AddStop("T");
            TestData.Add(g, "S", "T", "Otobüs", "A", 10);
            TestData.Add(g, "S", "T", "Otobüs", "B", 20);
            var t = new Timetable();
            t.Add("A", "S", "T", At(8, 30));
            t.Add("B", "S", "T", At(8, 5));
            return (g, new DepartureBoard(new[] { t }));
        }

        [Fact]
        public void Dijkstra_WaitChangesChoice()
        {
            var (g, board) = TwoBuses();

            var withoutWait = Dijkstra.FindFastest(g, "S", "T")!;
            var withWait = Dijkstra.FindFastest(g, "S", "T", departures: board, startClock: At(8, 1))!;
            withWait.Schedule(board, At(8, 1));

            Assert.Equal("A", withoutWait.Steps.Single().Line);
            Assert.Equal("B", withWait.Steps.Single().Line);      // 4 dk bekle + 20 = 24 < 29 + 10
            Assert.Equal(24, withWait.EstimatedMinutes);
            Assert.Equal(4, withWait.WaitMinutes);
        }

        [Fact]
        public void Dijkstra_LineWithNoMoreTripsIsNotUsed()
        {
            var (g, board) = TwoBuses();

            var route = Dijkstra.FindFastest(g, "S", "T", departures: board, startClock: At(8, 10))!;   // B geçti

            Assert.Equal("A", route.Steps.Single().Line);
            Assert.Null(Dijkstra.FindFastest(g, "S", "T", departures: board, startClock: At(9, 0)));   // ikisi de geçti
        }

        // M (metro, saatsiz) S→X 6 dk; X ─yürü 3─ Y; Y ─K (otobüs) 5 dk─ T, K Y'den 08:15 ve 08:30'da geçiyor.
        // K ayrıca Y'den sonra T→U'ya devam ediyor (aynı hatta kalan beklemez).
        [Fact]
        public void Schedule_TransferWaitsForFirstBusAfterWalking()
        {
            var g = new Graph();
            foreach (var s in new[] { "S", "X", "Y", "T", "U" })
                g.AddStop(s);
            TestData.Add(g, "S", "X", "Metro", "M", 6);
            g.AddConnection(new Connection { From = "X", To = "Y", Vehicle = WalkingNetworkBuilder.Vehicle, Line = "", DurationSec = 180 });
            TestData.Add(g, "Y", "T", "Otobüs", "K", 5);
            TestData.Add(g, "T", "U", "Otobüs", "K", 5);
            var t = new Timetable();
            t.Add("K", "Y", "T", At(8, 15));
            t.Add("K", "Y", "T", At(8, 30));
            t.Add("K", "T", "U", At(8, 20));
            t.Add("K", "T", "U", At(8, 35));
            var board = new DepartureBoard(new[] { t });

            var route = Dijkstra.FindFastest(g, "S", "U", departures: board, startClock: At(8, 0))!;
            Assert.True(route.Schedule(board, At(8, 0)));

            // 08:00 metro (saati bilinmiyor: 10 dk tahmini bekleme) → 08:10 biniş → 08:16 X → yürü → 08:19 Y →
            // 08:30 otobüs (11 dk bekleme; 08:15'i kaçırdı) → 08:35 T → aynı otobüs → 08:40 U
            Assert.Equal(new[] { 0, 2 }, route.Boardings.Keys.Order());
            Assert.Equal(BoardingKind.Unknown, route.Boardings[0].Kind);
            Assert.Equal(DepartureBoard.UnknownWaitMinutes * 60, route.Boardings[0].WaitSec);
            Assert.Equal(11 * 60, route.Boardings[2].WaitSec);
            Assert.Equal(1, route.UnknownWaits);
            Assert.Equal(40, route.EstimatedMinutes);

            var legs = route.GetLegs();
            Assert.Equal(new[] { "M", "", "K" }, legs.Select(l => l.Line));
            Assert.Null(legs[1].Boarding);
            Assert.Equal(At(8, 30), legs[2].Boarding!.Value.At);
            Assert.Equal(2, legs[2].StopCount);
            Assert.Equal(16 * 60, legs[1].StartSec);   // yürüme 08:16'da başlar (gece uyarısı bu saate bakar)
            Assert.Equal(0, route.FirstWaitSeconds);   // ilk biniş (metro) tahmini 10 dk: yola geç çık denmez
        }

        [Fact]
        public void FirstWait_IsTheTimedFirstBoardingsWait()
        {
            // S → T otobüs K, 08:12'de geçiyor; 08:00'de yola çıkan 12 dk bekler: en geç 08:12'de çıkılabilir
            var g = new Graph();
            g.AddStop("S");
            g.AddStop("T");
            TestData.Add(g, "S", "T", "Otobüs", "K", 10);
            var t = new Timetable();
            t.Add("K", "S", "T", At(8, 12));
            var board = new DepartureBoard(new[] { t });

            var route = Dijkstra.FindFastest(g, "S", "T", departures: board, startClock: At(8, 0))!;
            route.Schedule(board, At(8, 0));

            Assert.Equal(12 * 60, route.FirstWaitSeconds);
            Assert.Equal(22, route.EstimatedMinutes);
            Assert.Equal(10 * 60, route.EstimatedSeconds - route.FirstWaitSeconds);
        }

        [Fact]
        public void Ride_UsesTheBoardedTripsOwnDuration()
        {
            // A → B → C, hat K. 08:00 seferi hızlı (A–B 3 dk, B–C 4 dk), 08:20 seferi yavaş (A–B 6 dk, B–C 8 dk).
            // Ortalama süre (DurationSec) 5 dk; bindiğin seferin kendi süresi kullanılır.
            var g = new Graph();
            foreach (var s in new[] { "A", "B", "C" })
                g.AddStop(s);
            TestData.Add(g, "A", "B", "Otobüs", "K", 5);
            TestData.Add(g, "B", "C", "Otobüs", "K", 5);
            var t = new Timetable();
            t.Add("K", "A", "B", At(8, 0), 3 * 60);
            t.Add("K", "B", "C", At(8, 3), 4 * 60);
            t.Add("K", "A", "B", At(8, 20), 6 * 60);
            t.Add("K", "B", "C", At(8, 26), 8 * 60);
            var board = new DepartureBoard(new[] { t });

            var morning = Dijkstra.FindFastest(g, "A", "C", departures: board, startClock: At(7, 58))!;
            Assert.True(morning.Schedule(board, At(7, 58)));
            Assert.Equal(2 + 3 + 4, morning.EstimatedMinutes);   // 2 dk bekle, 3 + 4 dk yol

            var later = Dijkstra.FindFastest(g, "A", "C", departures: board, startClock: At(8, 10))!;
            Assert.True(later.Schedule(board, At(8, 10)));
            Assert.Equal(10 + 6 + 8, later.EstimatedMinutes);    // 10 dk bekle, 6 + 8 dk yol
            Assert.Equal(14 * 60, later.TotalSeconds);
            Assert.Equal(14 * 60, later.GetLegs().Single().Seconds);

            // Trafik katsayısı seferin süresine de uygulanır (1,5 kat)
            var busy = g.WithTraffic(1.5);
            var slow = Dijkstra.FindFastest(busy, "A", "C", departures: board, startClock: At(7, 58))!;
            Assert.True(slow.Schedule(board, At(7, 58)));
            Assert.Equal(2 + 4.5 + 6, slow.EstimatedSeconds / 60.0, 1);
        }

        [Fact]
        public void BusNetworkBuilder_AddsPassTimesPerTrip()
        {
            var g = new Graph();
            var data = new GtfsData(
                new Dictionary<string, GtfsStop>
                {
                    ["1"] = new("1", "1", "Kadıköy", 40.99, 29.02),
                    ["2"] = new("2", "2", "Altıyol", 40.988, 29.029),
                    ["3"] = new("3", "3", "Moda", 40.984, 29.025)
                },
                new List<GtfsRoute>
                {
                    new("r1", "11ÇB", "Otobüs", new() { "1", "2", "3" }, 900, 2, null, new()
                    {
                        // Kadıköy–Altıyol 787 m, Altıyol–Moda 557 m: Altıyol yolun %58,6'sında
                        new GtfsTrip(At(7, 0), 600, new HashSet<ServiceDay> { ServiceDay.Weekday }),    // 10 dk: Altıyol 07:05:51
                        new GtfsTrip(At(18, 0), 1200, new HashSet<ServiceDay> { ServiceDay.Weekday })   // 20 dk: Altıyol 18:11:43
                    })
                },
                DateTime.Now);

            var update = BusNetworkBuilder.Apply(g, data, new Dictionary<string, StationPoint>());
            var weekday = update.Departures[ServiceDay.Weekday];

            Assert.Equal(At(7, 5) + 51, weekday.Next("11ÇB", "Altıyol", "Moda", At(6, 0)));
            Assert.Equal(At(18, 11) + 43, weekday.Next("11ÇB", "Altıyol", "Moda", At(7, 6)));
            Assert.Equal(At(7, 0), weekday.Next("11ÇB", "Kadıköy", "Altıyol", At(6, 0)));
            Assert.False(update.Departures[ServiceDay.Sunday].HasLine("11ÇB"));
        }

        [Fact]
        public void FerryParsePage_KeepsDepartureTimesAcrossMidnight()
        {
            const string page = """
                <title>Kadıköy - Karaköy - Eminönü Seferi | İç Hatlar</title>
                <table><tbody>
                <tr><td class="table-head" colspan="3">Hafta İçi</td></tr>
                <tr class="table-head-text"><td>Kadıköy</td><td>Karaköy</td><td>Eminönü</td></tr>
                <tr><td>07:00</td><td>07:20</td><td>07:25</td></tr>
                <tr><td>23:50</td><td>00:10</td><td>00:15</td></tr>
                <tr><td>00:30</td><td>00:50</td><td>00:55</td></tr>
                </tbody></table>
                """;

            var line = FerryTimetableService.ParsePage(page, "yedek")!;
            var fromKarakoy = line.Departures!.Where(d => d.From == "Karaköy").Select(d => d.Seconds).Order().ToList();

            Assert.Equal(new[] { At(7, 20), DepartureBoard.Day + At(0, 10), DepartureBoard.Day + At(0, 50) }, fromKarakoy);
            Assert.All(line.Departures!, d => Assert.Equal(new[] { ServiceDay.Weekday }, d.Days));
            Assert.Equal(20 * 60, line.Segments.Single(s => s.From == "Kadıköy").Seconds);   // süreler değişmedi
        }

        // Metro İstanbul hat sayfalarındaki "İşletme Bilgileri" metinleri (Aralık 2026, sitede yazıldığı gibi)
        [Theory]
        [InlineData("Sefer Süresi: 52 Dakika (Tek Yönde) İşletme Saatleri: 06.00 - 00.00 Günlük Yolcu Sayısı: 300.000 Günlük Sefer Sayısı: 386 (Tek Yönde) Sefer Sıklığı: 5 Dakika (Pik Saatte)",
                    300, "5 dk (Pik Saatte)")]
        [InlineData("Sefer Süresi: 32 Dakika (Tek Yönde) İşletme Saatleri: 06.00 - 00.00 Günlük Sefer Sayısı: 219 (Tek Yönde) Sefer Sıklığı: Yenikapı - Hacıosman Arası 3 dk. 55 sn. Sefer Sıklığı: Sanayi Mahallesi - Seyrantepe Arası 8,5 dk. (Gün boyu)",
                    235, "Yenikapı - Hacıosman Arası 3 dk 55 sn")]
        [InlineData("Sefer Süresi: 26 Dk. tek yönde İşletme Saatleri: 06.00 - 00.00 Günlük Yolcu Sayısı: 85.000 Sefer Sıklığı: 7 Daika Günlük Sefer Sayısı: 240 (Çift Yönde)",
                    420, "7 dk")]
        [InlineData("Sefer Süresi: 26 dakika tek yön İşletme Saatleri: 06.00 - 24.00 Sefer Sıklığı (pik saatte): 9 dakika", 540, "9 dk")]
        public void MetroParseService_HeadwayAndDailyHours(string text, int headway, string headwayText)
        {
            var s = MetroLinesService.ParseService(text)!;

            Assert.Equal(headway, s.HeadwaySec);
            Assert.Equal(headwayText, s.HeadwayText);
            Assert.All(Enum.GetValues<ServiceDay>(), day => Assert.Equal((At(6, 0), DepartureBoard.Day), s.Hours[day]));
        }

        [Fact]
        public void MetroParseService_DaySpecificHours()
        {
            var t3 = MetroLinesService.ParseService("Sefer Süresi: 20 Dakika İşletme Saatleri: Hafta İçi : 06.55 – 21.00 Cumartesi : 08.30 – 21.00 Pazar: 10:00 – 20:00 Günlük Yolcu Sayısı: 4.000 Günlük Sefer Sayısı: 81 Sefer Sıklığı: 10 Dakika (Pik Saatte)")!;
            Assert.Equal((At(6, 55), At(21, 0)), t3.Hours[ServiceDay.Weekday]);
            Assert.Equal((At(8, 30), At(21, 0)), t3.Hours[ServiceDay.Saturday]);
            Assert.Equal((At(10, 0), At(20, 0)), t3.Hours[ServiceDay.Sunday]);

            // M5: cuma 06.00'dan pazar 00.00'a kesintisiz (gece metrosu) → cumartesi bütün gün; pazar yazmıyor → hafta içi saatleri
            var m5 = MetroLinesService.ParseService("Sefer Süresi: 50 dakika (tek yönde) Hafta İçi İşletme Saatleri: 06.00-24.00 Hafta Sonu İşletme Saatleri: Gece Metrosu uygulaması kapsamında, cuma günü 06.00 ile pazar günü 00.00 arasında kesintisiz 66 saat hizmet verilmektedir. Günlük Yolcu Sayısı: 375.000 Günlük Sefer Sayısı: 354 (çift yönde) Sefer Sıklığı: 5 Dakika (Pik Saatte)")!;
            Assert.Equal((At(6, 0), DepartureBoard.Day), m5.Hours[ServiceDay.Weekday]);
            Assert.Equal((0, DepartureBoard.Day), m5.Hours[ServiceDay.Saturday]);
            Assert.Equal((At(6, 0), DepartureBoard.Day), m5.Hours[ServiceDay.Sunday]);

            // Teleferik: yaz / kış saatleri, hangi ayların yaz olduğu yazmıyor → en geniş aralık
            var tf1 = MetroLinesService.ParseService("Sefer Süresi: 3,5 Dk. İşletme Saatleri: Yaz Tarifesi: 08:00 - 20:00 Kış Tarifesi: 08:00 - 19:00 * İstasyonların işletmeye açılış ve kapanış saatleridir. Günlük Yolcu Sayısı: 1.000 Günlük Sefer Sayısı: 90 Sefer Sıklığı: 5 Dk. (Pik Saatte)")!;
            Assert.Equal((At(8, 0), At(20, 0)), tf1.Hours[ServiceDay.Weekday]);

            // F4: işletme saati ve sıklık yok
            Assert.Null(MetroLinesService.ParseService("Sefer Süresi: 2,5 Dk Günlük Yolcu Sayısı: 3.000 Entegrasyon ..."));
        }

        [Fact]
        public void AddTrains_BothDirectionsFromOpeningEveryHeadway()
        {
            // A ─2 dk─ B ─3 dk─ C; 06.00–06.10 arası 5 dakikada bir
            var line = new MetroLine("M9", "Metro", new() { "A", "B", "C" }, 5)
            {
                Segments = new[] { 2.0, 3.0 },
                Service = new MetroService(300, "5 dk",
                    Enum.GetValues<ServiceDay>().ToDictionary(d => d, _ => (At(6, 0), At(6, 10))))
            };
            var departures = Enum.GetValues<ServiceDay>().ToDictionary(day => day, _ => new Timetable());

            RailNetworkBuilder.AddTrains(departures, line, new() { "A", "B", "C" });
            var t = departures[ServiceDay.Weekday];

            Assert.Equal(At(6, 2), t.Next("M9", "B", "C", At(6, 1)));     // A'dan 06.00 treni B'ye 06.02'de
            Assert.Equal(At(6, 7), t.Next("M9", "B", "C", At(6, 3)));     // sonraki 06.05 treni
            Assert.Equal(At(6, 3), t.Next("M9", "B", "A", At(6, 1)));     // C'den 06.00 treni B'ye 3 dk sonra
            Assert.Null(t.Next("M9", "A", "B", At(6, 11)));              // 06.10'dan sonra tren yok
        }
    }
}
