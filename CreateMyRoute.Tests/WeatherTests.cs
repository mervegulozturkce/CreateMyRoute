// ============================================================
// WeatherTests.cs — hava durumu (Open-Meteo saatlik tahmin)
// İçindekiler:
//   - İstenen saatin değerleri okunur, olmayan saat null
//   - Yağış / kar / sert rüzgâr uyarıları, WMO kodunun Türkçesi
// ============================================================
using System.Text.Json;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class WeatherTests
    {
        private const string Answer = """
            {"hourly":{"time":["2026-12-13T08:00","2026-12-13T09:00"],
              "temperature_2m":[7.4,8.1],"weather_code":[3,63],"precipitation_probability":[20,80],
              "precipitation":[0.0,1.2],"wind_speed_10m":[12.0,25.0],"wind_gusts_10m":[20.0,55.0]}}
            """;

        [Fact]
        public void Parse_PicksTheHour()
        {
            using var doc = JsonDocument.Parse(Answer);
            var w = WeatherService.Parse(doc.RootElement, new DateTime(2026, 12, 13, 9, 40, 0));

            Assert.NotNull(w);
            Assert.Equal((8.1, 63, 80), (w.Temperature, w.Code, w.RainChance));
            Assert.Equal("yağmurlu", w.Description.Text);
            Assert.True(w.Rainy);
            Assert.True(w.Windy);
            Assert.False(w.Snowy);
        }

        [Fact]
        public void Parse_CalmHour_NoWarnings()
        {
            using var doc = JsonDocument.Parse(Answer);
            var w = WeatherService.Parse(doc.RootElement, new DateTime(2026, 12, 13, 8, 0, 0))!;

            Assert.Equal("kapalı", w.Description.Text);
            Assert.False(w.Rainy || w.Windy || w.Snowy);
        }

        [Fact]
        public void Parse_MissingHour_IsNull()
        {
            using var doc = JsonDocument.Parse(Answer);
            Assert.Null(WeatherService.Parse(doc.RootElement, new DateTime(2026, 12, 14, 8, 0, 0)));
        }

        [Fact]
        public void Describe_Snow() => Assert.Equal("yoğun karlı", WeatherService.Describe(75).Text);
    }
}
