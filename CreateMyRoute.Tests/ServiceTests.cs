// ============================================================
// ServiceTests.cs — servislerin testleri (internet gerekmez, örnek verilerle)
// İçindekiler:
//   - SearchHistoryTests: geri al / yinele, yeni arama ileri geçmişini siler, JSON'a yazıp okuma
//   - StopIndexTests: durak / gezi yeri / semt adını gerçek durağa çevirme
//   - MetroStatusTests: Metro İstanbul cevabından kapalı hat ve istasyonları okuma
//   - FerryStatusTests: Şehir Hatları duyurusu bugüne mi ait, hangi hatlar kapanır
//   - TrafficStatusTests: trafik indeksinden yoğunluk puanı ve süre katsayısı
// ============================================================
using System.Text.Json;
using CreateMyRoute.Models;
using CreateMyRoute.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace CreateMyRoute.Tests
{
    public class SearchHistoryTests
    {
        private static RouteQuery Q(string to) => new("Taksim", to, RouteCriterion.Fastest);

        [Fact]
        public void UndoRedo_TarayıcıdakiGeriİleriGibiÇalışır()
        {
            var history = new SearchHistory();
            history.Visit(Q("A"));
            history.Visit(Q("B"));
            history.Visit(Q("C"));

            Assert.Equal(Q("B"), history.Undo());
            Assert.Equal(Q("A"), history.Undo());
            Assert.Null(history.Undo());            // daha geri yok
            Assert.Equal(Q("B"), history.Redo());
            Assert.Equal(Q("C"), history.Redo());
            Assert.Null(history.Redo());            // daha ileri yok
        }

        [Fact]
        public void YeniArama_İleriGeçmişiniSiler()
        {
            var history = new SearchHistory();
            history.Visit(Q("A"));
            history.Visit(Q("B"));
            history.Undo();

            history.Visit(Q("D"));

            Assert.False(history.CanRedo);
            Assert.Equal(Q("A"), history.Undo());
        }

        [Fact]
        public void AynıArama_GeçmişeTekrarEklenmez()
        {
            var history = new SearchHistory();
            history.Visit(Q("A"));
            history.Visit(Q("A"));

            Assert.False(history.CanUndo);
        }

        [Fact]
        public void Json_YazıpOkuyunca_GeçmişAynıKalır()
        {
            var history = new SearchHistory();
            history.Visit(Q("A"));
            history.Visit(Q("B"));
            history.Visit(Q("C"));
            history.Undo();

            var copy = SearchHistory.FromJson(history.ToJson());

            Assert.Equal(Q("B"), copy.Current);
            Assert.Equal(Q("C"), copy.Redo());
            Assert.Equal(Q("B"), copy.Undo());
            Assert.Equal(Q("A"), copy.Undo());
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("bozuk json {")]
        public void Json_BoşVeyaBozuksa_BoşGeçmişDöner(string? json)
        {
            var history = SearchHistory.FromJson(json);

            Assert.Null(history.Current);
            Assert.False(history.CanUndo);
        }
    }

    public class StopIndexTests
    {
        [Theory]
        [InlineData("Kadıköy", "Kadıköy")]
        [InlineData("kadikoy", "Kadıköy")]
        [InlineData("  KADIKÖY  ", "Kadıköy")]
        [InlineData("Ayasofya", "Sultanahmet")]   // gezi yeri → yakın durak
        [InlineData("Adalar", "Büyükada")]        // semt → durak
        public void Resolve_YazılanıGerçekDurağaÇevirir(string input, string expected)
        {
            Assert.Equal(expected, TestData.RealStops.Resolve(input));
        }

        [Fact]
        public void Resolve_BilinmeyenAd_NullDöner()
        {
            Assert.Null(TestData.RealStops.Resolve("Böyle bir yer yok"));
        }
    }

    public class MetroStatusTests
    {
        // Metro İstanbul'un cevabının biçimi: alanlar JSON metni olarak geliyor (iki kez çözülüyor)
        private static string Response(params object[] notices) => JsonSerializer.Serialize(new
        {
            tumHatlar = JsonSerializer.Serialize(new object[]
            {
                new { METROISTHATID = 1, HATADI = "T3", EKTANIM = "Kadıköy-Moda Tramvay Hattı" },
                new { METROISTHATID = 2, HATADI = "M2", EKTANIM = "Yenikapı-Hacıosman Metro Hattı" },
                new { METROISTHATID = 3, HATADI = "F4", EKTANIM = "Boğaziçi Üni.-Hisarüstü Füniküler Hattı" },
            }),
            tumIstasyonlar = JsonSerializer.Serialize(new object[]
            {
                new { METROISTHATISTASYONID = 10, EKTANIM = "Taksim" },
                new { METROISTHATISTASYONID = 11, EKTANIM = "Osmanbey" },
            }),
            seferDurumlari = JsonSerializer.Serialize(notices),
        });

        private static MetroStatus Parse(string json) =>
            new MetroStatusService(null!, TestData.RealGraph, TestData.RealStops, NullLogger<MetroStatusService>.Instance).Parse(json);

        [Fact]
        public void HatKapalıysa_KapalıHatlaraEklenir()
        {
            var status = Parse(Response(new { HATID = 1, HATAKTIF = false, ACIKLAMA = "Bakım nedeniyle kapalı", ISTASYONID = (string?)null }));

            Assert.Equal(new[] { "T3" }, status.ClosedLines);
            Assert.True(status.HasClosures);
        }

        [Fact]
        public void HatAçık_İstasyonlarKapalıysa_KapalıDuraklaraBizimAdlarlaEklenir()
        {
            var status = Parse(Response(new { HATID = 2, HATAKTIF = true, ACIKLAMA = "İstasyonlar kapalı", ISTASYONID = "10,11" }));

            Assert.Empty(status.ClosedLines);
            Assert.Equal(new[] { "Taksim", "Osmanbey" }, status.ClosedStops);
        }

        [Fact]
        public void BizimGraftaOlmayanHat_SadeceBilgiOlarakGösterilir()
        {
            var status = Parse(Response(new { HATID = 3, HATAKTIF = false, ACIKLAMA = "F4 kapalı", ISTASYONID = (string?)null }));

            Assert.Single(status.Notices);
            Assert.False(status.Notices[0].LineClosed);
            Assert.False(status.HasClosures);
        }

        [Fact]
        public void SadeceAksaklık_KapanışYok()
        {
            var status = Parse(Response(new { HATID = 2, HATAKTIF = true, ACIKLAMA = "Seferler gecikmeli", ISTASYONID = (string?)null }));

            Assert.Single(status.Notices);
            Assert.False(status.HasClosures);
        }
    }

    public class FerryStatusTests
    {
        private static readonly DateTime Today = new(2026, 12, 6);

        private static List<string> ClosedLines(string text) =>
            new FerryStatusService(null!, TestData.RealGraph, NullLogger<FerryStatusService>.Instance).FindClosedLines(text);

        [Theory]
        [InlineData("06 Aralık 2026 Tarihli İptal Seferler", true)]
        [InlineData("5-6-7 Aralık iptal seferler", true)]           // aralık içinde bugün var
        [InlineData("07.12.2026 Tarihli Ek Sefer", false)]          // yarın
        [InlineData("1 Ocak 2026 İptal Seferler", false)]
        public void IsForToday_MetindekiTarihe_GöreKararVerir(string text, bool expected)
        {
            Assert.Equal(expected, FerryStatusService.IsForToday(text, Today.AddDays(-1), Today));
        }

        [Fact]
        public void IsForToday_TarihYoksa_YayınTarihineBakar()
        {
            Assert.True(FerryStatusService.IsForToday("Yoğun sis nedeniyle seferler iptal", Today, Today));
            Assert.False(FerryStatusService.IsForToday("Yoğun sis nedeniyle seferler iptal", Today.AddDays(-1), Today));
        }

        [Fact]
        public void TümSeferlerİptal_BütünVapurlarKapanır()
        {
            var vapurHatları = TestData.RealGraph.GetLines().Where(l => l.Vehicle == "Vapur").Select(l => l.Line);

            Assert.Equal(vapurHatları.OrderBy(x => x), ClosedLines("Yoğun sis nedeniyle tüm seferlerimiz iptal edilmiştir.").OrderBy(x => x));
        }

        [Fact]
        public void HatİptalEdilince_OHattıKapsayanHatlarımızKapanır()
        {
            var closed = ClosedLines("Olumsuz hava koşulları nedeniyle Kadıköy-Karaköy-Eminönü hattı seferleri yapılamayacaktır.");

            Assert.Equal(new[] { "Kadıköy-Eminönü", "Kadıköy-Karaköy" }, closed.OrderBy(x => x));
        }

        [Theory]
        [InlineData("Maltepe-Adalar Hattı seferleri iptal edilmiştir.")]        // bizim Adalar hattımız Kabataş'tan kalkıyor
        [InlineData("Kadıköy-Beşiktaş hattında 07:45 seferi iptal edilmiştir.")]   // saatli: sadece bazı seferler
        [InlineData("Ek sefer düzenlemesi yapılmıştır.")]                       // iptal yok
        public void BizimHattımızDeğilse_VeyaSadeceBazıSeferlerse_HiçbirHatKapanmaz(string text)
        {
            Assert.Empty(ClosedLines(text));
        }
    }

    public class TrafficStatusTests
    {
        [Theory]
        [InlineData(null, 1.0, "bilinmiyor")]
        [InlineData(15, 1.0, "🟢 akıcı")]
        [InlineData(30, 1.0, "🟢 akıcı")]
        [InlineData(45, 1.15, "🟡 normal")]
        [InlineData(70, 1.4, "🟠 yoğun")]
        [InlineData(85, 1.55, "🔴 çok yoğun")]
        public void İndekstenPuanVeKatsayı(int? index, double factor, string level)
        {
            var status = new TrafficStatus(index, DateTime.Now, DateTime.Now);

            Assert.Equal(factor, status.Factor, precision: 6);
            Assert.Equal(level, status.Level);
        }
    }
}
