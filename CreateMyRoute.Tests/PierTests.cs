// ============================================================
// PierTests.cs — Şehir Hatları iskele konumları (İBB KML)
// İçindekiler:
//   - Parse: KML'deki iskele noktaları, numara eki atılır ("EMİNÖNÜ-2" → "Eminönü")
//   - Locate: graftaki iskele durakları adla (boşluksuz) eşleşir, aynı adlı iskelelerin ortası alınır
// ============================================================
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class PierTests
    {
        // Gerçek dosyadan örnekler (istanbul-sehir-hatlari-iskeleleri, Mart 2025)
        private const string Kml = """
            <kml><Document><name>Şehir Hatları İskeleler.kmz</name><Folder><name>MERKEZ İSKELELER</name>
            <Placemark><name>EMİNÖNÜ-1</name><Point><coordinates>28.97621738960244,41.01698333333334,0</coordinates></Point></Placemark>
            <Placemark><name>EMİNÖNÜ-2</name><Point><coordinates>28.97515218238153,41.0174085577444,0</coordinates></Point></Placemark>
            <Placemark><name>EYÜP SULTAN</name><Point><coordinates>28.93781633169716,41.04728519275693,0</coordinates></Point></Placemark>
            <Placemark><name>KÜÇÜKSU</name><Point><coordinates>29.06492616304184,41.07968947087515,0</coordinates></Point></Placemark>
            </Folder></Document></kml>
            """;

        [Fact]
        public void Parse_ReadsPointsAndDropsPierNumber()
        {
            var piers = PierService.Parse(Kml);

            Assert.Equal(new[] { "Eminönü", "Eminönü", "Eyüp Sultan", "Küçüksu" }, piers.Select(p => p.Name));
            Assert.Equal(41.01698, piers[0].Lat, 4);
            Assert.Equal(28.97622, piers[0].Lon, 4);
        }

        [Fact]
        public void Locate_MatchesPierStopsByNameAndAveragesSameNamePiers()
        {
            var g = new Graph();
            foreach (var s in new[] { "Eminönü", "Eyüpsultan", "Kartal", "Sirkeci" })
                g.AddStop(s);
            g.AddConnection(new Connection { From = "Eminönü", To = "Eyüpsultan", Vehicle = "Vapur", Line = "Haliç", DurationSec = 1800 });
            g.AddConnection(new Connection { From = "Eminönü", To = "Kartal", Vehicle = "Vapur", Line = "Adalar", DurationSec = 3600 });
            g.AddConnection(new Connection { From = "Eminönü", To = "Sirkeci", Vehicle = "Yürüme", Line = "", DurationSec = 300 });

            var located = PierService.Locate(g, PierService.Parse(Kml));

            Assert.Equal(new[] { "Eminönü", "Eyüpsultan" }, located.Keys.Order());   // Kartal listede yok, Sirkeci iskele değil
            Assert.Equal((41.01698 + 41.01741) / 2, located["Eminönü"].Lat, 4);    // iki iskelenin ortası
        }
    }
}
