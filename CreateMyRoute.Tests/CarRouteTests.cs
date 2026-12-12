// ============================================================
// CarRouteTests.cs — arabayla yol (OpenRouteService yol tarifi)
// İçindekiler:
//   - ORS GeoJSON cevabı okunur: [boylam, enlem] → [enlem, boylam], süre, mesafe; yol yoksa null
//   - Önbellek anahtarı 5 ondalık konumdur
//   - Haritada tek parça "Araba" çizgisi, başlangıç ve varış işaretli
// ============================================================
using System.Text.Json;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class CarRouteTests
    {
        private const string Answer = """
            {"type":"FeatureCollection","features":[{"type":"Feature",
              "properties":{"summary":{"distance":5230.4,"duration":612.8}},
              "geometry":{"type":"LineString","coordinates":[[29.02345678,40.99123456],[29.01,41.0],[28.98,41.03]]}}]}
            """;

        [Fact]
        public void Parse_ReadsLineDurationAndDistance()
        {
            using var doc = JsonDocument.Parse(Answer);
            var car = CarRouteService.Parse(doc.RootElement, new DateTime(2026, 12, 13));

            Assert.NotNull(car);
            Assert.Equal(612.8, car.Seconds);
            Assert.Equal(5230.4, car.Meters);
            Assert.Equal(3, car.Points.Count);
            Assert.Equal(new[] { 40.99123, 29.02346 }, car.Points[0]);
            Assert.Equal(new[] { 41.03, 28.98 }, car.Points[^1]);
        }

        [Fact]
        public void Parse_NoRoute_IsNull()
        {
            using var doc = JsonDocument.Parse("""{"type":"FeatureCollection","features":[]}""");
            Assert.Null(CarRouteService.Parse(doc.RootElement, DateTime.Now));
        }

        [Fact]
        public void Key_UsesFiveDecimals() =>
            Assert.Equal("40.99123,29.02346|41.03000,28.98000", CarRouteService.Key((40.991234, 29.023456), (41.03, 28.98)));

        [Fact]
        public void ForCar_DrawsOneLegWithStartAndEnd()
        {
            var car = new CarRoute(600, 5000, new List<double[]> { new[] { 41.0, 29.0 }, new[] { 41.01, 29.01 }, new[] { 41.02, 29.02 } }, DateTime.Now);

            var map = RouteMap.ForCar(car, "Kadıköy", "Beşiktaş");

            var leg = Assert.Single(map.Legs);
            Assert.Equal((RouteMap.CarVehicle, "Kadıköy", "Beşiktaş", 3), (leg.Vehicle, leg.From, leg.To, leg.Points.Count));
            Assert.Equal(new[] { "start", "end" }, map.Markers.Select(m => m.Kind));
            Assert.Equal(new[] { 41.02, 29.02 }, map.Markers[1].Point);
        }
    }
}
