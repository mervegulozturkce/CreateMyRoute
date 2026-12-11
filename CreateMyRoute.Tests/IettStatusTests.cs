// ============================================================
// IettStatusTests.cs — İETT duyurularının okunması ve hat parçası kapanışları
// İçindekiler:
//   - RemoveLineSegment / CloseLineAt / WithLineClosures: hattın sadece bir parçası kapanır, asıl graf bozulmaz;
//     yön verilirse sadece o yön kapanır (ters yön çalışır)
//   - Analyze (yön): "X yönünde" / "X istikametinde" → sadece X yönü; önceki cümleden taşınan yön; gidiş / dönüş → iki yön
//   - Analyze: gerçek İETT duyuru metinlerinden (Ekim 2026) kapanacak hat, hat parçası ve durak
//   - IsActiveNow / Hours: duyurudaki saat aralığı
//   - Evaluate: tarihsiz geçici değişiklik İETT bittiğini duyurana kadar geçerli; belirli güne ait duyuru sadece o gün
//   - LineCodes: tarihlerdeki sayılar hat kodu sanılmaz
//   - ReadList / ReadDetail: İETT sitesinin HTML'inden liste ve duyuru metni (CSS'teki aynı ad metin sanılmaz)
// ============================================================
using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace CreateMyRoute.Tests
{
    public class LineClosureTests
    {
        // P ─98E─ Q ─98E─ R ─98E─ S, ayrıca Q ─M9─ R (başka hat)
        private static Graph BusGraph()
        {
            var g = new Graph();
            foreach (var s in new[] { "P", "Q", "R", "S" })
                g.AddStop(s);
            TestData.Add(g, "P", "Q", "Otobüs", "98E", 2);
            TestData.Add(g, "Q", "R", "Otobüs", "98E", 2);
            TestData.Add(g, "R", "S", "Otobüs", "98E", 2);
            TestData.Add(g, "Q", "R", "Metro", "M9", 5);
            return g;
        }

        [Fact]
        public void RemoveLineSegment_SadeceO_ParçaKapanır()
        {
            var g = BusGraph();

            Assert.True(g.RemoveLineSegment("98E", "Q", "S"));

            Assert.Contains(g.GetNeighbors("P"), c => c.Line == "98E");            // P–Q çalışıyor
            Assert.DoesNotContain(g.GetNeighbors("R"), c => c.Line == "98E");      // Q–R–S yok
            Assert.Contains(g.GetNeighbors("Q"), c => c.Line == "M9");             // başka hat etkilenmez
            Assert.Equal(2, g.ConnectionCount);
        }

        [Fact]
        public void RemoveLineSegment_DurakHattaDeğilse_HiçbirŞeyDeğişmez()
        {
            var g = BusGraph();

            Assert.False(g.RemoveLineSegment("98E", "P", "Yok"));
            Assert.False(g.RemoveLineSegment("M9", "P", "S"));   // M9 P'ye uğramıyor
            Assert.Equal(4, g.ConnectionCount);
        }

        [Fact]
        public void CloseLineAt_HatDurağaUğramaz_KomşularBirleştirilmez()
        {
            var g = BusGraph();

            g.CloseLineAt("98E", "Q");

            Assert.DoesNotContain(g.GetNeighbors("Q"), c => c.Line == "98E");
            Assert.DoesNotContain(g.GetNeighbors("P"), c => c.To == "R");   // süresi bilinmeyen bağlantı uydurulmaz
            Assert.Contains(g.GetNeighbors("Q"), c => c.Line == "M9");
        }

        [Fact]
        public void WithLineClosures_KopyayaUygulanır_AsılGrafBozulmaz()
        {
            var g = BusGraph();

            var closed = g.WithLineClosures(new[] { ("98E", "P", "Q", (string?)null) }, new[] { ("98E", "S", (string?)null) });

            Assert.Null(Dijkstra.FindFastest(closed, "P", "S"));
            Assert.NotNull(Dijkstra.FindFastest(g, "P", "S"));
            Assert.Same(g, g.WithLineClosures(Array.Empty<(string, string, string, string?)>(), Array.Empty<(string, string, string?)>()));
        }

        [Fact]
        public void RemoveLineSegment_YönVerilirse_SadeceOYönKapanır()
        {
            var g = BusGraph();

            g.RemoveLineSegment("98E", "Q", "S", toward: "S");   // S yönünde Q–S arası güzergâh dışı

            Assert.DoesNotContain(g.GetNeighbors("Q"), c => c.Line == "98E" && c.To == "R");
            Assert.DoesNotContain(g.GetNeighbors("R"), c => c.Line == "98E" && c.To == "S");
            Assert.Contains(g.GetNeighbors("S"), c => c.Line == "98E" && c.To == "R");   // ters yön çalışıyor
            Assert.Contains(g.GetNeighbors("R"), c => c.Line == "98E" && c.To == "Q");
            Assert.Null(Dijkstra.FindFastest(g.WithClosures(new[] { "M9" }, Array.Empty<string>()), "P", "S"));
            Assert.NotNull(Dijkstra.FindFastest(g, "S", "P"));
            Assert.Equal(4, g.ConnectionCount);   // tek yönü kalan bağlantılar hâlâ var
        }

        [Fact]
        public void CloseLineAt_YönVerilirse_SadeceOYöndekiSeferlerUğramaz()
        {
            var g = BusGraph();

            g.CloseLineAt("98E", "R", toward: "P");   // P yönündeki seferler R'ye uğramıyor

            Assert.DoesNotContain(g.GetNeighbors("S"), c => c.Line == "98E" && c.To == "R");   // P yönünde R'ye varılamaz
            Assert.DoesNotContain(g.GetNeighbors("R"), c => c.Line == "98E" && c.To == "Q");   // P yönünde R'den binilemez
            Assert.Contains(g.GetNeighbors("Q"), c => c.Line == "98E" && c.To == "R");         // S yönü uğruyor
            Assert.Contains(g.GetNeighbors("R"), c => c.Line == "98E" && c.To == "S");
        }
    }

    public class IettStatusTests
    {
        private static IettStatusService Service(Graph g) => new(null!, g, null!, NullLogger<IettStatusService>.Instance);

        // Gerçek duyuru (30 Ekim 2026, İstanbul Maratonu) — metrobüs hattımız 34'ün bir parçası kapanır
        private const string Marathon =
            "1 Kasım 2026 Pazar günü düzenlenecek olan Türkiye İş Bankası 48. İstanbul Maratonu nedeniyle, 15 Temmuz Şehitler Köprüsü, " +
            "03.00–15.00 saatleri arasında araç trafiğine kapatılacaktır. Metrobüs araçlarımız Maraton boyunca Zincirlikuyu – Söğütlüçeşme " +
            "istasyonları arasında hizmet veremeyecektir. Bu kapsamda metrobüs seferlerimiz; Söğütlüçeşme yönünde: Beylikdüzü Son Durak – " +
            "Mecidiyeköy istasyonları arasında, Beylikdüzü yönünde: Zincirlikuyu – Beylikdüzü Son Durak istasyonları arasında hizmet verecektir.";

        [Fact]
        public void Metrobüs_İkiİstasyonArasıKapanır_GerisiÇalışır()
        {
            var effects = Service(TestData.RealGraph).Analyze(Marathon);

            Assert.Equal(new[] { ("34", "Zincirlikuyu", "Söğütlüçeşme", (string?)null) }, effects.Segments);   // yön yok: iki yön
            Assert.Empty(effects.Lines);   // "hizmet verecektir" cümlesi hattı kapatmaz

            var closed = TestData.RealGraph.WithLineClosures(effects.Segments, effects.Stops);
            Assert.DoesNotContain(closed.GetNeighbors("Zincirlikuyu"), c => c.Line == "34" && c.To == "Burhaniye");
            Assert.Contains(closed.GetNeighbors("Zincirlikuyu"), c => c.Line == "34" && c.To == "Mecidiyeköy");
        }

        [Fact]
        public void GüzergahDışı_VeUğranmayanDurak_HatlaraUygulanır()
        {
            var g = new Graph();
            foreach (var s in new[] { "Talatpaşa Bulvarı", "Ara", "İncirli (E-5)", "Bezmialem Dragos Hastanesi", "Son" })
                g.AddStop(s);
            TestData.Add(g, "Talatpaşa Bulvarı", "Ara", "Otobüs", "98E", 2);
            TestData.Add(g, "Ara", "İncirli (E-5)", "Otobüs", "98E", 2);
            TestData.Add(g, "Son", "Bezmialem Dragos Hastanesi", "Otobüs", "16D", 2);

            // Gerçek duyurulardan (28 ve 23 Ekim 2026)
            var detour = Service(g).Analyze(
                "98E\nBakırköy yönünde Talatpaşa Bulvarı durağından güzergâh dışına çıkılarak dönüş yönündeki İncirli (E-5) durağından güzergâha girilecektir.");
            var skip = Service(g).Analyze(
                "16D HATTI Cemil Topuzlu Caddesi'nin kapatılması nedeniyle hattımız alternatif güzergâh üzerinden hizmet verecektir. " +
                "Bezmialem Dragos Hastanesi durağı hizmet dışı kalacaktır.");

            Assert.Equal(new[] { ("98E", "Talatpaşa Bulvarı", "İncirli (E-5)", (string?)null) }, detour.Segments);   // "Bakırköy" bu grafta yok
            Assert.Equal(new[] { ("16D", "Bezmialem Dragos Hastanesi", (string?)null) }, skip.Stops);
            Assert.Empty(detour.Lines);
            Assert.Empty(skip.Lines);
        }

        [Fact]
        public void YönBelirtilmiş_GüzergahDışı_SadeceOYönKapanır()
        {
            var g = new Graph();
            foreach (var s in new[] { "Avcılar", "Talatpaşa Bulvarı", "Ara", "İncirli (E-5)", "Bakırköy" })
                g.AddStop(s);
            TestData.Add(g, "Avcılar", "Talatpaşa Bulvarı", "Otobüs", "98E", 2);
            TestData.Add(g, "Talatpaşa Bulvarı", "Ara", "Otobüs", "98E", 2);
            TestData.Add(g, "Ara", "İncirli (E-5)", "Otobüs", "98E", 2);
            TestData.Add(g, "İncirli (E-5)", "Bakırköy", "Otobüs", "98E", 2);

            // Gerçek duyuru (İETT 3346, Ekim 2026)
            var effects = Service(g).Analyze(
                "98E\nBakırköy yönünde Talatpaşa Bulvarı durağından güzergâh dışına çıkılarak dönüş yönündeki İncirli (E-5) durağından güzergâha girilecektir.");

            Assert.Equal(new[] { ("98E", "Talatpaşa Bulvarı", "İncirli (E-5)", (string?)"Bakırköy") }, effects.Segments);
            Assert.Contains("98E: Talatpaşa Bulvarı – İncirli (E-5) arası güzergâh dışı (Bakırköy yönünde)", effects.Applied);

            var closed = g.WithLineClosures(effects.Segments, effects.Stops);
            Assert.DoesNotContain(closed.GetNeighbors("Talatpaşa Bulvarı"), c => c.To == "Ara");   // Bakırköy yönü
            Assert.Contains(closed.GetNeighbors("Ara"), c => c.To == "Talatpaşa Bulvarı");         // Avcılar yönü çalışıyor
        }

        [Fact]
        public void Yön_ÖncekiCümledenTaşınır_GidişDönüşİkiYönüKapatır()
        {
            var g = new Graph();
            foreach (var s in new[] { "Beylikdüzü", "Bağlar Caddesi", "Haramidere" })
                g.AddStop(s);
            TestData.Add(g, "Beylikdüzü", "Bağlar Caddesi", "Otobüs", "BM6", 2);
            TestData.Add(g, "Bağlar Caddesi", "Haramidere", "Otobüs", "BM6", 2);

            // İETT 3325 / 3304 (Eylül 2026) biçiminde: yön başlık cümlesinde, uğranmayan durak sonraki satırda
            var carried = Service(g).Analyze("BM6 hattımızda kalıcı güzergâh değişikliği yapılmıştır.\nBu kapsamda hattımız Haramidere yönünde;\nBağlar Caddesi durağına uğramayacaktır.");
            // İETT 3344 biçiminde: "Gidiş yönünde" bir durak değil
            var both = Service(g).Analyze("BM6 hattımızda gidiş yönünde Bağlar Caddesi durağına uğranılmayacak.");
            // İETT 3341 (Ekim 2026) biçiminde: yön cümlenin ortasında, sonraki cümleye taşınmaz
            var notCarried = Service(g).Analyze("BM6 hattımız alternatif güzergâhtan Haramidere yönündeki güzergâhına bağlanacaktır. Bağlar Caddesi durağı hizmet dışı kalacaktır.");

            Assert.Equal(new[] { ("BM6", "Bağlar Caddesi", (string?)"Haramidere") }, carried.Stops);
            Assert.Equal(new[] { ("BM6", "Bağlar Caddesi", (string?)null) }, both.Stops);
            Assert.Equal(new[] { ("BM6", "Bağlar Caddesi", (string?)null) }, notCarried.Stops);
        }

        [Fact]
        public void DuraklarHizmetVeremeyecek_SadeceDuraklarKapanır_HatÇalışır()
        {
            // Durak adı şehirde birden fazla yerde olduğu için grafta durak koduyla: "Hamitbey (123)"
            var g = new Graph();
            foreach (var s in new[] { "Bizimköy", "Hamitbey (123)", "Yalıkent", "Avcılar" })
                g.AddStop(s);
            TestData.Add(g, "Bizimköy", "Hamitbey (123)", "Otobüs", "300", 2);
            TestData.Add(g, "Hamitbey (123)", "Yalıkent", "Otobüs", "300", 2);
            TestData.Add(g, "Yalıkent", "Avcılar", "Otobüs", "300", 2);

            // Gerçek duyuru (16 Haziran 2025, İETT 3090)
            var effects = Service(g).Analyze(
                "Değerli Yolcularımızın Dikkatine, Altyapı çalışmaları nedeniyle, 300, 300B ve 303B numaralı hatlarımızın Avcılar " +
                "yönündeki güzergâhlarında bulunan Bizimköy, Mehmet Akif Ersoy Caddesi, Hamitbey, Araptepe Yalçın Sitesi ve Yalıkent " +
                "durakları geçici olarak hizmet veremeyecektir. Çalışmalar süresince ilgili hatlarda geçici güzergâh değişikliği uygulanacaktır.");

            Assert.Empty(effects.Lines);   // önceden 300 hattının tamamı kapanıyordu
            // "Avcılar yönündeki güzergâhlarında": Avcılar hattın durağı, kapanış sadece Avcılar yönünde
            Assert.Equal(new[] { ("300", "Bizimköy", (string?)"Avcılar"), ("300", "Hamitbey (123)", (string?)"Avcılar"), ("300", "Yalıkent", (string?)"Avcılar") }, effects.Stops);
        }

        [Fact]
        public void HatHizmetVeremeyecek_HatKapanır_TarihlerHatSanılmaz()
        {
            var g = new Graph();
            g.AddStop("X");
            g.AddStop("Y");
            TestData.Add(g, "X", "Y", "Otobüs", "20", 5);
            TestData.Add(g, "X", "Y", "Otobüs", "15D", 5);
            TestData.Add(g, "X", "Y", "Otobüs", "500T", 5);

            var effects = Service(g).Analyze(
                "20 Eylül 2026 Pazar günü yarış nedeniyle bazı yollar kapatılacaktır. " +
                "11ÇB, 15D, 20 ve 136Z hatlarımız: · Yarış güzergâhında uygulanacak trafik düzenlemesi nedeniyle hizmet veremeyecektir. " +
                "E-3, 500T ve 622 hatlarımız: · 15 Temmuz Şehitler Köprüsü'nü kullanarak seferlerine devam edecektir.");

            Assert.Equal(new[] { "15D", "20" }, effects.Lines);   // 500T devam ediyor; "20 Eylül" tarih, hat değil
        }

        [Fact]
        public void BizimVerimizdeOlmayanHat_HiçbirŞeyKapatmaz()
        {
            var effects = Service(TestData.RealGraph).Analyze(
                "11ÇB, 15D ve 136Z hatlarımız yarış nedeniyle hizmet veremeyecektir.");

            Assert.Empty(effects.Lines);
            Assert.Empty(effects.Applied);
        }

        [Theory]
        [InlineData("18.00–20.00 saatleri arasında", 19, true)]
        [InlineData("18.00–20.00 saatleri arasında", 21, false)]
        [InlineData("saat 10.00’dan etkinlik bitimine kadar", 9, false)]
        [InlineData("saat 10.00’dan etkinlik bitimine kadar", 23, true)]
        [InlineData("saat belirtilmemiş, bütün gün", 3, true)]
        [InlineData("17.10.2026 Cumartesi gününden itibaren", 3, true)]   // tarih saat sanılmaz
        public void IsActiveNow_SaatAralığınaBakar(string text, int hour, bool expected)
        {
            Assert.Equal(expected, IettStatusService.IsActiveNow(text, TimeSpan.FromHours(hour)));
        }

        [Fact]
        public void Hours_EkrandaGösterilecekSaatler()
        {
            Assert.Equal("03.00–15.00", IettStatusService.Hours(Marathon));
            Assert.Null(IettStatusService.Hours("Saat yok."));
        }

        // Gerçek duyurulara benzer: 34 numaralı metrobüs hattımızda geçici değişiklik, sonra eski güzergâha dönüş
        private static Announcement Temporary(int id, DateTime published) => new(id, "Metrobüs hattımız hakkında", published,
            "Yol çalışması nedeniyle 34 numaralı hattımız Zincirlikuyu – Söğütlüçeşme istasyonları arasında geçici olarak hizmet veremeyecektir.");

        private static Announcement Returned(int id, DateTime published, string when = "") => new(id, "Metrobüs hattımız hakkında", published,
            $"Çalışmalar tamamlanmıştır. 34 numaralı hattımız {when}eski güzergâhında hizmet vermeye başlayacaktır.");

        [Fact]
        public void TarihsizGeçiciDeğişiklik_BitişiDuyurulanaKadarGeçerli()
        {
            var now = new DateTime(2026, 12, 6, 12, 0, 0);
            var service = Service(TestData.RealGraph);

            var ongoing = service.Evaluate(new[] { Temporary(1, new DateTime(2026, 10, 20)) }, now);
            var notice = Assert.Single(ongoing.Notices);
            Assert.Equal(new DateTime(2026, 10, 20), notice.Since);   // 1,5 ay önce yayımlandı ama hâlâ geçerli
            Assert.Equal(new[] { ("34", "Zincirlikuyu", "Söğütlüçeşme", (string?)null) }, ongoing.ClosedSegments);

            var ended = service.Evaluate(new[] { Temporary(1, new DateTime(2026, 10, 20)), Returned(2, new DateTime(2026, 11, 1)) }, now);
            Assert.Empty(ended.ClosedSegments);
            Assert.DoesNotContain(ended.Notices, n => n.Since != null);
        }

        [Fact]
        public void DönüşTarihiGelmediyse_GeçiciDeğişiklikSürer()
        {
            var now = new DateTime(2026, 12, 6, 12, 0, 0);

            var status = Service(TestData.RealGraph).Evaluate(new[]
            {
                Temporary(1, new DateTime(2026, 10, 20)),
                Returned(2, new DateTime(2026, 12, 1), "10 Aralık 2026 tarihinden itibaren ")
            }, now);

            Assert.NotEmpty(status.ClosedSegments);
        }

        [Fact]
        public void BelirliGüneAitDuyuru_GeçiciKelimesiOlsaBile_SadeceOGünGeçerli()
        {
            var race = new Announcement(1, "Yarış", new DateTime(2026, 9, 18),
                "20 Eylül 2026 Pazar günü yarış nedeniyle geçici güzergâh düzenlemesi: metrobüs Zincirlikuyu – Söğütlüçeşme istasyonları arasında hizmet veremeyecektir.");

            Assert.Empty(Service(TestData.RealGraph).Evaluate(new[] { race }, new DateTime(2026, 12, 6)).Notices);
            Assert.Single(Service(TestData.RealGraph).Evaluate(new[] { race }, new DateTime(2026, 9, 20, 12, 0, 0)).Notices);
        }

        [Fact]
        public void LineCodes_TarihlerdekiSayılarHatSanılmaz()
        {
            var codes = IettStatusService.LineCodes("15 Temmuz Şehitler Köprüsü nedeniyle 15D, E-59 ve 300 numaralı hatlarımız");

            Assert.Equal(new[] { "15d", "300", "e59" }, codes.OrderBy(c => c));
        }

        [Fact]
        public void ReadDetail_CssteGeçenAynıAdıMetinSanmaz()
        {
            string html = """
                <style>.news-detail-entry strong { font-weight: 700 !important; }</style>
                <div>Haberler/Duyuru Menüsü</div>
                <div class="news-detail-date"><time>28 Ekim 2026</time></div>
                <div class="news-detail-entry"><p>Asıl duyuru metni.</p></div>
                <div class="share-content">Paylaş</div>
                """;

            var (_, body) = IettStatusService.ReadDetail(html);

            Assert.Equal("Asıl duyuru metni.", body.Trim());
        }

        [Fact]
        public void ReadList_VeReadDetail_SiteninHtmlYapısınıOkur()
        {
            string list = """
                <a class="mini-news-row" href="/Announcement/Detail/3347" style="color: #000000;">
                    <div class="date">
                        30 Ekim 2026
                    </div>
                    <div class="info">
                        T&#252;rkiye İş Bankası 48. İstanbul Maratonu
                    </div>
                </a>
                """;
            string detail = """
                <div class="news-detail-date"><time>28 Ekim 2026</time></div>
                <div class="news-detail-entry"><p>Sayın Yolcularımız,<br/><br/>98E Bakırköy yönünde &#252;st ge&#231;it.</p></div>
                <div class="share-content">Paylaş</div>
                """;

            Assert.Equal(new[] { (3347, "Türkiye İş Bankası 48. İstanbul Maratonu") }, IettStatusService.ReadList(list));
            var (published, body) = IettStatusService.ReadDetail(detail);
            Assert.Equal(new DateTime(2026, 10, 28), published);
            Assert.Contains("98E Bakırköy yönünde üst geçit.", body);
            Assert.DoesNotContain("Paylaş", body);
        }
    }
}
