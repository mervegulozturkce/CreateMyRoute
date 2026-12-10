// ============================================================
// PierTests.cs — iskele konumları (İBB "Deniz Ulaşım İstasyonları", GeoJSON)
// İçindekiler:
//   - Parse: işletme adı atılır; aynı yerde Şehir Hatları iskelesi varsa diğer işletmelerinki alınmaz,
//     yoksa alınır (Pendik İDO); arabalı vapur iskeleleri alınmaz; "Eyüp" = tarifedeki "Eyüpsultan"
//   - Locate: graftaki iskele durakları adla (boşluksuz) eşleşir, aynı adlı iskelelerin ortası alınır,
//     "Bostancı İskelesi" (istasyondan ayrılan iskele) verideki "Bostancı" ile eşleşir
// ============================================================
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class PierTests
    {
        // Gerçek dosyadan örnekler (deniz-ulasim-istasyonlari-vektor-verisi, Kasım 2026)
        private const string GeoJson = """
            {"type":"FeatureCollection","features":[
            {"type":"Feature","properties":{"ISKELE_AD":"Eminönü ŞH. (Evliya Çelebi)"},"geometry":{"type":"Point","coordinates":[28.9762,41.0170]}},
            {"type":"Feature","properties":{"ISKELE_AD":"Eminönü ŞH. (Katip Çelebi)"},"geometry":{"type":"Point","coordinates":[28.9752,41.0174]}},
            {"type":"Feature","properties":{"ISKELE_AD":"Eminönü Turyol"},"geometry":{"type":"Point","coordinates":[28.9730,41.0180]}},
            {"type":"Feature","properties":{"ISKELE_AD":"Pendik İDO"},"geometry":{"type":"Point","coordinates":[29.2470,40.8740]}},
            {"type":"Feature","properties":{"ISKELE_AD":"Eyüp ŞH."},"geometry":{"type":"Point","coordinates":[28.9378,41.0473]}},
            {"type":"Feature","properties":{"ISKELE_AD":"İstinye ŞH. (Arabalı Vapur)"},"geometry":{"type":"Point","coordinates":[29.0570,41.1130]}},
            {"type":"Feature","properties":{"ISKELE_AD":"Bostancı ŞH."},"geometry":{"type":"Point","coordinates":[29.0930,40.9520]}}
            ]}
            """;

        [Fact]
        public void Parse_DropsOperatorPrefersSehirHatlariSkipsCarFerries()
        {
            var piers = PierService.Parse(GeoJson);

            Assert.Equal(new[] { "Bostancı", "Eminönü", "Eminönü", "Eyüpsultan", "Pendik" }, piers.Select(p => p.Name).Order());
            Assert.DoesNotContain(piers, p => p.Lon == 28.9730);   // Eminönü Turyol: aynı yerde Şehir Hatları iskelesi var
            var pendik = piers.Single(p => p.Name == "Pendik");     // sadece İDO iskelesi var
            Assert.Equal(40.8740, pendik.Lat, 4);
            Assert.Equal(29.2470, pendik.Lon, 4);
        }

        [Fact]
        public void Locate_MatchesPierStopsByNameAndAveragesSameNamePiers()
        {
            var g = new Graph();
            foreach (var s in new[] { "Eminönü", "Eyüpsultan", "Kartal", "Sirkeci", "Bostancı İskelesi" })
                g.AddStop(s);
            g.AddConnection(new Connection { From = "Eminönü", To = "Eyüpsultan", Vehicle = "Vapur", Line = "Haliç", DurationSec = 1800 });
            g.AddConnection(new Connection { From = "Eminönü", To = "Kartal", Vehicle = "Vapur", Line = "Adalar", DurationSec = 3600 });
            g.AddConnection(new Connection { From = "Kartal", To = "Bostancı İskelesi", Vehicle = "Vapur", Line = "Adalar", DurationSec = 900 });
            g.AddConnection(new Connection { From = "Eminönü", To = "Sirkeci", Vehicle = "Yürüme", Line = "", DurationSec = 300 });

            var located = PierService.Locate(g, PierService.Parse(GeoJson));

            Assert.Equal(new[] { "Bostancı İskelesi", "Eminönü", "Eyüpsultan" }, located.Keys.Order());   // Kartal veride yok, Sirkeci iskele değil
            Assert.Equal((41.0170 + 41.0174) / 2, located["Eminönü"].Lat, 4);                          // iki iskelenin ortası
        }
    }
}
