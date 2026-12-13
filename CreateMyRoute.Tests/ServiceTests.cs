// ============================================================
// ServiceTests.cs — servislerin testleri (internet gerekmez, örnek verilerle)
// İçindekiler:
//   - SearchHistoryTests: geri al / yinele, yeni arama ileri geçmişini siler, JSON'a yazıp okuma
//   - StopIndexTests: durak / gezi yeri / semt adını gerçek durağa çevirme
//   - MetroStatusTests: Metro İstanbul cevabından kapalı hat ve istasyonları okuma
//   - FerryStatusTests: Şehir Hatları duyurusu bugüne mi ait, hangi hatlar kapanır, saatli iptal hangi saatlerde
//   - TrafficStatusTests: trafik indeksinden yoğunluk puanı, son 24 saat ortalamasına göre süre katsayısı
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
            }.Concat(Colored)),
            tumIstasyonlar = JsonSerializer.Serialize(new object[]
            {
                new { METROISTHATISTASYONID = 10, EKTANIM = "Taksim" },
                new { METROISTHATISTASYONID = 11, EKTANIM = "Osmanbey" },
            }),
            seferDurumlari = JsonSerializer.Serialize(notices),
        });

        // Sitedeki gibi renk kanalları metin (Metro İstanbul, 13.12.2026: M4 233/30/118, M9 240/229/20)
        private static readonly object[] Colored =
        {
            new { METROISTHATID = 4, HATADI = "M4", EKTANIM = "Kadıköy-Sabiha Gökçen", RENKR = "233", RENKG = "30", RENKB = "118" },
            new { METROISTHATID = 5, HATADI = "M9", EKTANIM = "Ataköy-Olimpiyat", RENKR = "240", RENKG = "229", RENKB = "20" },
        };

        [Fact]
        public void HatRengi_ResmiRenkVeOkunurYazıRengi()
        {
            var status = Parse(Response());

            Assert.Equal(("#E91E76", "#fff"), status.ColorOf("M4"));   // koyu pembe: beyaz yazı
            Assert.Equal(("#F0E514", "#000"), status.ColorOf("M9"));   // sarı: siyah yazı
            Assert.Null(status.ColorOf("T3"));                         // rengi verilmemiş
            Assert.Null(status.ColorOf("Marmaray"));                   // Metro İstanbul'un hattı değil
            Assert.Null(MetroStatus.Unknown.ColorOf("M4"));            // site okunamadı, renk yok
        }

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

        private static List<FerryClosure> Closures(string text) =>
            new FerryStatusService(null!, TestData.RealGraph, NullLogger<FerryStatusService>.Instance).FindClosures(text, Today);

        // Bütün gün kapanan hatlar
        private static List<string> ClosedLines(string text) =>
            Closures(text).Where(c => c.From == null).Select(c => c.Line).ToList();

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
        [InlineData("Ek sefer düzenlemesi yapılmıştır.")]                       // iptal yok
        public void BizimHattımızDeğilse_VeyaİptalYoksa_HiçbirHatKapanmaz(string text)
        {
            Assert.Empty(Closures(text));
        }

        // Gerçek duyurudan (1 Kasım 2026, İstanbul Maratonu), tarihi bugüne çekilmiş
        private const string Marathon =
            "Değerli yolcularımız, 06 Aralık 2026 Pazar günü gerçekleştirilecek 48. İstanbul Maratonu sebebiyle aşağıda detayları belirtilen " +
            "hatlarımızdaki seferler gerçekleştirilemeyecektir. Bilgilerinize sunarız. " +
            "KADIKÖY-KARAKÖY-EMİNÖNÜ HATTI KADIKÖY KALKIŞ KARAKÖY KALKIŞ EMİNÖNÜ KALKIŞ 07:00 07:20 07:30 07:20 07:40 07:50 07:40 08:00 08:10 " +
            "KADIKÖY-BEŞİKTAŞ HATTI KADIKÖY KALKIŞ BEŞİKTAŞ KALKIŞ 7:45 8:15";

        [Fact]
        public void Saatliİptal_HatListelenenSaatlerArasındaKapalı()
        {
            var closures = Closures(Marathon).OrderBy(c => c.Line).ToList();

            Assert.Equal(new[] { "Kadıköy-Beşiktaş", "Kadıköy-Eminönü", "Kadıköy-Karaköy" }, closures.Select(c => c.Line));
            Assert.Equal((new TimeSpan(7, 45, 0), new TimeSpan(8, 15, 0)), (closures[0].From!.Value, closures[0].To!.Value));
            Assert.Equal((new TimeSpan(7, 0, 0), new TimeSpan(8, 10, 0)), (closures[2].From!.Value, closures[2].To!.Value));

            var status = new FerryStatus(new() { new FerryNotice("Maraton", "", closures) }, Today);
            Assert.Contains("Kadıköy-Karaköy", status.ClosedLinesAt(new TimeSpan(7, 30, 0)));
            Assert.DoesNotContain("Kadıköy-Karaköy", status.ClosedLinesAt(new TimeSpan(9, 0, 0)));   // aralık dışında hat açık
            Assert.Empty(status.ClosedLinesAt(new TimeSpan(6, 0, 0)));
        }

        [Fact]
        public void Saatliİptal_HatAdıFarklıysa_UçlarındanBulunur_BaşkaGününTablosuAtlanır()
        {
            // "Eyüpsultan-Üsküdar" bizim "Haliç" hattımız (iki ucu aynı). 07.12 tablosu yarına ait.
            var closures = Closures(
                "6-7 Aralık tarihlerinde aşağıdaki seferler yapılamayacaktır. " +
                "EYÜPSULTAN-ÜSKÜDAR HATTI 06.12.2026 TARİHLİ İPTAL SEFERLER 10:30 10:35 11:25 " +
                "ÜSKÜDAR-KARAKÖY HATTI 07.12.2026 TARİHLİ İPTAL SEFERLER 12:00 12:10");

            var haliç = Assert.Single(closures);
            Assert.Equal("Haliç", haliç.Line);
            Assert.Equal(new TimeSpan(11, 25, 0), haliç.To);
        }

        [Fact]
        public void TarifeDeğişikliği_İptalSayılmaz()
        {
            var closures = Closures(
                "Triatlon sebebiyle düzenlemeler yapılmış, bazı seferler gerçekleştirilemeyecektir. " +
                "KADIKÖY-KARAKÖY HATTI 06.12.2026 TARİHİNDE UYGULANIR KADIKÖY KALKIŞ 07:00 07:30");

            Assert.Empty(closures);
        }
    }

    public class TrafficStatusTests
    {
        [Theory]
        [InlineData(null, "bilinmiyor")]
        [InlineData(15, "🟢 akıcı")]
        [InlineData(30, "🟢 akıcı")]
        [InlineData(45, "🟡 normal")]
        [InlineData(70, "🟠 yoğun")]
        [InlineData(85, "🔴 çok yoğun")]
        public void İndekstenPuan(int? index, string level) =>
            Assert.Equal(level, new TrafficStatus(index, DateTime.Now, DateTime.Now).Level);

        // Katsayı = (1 + anlık/100) ÷ (1 + ortalama/100): indeks serbest akışa göre yüzde fazla süre
        [Theory]
        [InlineData(54, 30.6, 1.179)]    // akşam yoğunluğu: süreler %18 uzar
        [InlineData(5, 30.6, 0.804)]     // gece: %20 kısalır
        [InlineData(30, 30.0, 1.0)]      // ortalamada: değişmez
        public void OrtalamayaGöreKatsayı(int index, double average, double factor) =>
            Assert.Equal(factor, new TrafficStatus(index, DateTime.Now, DateTime.Now, average).Factor, precision: 3);

        [Fact]
        public void OrtalamaYoksaKatsayıBir() =>
            Assert.Equal(1, new TrafficStatus(54, DateTime.Now, DateTime.Now).Factor);
    }
}
