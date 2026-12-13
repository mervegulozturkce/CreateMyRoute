// ============================================================
// TourTests.cs — gezi rotası (seçilen yerlere uğrayarak git)
// İçindekiler:
//   - Başlangıç / varış adres ya da konum noktasıysa (📍) gezi kurulur: noktaya giden ya da noktadan çıkan
//     bağlantı tek yönlüdür, gezi ise yalnızca ileri yönde gereken süreleri kullanır
// ============================================================
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class TourTests
    {
        // A —M1— B —M1— C —M1— D, başlangıç noktası yalnızca A'ya yürür (A'dan noktaya dönüş yok),
        // varış noktasına yalnızca D'den yürünür (noktadan D'ye dönüş yok): Result sayfasının nokta grafı gibi
        private static Graph PointGraph()
        {
            var g = new Graph();
            foreach (var s in new[] { "A", "B", "C", "D", "📍 Ev", "📍 İş" })
                g.AddStop(s);
            foreach (var (a, b) in new[] { ("A", "B"), ("B", "C"), ("C", "D") })
                g.AddConnection(new Connection { From = a, To = b, Vehicle = "Metro", Line = "M1", DurationSec = 120 });
            g.AddDirected(new Connection { From = "📍 Ev", To = "A", Vehicle = WalkingNetworkBuilder.Vehicle, Line = "", DurationSec = 300 });
            g.AddDirected(new Connection { From = "D", To = "📍 İş", Vehicle = WalkingNetworkBuilder.Vehicle, Line = "", DurationSec = 300 });
            return g;
        }

        private static Place At(string stop) => new() { Name = "Yer " + stop, Category = "Test", Stop = stop, VisitMinutes = 20 };

        // Gezi rotası yer listesini kullanmaz (seçilen yerler verilir): boş bir yerler.csv yeter
        private static TourPlanner Planner(Graph g)
        {
            string path = Path.GetTempFileName();
            try
            {
                File.WriteAllText(path, "Ad,Kategori,Durak,ZiyaretDk\n");
                return new TourPlanner(g, new PlaceStore(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void PlanTour_FromAndToPoints_VisitsPlaces()
        {
            var g = PointGraph();
            var planner = Planner(g);

            var tour = planner.PlanTour("📍 Ev", "📍 İş", new List<Place> { At("C"), At("B") }, g);

            Assert.NotNull(tour);
            Assert.Equal(new[] { "Yer B", "Yer C", null }, tour.Legs.Select(l => l.Visit?.Name));
            Assert.Equal("📍 İş", tour.Legs[^1].Route.Steps[^1].To);
        }

        [Fact]
        public void PlanTour_PlaceUnreachable_ReturnsNull()
        {
            var g = PointGraph();
            g.AddStop("Ada");   // hiçbir bağlantısı yok
            var planner = Planner(g);

            Assert.Null(planner.PlanTour("📍 Ev", "📍 İş", new List<Place> { At("Ada") }, g));
        }
    }
}
