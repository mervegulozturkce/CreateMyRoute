// ============================================================
// PointTests.cs — adres / koordinattan rota
// İçindekiler:
//   - MapPoint.Parse: koordinat yazımları, sondaki adres, İstanbul dışı ve biçimsiz yazı
//   - AiPlaceLocator.ParseAnswer: yapay zekânın cevabından konum (İstanbul dışı / koordinatsız cevap kabul edilmez)
//   - PointAccessService.Label: Nominatim adresinden il, bölge, posta kodu, ülke atılır (kapı numarası kalır)
//   - Noktadan rota: evden durağa yürüme ilk adım, duraktan eve yürüme son adım, süreye dahil
// ============================================================
using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class PointTests
    {
        [Theory]
        [InlineData("41.02570, 29.01352", 41.0257, 29.01352, null)]
        [InlineData("41.02570 29.01352", 41.0257, 29.01352, null)]
        [InlineData(" 41.02570;29.01352 ", 41.0257, 29.01352, null)]
        [InlineData("41.03469, 29.05416 (Burhaniye, Üsküdar)", 41.03469, 29.05416, "Burhaniye, Üsküdar")]
        public void Parse_ReadsCoordinatesAndLabel(string text, double lat, double lon, string? label)
        {
            var p = MapPoint.Parse(text)!;
            Assert.Equal(lat, p.Lat, 5);
            Assert.Equal(lon, p.Lon, 5);
            Assert.Equal(label, p.Label);
        }

        [Theory]
        [InlineData("Kadıköy")]
        [InlineData("39.92077, 32.85411")]   // Ankara: İstanbul dışı
        [InlineData("41,0257, 29,0135")]     // virgüllü ondalık: ayırıcıyla karışır, kabul edilmez
        [InlineData("")]
        public void Parse_RejectsNonCoordinates(string text) => Assert.Null(MapPoint.Parse(text));

        [Fact]
        public void Text_RoundTrips()
        {
            var p = new MapPoint(41.0257, 29.01352, "Moda Cad. 10, Kadıköy");
            Assert.Equal("41.02570, 29.01352 (Moda Cad. 10, Kadıköy)", p.Text);
            Assert.Equal(p, MapPoint.Parse(p.Text));
            Assert.Equal("📍 Moda Cad. 10, Kadıköy", p.NodeName);
            Assert.Equal("📍 41.02570, 29.01352", new MapPoint(41.0257, 29.01352).NodeName);
        }

        // Yapay zekânın cevabından konum: etiket yazılan ad, nokta kutuya yazılmış koordinat gibi geri okunur
        [Theory]
        [InlineData("41.10950, 28.99250")]
        [InlineData("**41.1095, 28.9925**")]
        [InlineData("41.1095 28.9925\n")]
        public void AiAnswer_ReadsCoordinates(string answer)
        {
            var p = AiPlaceLocator.ParseAnswer(answer, " Vadistanbul AVM ")!;
            Assert.Equal(41.1095, p.Lat, 4);
            Assert.Equal(28.9925, p.Lon, 4);
            Assert.Equal("📍 Vadistanbul AVM", p.NodeName);
            Assert.Equal(p, MapPoint.Parse(p.Text));
        }

        [Theory]
        [InlineData("YOK")]
        [InlineData("39.92077, 32.85411")]   // Ankara: İstanbul dışı
        [InlineData("Seyrantepe")]           // durak adı: konum değil
        public void AiAnswer_RejectsNonIstanbulOrNoCoordinates(string answer) =>
            Assert.Null(AiPlaceLocator.ParseAnswer(answer, "Vadistanbul AVM"));

        [Fact]
        public void AiAnswer_ParenthesesInNameDoNotBreakText()
        {
            var p = AiPlaceLocator.ParseAnswer("41.0, 29.0", "Migros (Kadıköy)")!;
            Assert.Equal(p, MapPoint.Parse(p.Text));
        }

        [Fact]
        public void Label_DropsCityRegionPostcodeCountry()
        {
            Assert.Equal("300, Bağdat Caddesi, Caddebostan Mahallesi, Kadıköy", PointAccessService.Label(
                "300, Bağdat Caddesi, Caddebostan Mahallesi, Kadıköy, İstanbul, Marmara Bölgesi, 34728, Türkiye"));
            Assert.Equal("Yapı Kredi Kültür Sanat Beyoğlu", PointAccessService.Label("Yapı Kredi Kültür Sanat (Beyoğlu), İstanbul, Türkiye"));
        }

        [Fact]
        public void RouteFromPoint_IncludesWalkToFirstAndFromLastStop()
        {
            // Ev → (4 dk) A —otobüs 10 dk→ B → (3 dk) iş yeri
            var g = new Graph();
            foreach (var s in new[] { "A", "B", "Ev", "İş" })
                g.AddStop(s);
            TestData.Add(g, "A", "B", "Otobüs", "K", 10);
            g.AddDirected(new Connection { From = "Ev", To = "A", Vehicle = WalkingNetworkBuilder.Vehicle, Line = "", DurationSec = 240 });
            g.AddDirected(new Connection { From = "B", To = "İş", Vehicle = WalkingNetworkBuilder.Vehicle, Line = "", DurationSec = 180 });

            var route = Dijkstra.FindFastest(g, "Ev", "İş")!;

            Assert.Equal(new[] { "Ev", "A", "B" }, route.Steps.Select(s => s.From));
            Assert.Equal(17, route.EstimatedMinutes);
            Assert.Equal(7, route.WalkingMinutes);
            Assert.Null(Dijkstra.FindFastest(g, "İş", "Ev"));   // tek yönlü: evden çıkılır, eve varılır
        }
    }
}
