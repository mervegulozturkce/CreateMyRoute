// ============================================================
// RouteMapTests.cs — rotanın harita verisi
// İçindekiler:
//   - Hat hat çizgiler, başlangıç / varış / aktarma işaretleri
//   - Konumu bilinmeyen durak atlanır ve sayılır
//   - Gezi haritasında gezilecek yer, yerin durağında işaretlenir
//   - Öneri haritası: uğramadan giden rota + önerilen yerler (aynı duraktakiler tek işarette, kategoriye göre)
// ============================================================
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class RouteMapTests
    {
        private static readonly Dictionary<string, (double Lat, double Lon)> Locations = new()
        {
            ["A"] = (41.00, 29.00), ["B"] = (41.01, 29.01), ["C"] = (41.02, 29.02), ["D"] = (41.03, 29.03)
        };

        private static (double Lat, double Lon)? Locate(string stop) => Locations.TryGetValue(stop, out var p) ? p : null;

        private static RouteResult Route(params (string From, string To, string Vehicle, string Line)[] steps)
        {
            var route = new RouteResult();
            foreach (var (from, to, vehicle, line) in steps)
                route.Steps.Add(new Connection { From = from, To = to, Vehicle = vehicle, Line = line, DurationSec = 120 });
            return route;
        }

        [Fact]
        public void For_SplitsLegsAndMarksStartEndAndTransfer()
        {
            var route = Route(("A", "B", "Metro", "M2"), ("B", "C", "Metro", "M2"), ("C", "D", "Tramvay", "T1"));

            var map = RouteMap.For(route, Locate);

            Assert.Equal(2, map.Legs.Count);
            Assert.Equal(("A", "C", 3), (map.Legs[0].From, map.Legs[0].To, map.Legs[0].Points.Count));
            Assert.Equal(("C", "D", 2), (map.Legs[1].From, map.Legs[1].To, map.Legs[1].Points.Count));
            Assert.Equal(new[] { "transfer", "start", "end" }, map.Markers.Select(m => m.Kind));
            Assert.Equal("C", map.Markers[0].Name.Split(':')[0]);
            Assert.Empty(map.MissingStops);
        }

        [Fact]
        public void For_WalkingIsNotATransferMarker()
        {
            var route = Route(("A", "B", "Metro", "M2"), ("B", "C", WalkingNetworkBuilder.Vehicle, ""));

            var map = RouteMap.For(route, Locate);

            Assert.Equal(2, map.Legs.Count);
            Assert.DoesNotContain(map.Markers, m => m.Kind == "transfer");
        }

        [Fact]
        public void For_SkipsAndCountsUnknownStops()
        {
            var route = Route(("A", "X", "Otobüs", "500T"), ("X", "B", "Otobüs", "500T"));

            var map = RouteMap.For(route, Locate);

            Assert.Equal(2, map.Legs[0].Points.Count);
            Assert.Equal(new[] { "X" }, map.MissingStops);
            Assert.Contains("\"missingStops\":1", RouteMap.ToJson(map));
        }

        [Fact]
        public void ForTour_MarksPlaceAtItsStop()
        {
            var tour = new TourResult();
            tour.Legs.Add(new TourLeg(Route(("A", "B", "Metro", "M2")), new Place { Name = "Ayasofya", Stop = "B", District = "Fatih" }));
            tour.Legs.Add(new TourLeg(Route(("B", "C", "Tramvay", "T1")), null));

            var map = RouteMap.ForTour(tour, Locate);

            var place = Assert.Single(map.Markers, m => m.Kind == "place");
            Assert.Equal("Ayasofya (Fatih)", place.Name);
            Assert.Equal(new[] { 41.01, 29.01 }, place.Point);
            Assert.Equal(2, map.Legs.Count);
            Assert.Equal("A", map.Markers.Single(m => m.Kind == "start").Name);
            Assert.Equal("C", map.Markers.Single(m => m.Kind == "end").Name);
        }

        [Fact]
        public void ForCandidates_DirectRouteAndPlacesGroupedByStop()
        {
            var direct = Route(("A", "B", "Metro", "M2"), ("B", "C", "Metro", "M2"));
            var candidates = new Dictionary<string, List<PlaceCandidate>>
            {
                ["Müzeler"] = new() { new(new Place { Name = "Ayasofya", Stop = "B", District = "Fatih" }, 12) },
                ["Kafeler"] = new()
                {
                    new(new Place { Name = "Kahve", Stop = "B" }, 5),
                    new(new Place { Name = "Çay Bahçesi", Stop = "D" }, 8),
                    new(new Place { Name = "Bilinmeyen", Stop = "X" }, 3)
                }
            };

            var map = RouteMap.ForCandidates(direct, candidates, Locate);

            var leg = Assert.Single(map.Legs);   // hiçbir yere uğramadan giden rota
            Assert.Equal(("A", "C"), (leg.From, leg.To));
            Assert.Equal(new[] { "start", "end" }, map.Markers.Where(m => m.Kind != "candidate").Select(m => m.Kind));

            var shown = map.Markers.Where(m => m.Kind == "candidate").ToList();
            Assert.Equal(2, shown.Count);   // B'deki iki yer tek işarette; X'in konumu bilinmiyor
            var atB = shown.Single(m => m.Point.SequenceEqual(new[] { 41.01, 29.01 }));
            Assert.Equal(new[] { "Müzeler", "Kafeler" }, atB.Groups);   // iki kategori: dilimli işaret
            Assert.Equal("B\nAyasofya (Fatih) (Müzeler, +12 dk yol)\nKahve (Kafeler, +5 dk yol)", atB.Name);
            Assert.Equal(new[] { "Kafeler" }, shown.Single(m => m != atB).Groups);
            Assert.Equal(new[] { "X" }, map.MissingStops);
        }
    }
}
