// ============================================================
// TariffParserTests.cs — İBB tarife PDF'lerinin okunması (Data/tarife, 20.07.2026 tarifesi)
// İçindekiler:
//   - Okunan rakamlar, daha önce PDF'e bakılarak elle yazılmış tablolarla birebir aynı mı
//   - Geçerlilik tarihi (iki yazım: "20.07.2026" ve "20 TEMMUZ 2026")
//   - Düzeni bozuk metinde null (uygulama eski tarifeyle devam eder)
//   - İBB sayfasındaki PDF bağlantılarının yazısından bulunması
// ============================================================
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class TariffParserTests
    {
        private static FareTables F => TestData.Fares;

        [Fact]
        public void Taxi_AllFourTypes_SameAsTariff()
        {
            Assert.Equal(new[]
            {
                new TaxiTariff("Sarı taksi", 71.94m, 4.80m, 9.98m, 230.00m),
                new TaxiTariff("Turkuaz taksi", 82.73m, 5.51m, 11.47m, 265.00m),
                new TaxiTariff("8 kişilik sarı taksi", 93.52m, 6.23m, 12.97m, 300.00m),
                new TaxiTariff("Siyah taksi", 122.30m, 8.15m, 16.96m, 400.00m)
            }, F.Taxi);
        }

        [Fact]
        public void Card_LaddersAndStopTables()
        {
            Assert.Equal(new[] { 46.20m, 34.40m, 26.42m, 17.18m }, F.Card.Ladder);
            Assert.Equal(new[] { 41.43m, 34.28m, 29.92m }, F.Card.SeaTransfer);
            Assert.Equal(151.23m, F.Card.Islands);
            Assert.Equal(new (int, decimal)[] { (1, 33.08m), (2, 39.57m), (3, 46.20m), (9, 52.81m), (15, 58.00m), (21, 60.69m), (27, 62.67m), (33, 64.03m), (int.MaxValue, 68.59m) },
                F.Card.Metrobus);
            Assert.Equal(new (int, decimal)[] { (7, 37.40m), (14, 47.74m), (21, 55.11m), (28, 63.56m), (35, 74.24m), (int.MaxValue, 82.17m) }, F.Card.Marmaray);
            Assert.Equal(new (int, decimal)[] { (3, 37.40m), (6, 42.34m), (8, 47.89m), (10, 53.74m), (12, 59.90m), (14, 66.39m), (int.MaxValue, 73.19m) }, F.Card.M11);
        }

        [Fact]
        public void Card_FerryPairs_BothDirections_MultiPierLineEndToEnd()
        {
            Assert.Equal(58.52m, F.Card.Ferry[("Eminönü", "Üsküdar")]);
            Assert.Equal(65.21m, F.Card.Ferry[("Kadıköy", "Karaköy")]);
            Assert.Equal(76.90m, F.Card.Ferry[("Bostancı", "Kabataş")]);         // "Bostancı-Moda-Karaköy-Kabataş / Hattı" iki satır
            Assert.Equal(50.15m, F.Card.Ferry[("Anadolu Hisarı", "Aşiyan")]);    // "Anadolu H.-Küçüksu-Aşiyan"
            Assert.Equal(174.70m, F.Card.Ferry[("Avcılar", "Kadıköy")]);
            Assert.Equal(50.15m, F.Card.Ferry[("İstinye", "Çubuklu")]);
            Assert.False(F.Card.Ferry.ContainsKey(("Üsküdar", "Karaköy")));      // tarifede yok
        }

        [Fact]
        public void Card_SpecialBusLines_SameAsTariff()
        {
            var expected = new Dictionary<string, (decimal, decimal)>
            {
                ["1"] = (33.08m, 33.08m), ["3"] = (33.08m, 33.08m), ["3A"] = (33.08m, 33.08m), ["3B"] = (33.08m, 33.08m), ["7"] = (33.08m, 33.08m),
                ["11BE"] = (33.08m, 33.08m), ["11C"] = (33.08m, 33.08m), ["11CÜ"] = (33.08m, 33.08m), ["12"] = (33.08m, 33.08m), ["12A"] = (33.08m, 33.08m),
                ["12C"] = (33.08m, 33.08m), ["14C"] = (33.08m, 33.08m), ["15C"] = (33.08m, 33.08m), ["15K"] = (33.08m, 33.08m),
                ["16D"] = (46.20m, 46.20m), ["18D"] = (46.20m, 46.20m),
                ["25"] = (33.08m, 33.08m), ["25S1"] = (33.08m, 33.08m), ["25S2"] = (33.08m, 33.08m), ["25G"] = (92.40m, 92.40m), ["25Y"] = (33.08m, 33.08m),
                ["36S"] = (33.08m, 33.08m), ["40"] = (92.40m, 92.40m), ["42K"] = (33.08m, 33.08m), ["42KT"] = (33.08m, 33.08m),
                ["76D"] = (46.20m, 79.28m), ["50G"] = (92.40m, 92.40m), ["55G"] = (92.40m, 92.40m), ["E-59"] = (46.20m, 92.40m), ["E-56"] = (46.20m, 92.40m),
                ["78E"] = (33.08m, 33.08m), ["78F"] = (33.08m, 33.08m), ["79T"] = (46.20m, 79.28m), ["86V"] = (33.08m, 33.08m),
                ["98B"] = (33.08m, 33.08m), ["98D"] = (33.08m, 33.08m),
                ["121A"] = (46.20m, 92.40m), ["121B"] = (46.20m, 46.20m), ["121BS"] = (46.20m, 46.20m), ["122C"] = (46.20m, 46.20m),
                ["122D"] = (46.20m, 92.40m), ["122H"] = (46.20m, 92.40m), ["122M"] = (46.20m, 92.40m), ["122V"] = (46.20m, 92.40m), ["122Y"] = (46.20m, 92.40m),
                ["129L"] = (46.20m, 46.20m), ["129T"] = (46.20m, 92.40m), ["131V"] = (33.08m, 46.20m), ["133P"] = (33.08m, 46.20m), ["133AK"] = (33.08m, 46.20m),
                ["134"] = (33.08m, 46.20m), ["134CK"] = (33.08m, 33.08m), ["134GK"] = (33.08m, 33.08m), ["134UK"] = (33.08m, 33.08m), ["134YK"] = (33.08m, 33.08m),
                ["142A"] = (33.08m, 33.08m), ["142F"] = (33.08m, 33.08m), ["142K"] = (33.08m, 33.08m),
                ["145M"] = (46.20m, 92.40m), ["145T"] = (46.20m, 92.40m), ["251"] = (46.20m, 92.40m), ["256"] = (46.20m, 92.40m),
                ["500T"] = (46.20m, 92.40m), ["522"] = (46.20m, 46.20m), ["522ST"] = (46.20m, 92.40m), ["622"] = (46.20m, 92.40m),
                ["BM4"] = (33.08m, 33.08m), ["E3"] = (138.60m, 138.60m), ["E10"] = (92.40m, 92.40m), ["E-57"] = (46.20m, 92.40m), ["E-58"] = (46.20m, 92.40m),
                ["HT5"] = (33.08m, 33.08m), ["SG-1"] = (300.30m, 300.30m), ["SG-2"] = (485.10m, 485.10m),
                ["H-1"] = (92.40m, 92.40m), ["H-2"] = (92.40m, 92.40m), ["H-3"] = (92.40m, 92.40m), ["H-6"] = (92.40m, 92.40m), ["H-8"] = (92.40m, 92.40m)
            };
            Assert.Equal(expected.OrderBy(e => e.Key), F.Card.SpecialBus.Select(e => KeyValuePair.Create(e.Key, (e.Value.Low, e.Value.High))).OrderBy(e => e.Key));
        }

        [Fact]
        public void Minibus_AndDolmus_SameAsTariff()
        {
            Assert.Equal(new (double, decimal)[] { (4, 43m), (7, 45m), (11, 46m), (15, 47m), (20, 52m) }, F.Minibus.Table);
            Assert.Equal((20d, 52m, 1.50m), (F.Minibus.OverKm, F.Minibus.OverFare, F.Minibus.ExtraPerKm));
            Assert.Equal(new Dictionary<string, decimal>
            {
                ["BŞK1"] = 55m, ["BŞK2"] = 55m, ["BŞK5"] = 65m, ["D11"] = 95m, ["D15"] = 110m, ["D41"] = 70m, ["D44"] = 65m, ["D46"] = 55m,
                ["D21"] = 55m, ["D22"] = 65m, ["D25"] = 55m, ["D28"] = 145m, ["D30"] = 55m, ["D58"] = 55m, ["D31"] = 130m, ["D34"] = 70m,
                ["D38"] = 65m, ["D61"] = 145m
            }.OrderBy(e => e.Key), F.Dolmus.OrderBy(e => e.Key));
        }

        [Fact]
        public void ValidFrom_BothSpellings()
        {
            Assert.Equal(new DateOnly(2026, 7, 20), TariffParser.ValidFrom("\n20.07.2026 TARİHİNDEN İTİBAREN GEÇERLİDİR\n"));
            Assert.Equal(new DateOnly(2026, 7, 20), TariffParser.ValidFrom("\n20 TEMMUZ 2026 TARİHİNDEN İTİBAREN GEÇERLİDİR\n"));
            Assert.Null(TariffParser.ValidFrom("tarih yok"));
        }

        [Fact]
        public void ChangedLayout_ReturnsNull()
        {
            Assert.Null(TariffParser.Taxi("\nAçılış 80 TL\n"));
            Assert.Null(TariffParser.Card("\n1. İETT Otobüsleri\nİlk Biniş 50,00\n"));
            Assert.Null(TariffParser.Minibus("\n0-4 km: 50 TL\n"));
            Assert.Null(TariffParser.Dolmus("\nHat ücreti 60 TL\n"));
        }

        [Fact]
        public void FindLinks_ByLabel_NotByAddress()
        {
            const string html = """
                <a href="/media/27491/İstanbulkart.pdf" target="_blank">İSTANBULKART (Elektronik Bilet) Ücret Tarifeleri</a>
                <a href="/media/27494/taksi.pdf"><strong>Taksi Taşımacılığı Ücret Tarifesi</strong></a>
                <a href="/media/27495/dolmus.pdf">Taksi Dolmuş Taşımacılığı Ücret Tarifesi</a>
                <a href="/media/27496/minibues.pdf"> Minibüs Ücret Tarifeleri</a>
                <a href="/media/27492/okul.pdf">Okul Servis Taşımacılığı Ücret Tarifeleri</a>
                """;
            var links = TariffService.FindLinks(html, new Uri("https://tuhim.ibb.gov.tr/ucret-tarifeler/"));
            Assert.Equal(4, links.Count);
            Assert.Equal("https://tuhim.ibb.gov.tr/media/27494/taksi.pdf", links["taksi"]);
            Assert.Equal("https://tuhim.ibb.gov.tr/media/27495/dolmus.pdf", links["dolmus"]);
            Assert.EndsWith("minibues.pdf", links["minibus"]);
            Assert.Contains("27491", links["istanbulkart"]);
        }
    }
}
