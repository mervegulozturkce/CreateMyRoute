// ============================================================
// TransitFare.cs — toplu taşımayla gidilirse kaç TL (İstanbulkart tam bilet, İBB ücret tarifesi)
// İçindekiler:
//   - FareLeg / FareResult: ücreti hesaplanan biniş, sonuç (en az / en çok TL, ücreti bilinmeyen binişler)
//   - LegsOf: rotayı binişlere böler (hat, durak sayısı, biniş dakikası; minibüste duraklar arası kuş uçuşu km)
//   - Compute: binişlerin toplam ücreti (aktarma basamakları, 120 dk aktarma süresi)
//   - Tablolar: aktarma basamakları, metrobüs / Marmaray / M11 durak sayısına göre, vapur iskele çiftleri,
//     tarifesi farklı otobüs hatları, minibüs km tablosu, taksi dolmuş hatları
// ============================================================
// Kaynak: İBB Toplu Ulaşım Hizmetleri Müdürlüğü ücret tarifeleri (https://tuhim.ibb.gov.tr/ucret-tarifeler/):
// "İstanbulkart (Elektronik Bilet) Ücret Tarifeleri", "Minibüs Taşımacılığı Ücret Tarifesi", "Taksi Dolmuş Taşımacılığı
// Ücret Tarifeleri"; 17.07.2026 tarih ve 813 sayılı İBB Meclis Kararı, 20.07.2026'dan geçerli. Tarife değişince buradaki
// rakamlar elle güncellenir (PDF; okunabilir bir servisi yok). Hepsi "Tam" (indirimsiz) İstanbulkart ücretidir.
//
// Kurallar (tarifenin "Elektronik Bilet Ücret Tarifesi Esasları"ndan):
//   - Otobüs, metro, tramvay, füniküler, teleferik: ilk biniş 46,20 TL, sonraki binişler aktarma basamağıyla
//     (34,40 / 26,42 / 17,18). Aktarma süresi ilk binişten itibaren 120 dk; sonra yeniden ilk biniş.
//   - Metrobüs ve Marmaray durak sayısına göre ücretlenir, aktarma indirimi almaz ama sonraki biniş için aktarma sayılır.
//   - M11 istasyon sayısına göre; tarife "aktarma alır" der ama indirimin nasıl uygulandığını yazmaz: tam ücret yazılır.
//   - Vapur: ilk binişte iskele çiftinin ücreti (tabloda olmayan çift "bilinmiyor"; tarife eksik matrise atıf yapıyor),
//     aktarmayla binişte deniz aktarma ücreti (41,43 / 34,28 / 29,92). Adalar 151,23 (ilk biniş ve aktarma aynı).
//   - Tarifesi farklı otobüs hatları (ekspres, köprü geçişli...): kendi ücreti, aktarma indirimi yok. Tarife değişme
//     noktası olan hatlarda kısa binişin ücreti farklı: nereden binildiği hesaplanmadığı için aralık (en az – en çok).
//   - Minibüs nakit, km'ye göre; km duraklar arası kuş uçuşu toplamıdır (yol biraz daha uzun olabilir). Dolmuş hat ücreti.
//     İkisi İstanbulkart aktarmasına girmez.
// Hesaba katılmayanlar (ekranda not): gece 00:30–05:30 çift tarife, kişiselleştirilmiş kartla denize / denizden aktarmada
// %50 indirim, Kadıköy rıhtımındaki ücretsiz otobüs aktarmaları, öğrenci / indirimli / abonman kartlar.
using CreateMyRoute.Models;

namespace CreateMyRoute.Services
{
    // Hops: binişte geçilen durak sayısı; StartMinute: yola çıkıştan binişe dakika; Km: minibüs için mesafe
    public record FareLeg(string Vehicle, string Line, string From, string To, int Hops, int StartMinute, double? Km = null);

    // Unknown: ücreti tarifede bulunamayan binişler ("Vapur Üsküdar → Karaköy"); toplam bunlar hariçtir
    public record FareResult(decimal Low, decimal High, List<string> Unknown)
    {
        public bool HasRange => Round(Low) != Round(High);
        public static int Round(decimal tl) => (int)Math.Round(tl, MidpointRounding.AwayFromZero);
    }

    public static class TransitFare
    {
        public const int TransferWindowMinutes = 120;

        // İlk biniş, 1., 2., 3. ve sonraki aktarmalar
        private static readonly decimal[] Ladder = { 46.20m, 34.40m, 26.42m, 17.18m };
        private static readonly decimal[] SeaTransfer = { 41.43m, 34.28m, 29.92m };   // 1., 2., 3. ve sonraki aktarma
        private const decimal Islands = 151.23m;

        // (en fazla durak, ücret)
        private static readonly (int MaxHops, decimal Fare)[] Metrobus =
        {
            (1, 33.08m), (2, 39.57m), (3, 46.20m), (9, 52.81m), (15, 58.00m), (21, 60.69m), (27, 62.67m), (33, 64.03m), (int.MaxValue, 68.59m)
        };
        private static readonly (int MaxHops, decimal Fare)[] Marmaray =
        {
            (7, 37.40m), (14, 47.74m), (21, 55.11m), (28, 63.56m), (35, 74.24m), (int.MaxValue, 82.17m)
        };
        private static readonly (int MaxHops, decimal Fare)[] M11 =
        {
            (3, 37.40m), (6, 42.34m), (8, 47.89m), (10, 53.74m), (12, 59.90m), (14, 66.39m), (int.MaxValue, 73.19m)
        };

        // Minibüs: (en fazla km, ücret); 20 km üstü her km için 1,50 TL
        private static readonly (double MaxKm, decimal Fare)[] Minibus = { (4, 43m), (7, 45m), (11, 46m), (15, 47m), (20, 52m) };

        private static readonly HashSet<string> IslandPiers = new() { "Büyükada", "Heybeliada", "Burgazada", "Kınalıada", "Sedef Adası" };

        // Vapur iskele çiftleri (tarifedeki "Şehir İçi Vapurları, Özel Deniz Motorları" tablosu)
        private static readonly Dictionary<(string, string), decimal> Ferry = Pairs(new (string, string, decimal)[]
        {
            ("Üsküdar", "Eminönü", 58.52m), ("Ortaköy", "Üsküdar", 51.81m), ("Ortaköy", "Kadıköy", 71.07m), ("Üsküdar", "Kadıköy", 62.70m),
            ("Kadıköy", "Eminönü", 65.21m), ("Kadıköy", "Karaköy", 65.21m), ("Beşiktaş", "Üsküdar", 50.15m), ("Kabataş", "Üsküdar", 51.81m),
            ("Kadıköy", "Beşiktaş", 65.21m), ("Kadıköy", "Kabataş", 62.70m), ("Karaköy", "Bostancı", 76.90m), ("Bostancı", "Kabataş", 76.90m),
            ("Anadolu Hisarı", "Küçüksu", 50.15m), ("Anadolu Hisarı", "Aşiyan", 50.15m), ("Küçüksu", "Aşiyan", 50.15m),
            ("Aşiyan", "Üsküdar", 68.53m), ("Beykoz", "Sarıyer", 61.04m), ("Çengelköy", "Kabataş", 61.85m), ("İstinye", "Çubuklu", 50.15m)
        });

        // Tarifesi farklı otobüs hatları: (en az, en çok); ikisi farklıysa tarife değişme noktası var (kısa biniş ucuz / pahalı)
        private static readonly Dictionary<string, (decimal Low, decimal High)> SpecialBus = new()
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

        // Taksi dolmuş hatları (tarifede olmayan hat "bilinmiyor")
        private static readonly Dictionary<string, decimal> Dolmus = new()
        {
            ["BŞK1"] = 55m, ["BŞK2"] = 55m, ["BŞK5"] = 65m, ["D11"] = 95m, ["D15"] = 110m, ["D41"] = 70m, ["D44"] = 65m, ["D46"] = 55m,
            ["D21"] = 55m, ["D22"] = 65m, ["D25"] = 55m, ["D28"] = 145m, ["D30"] = 55m, ["D58"] = 55m, ["D31"] = 130m, ["D34"] = 70m,
            ["D38"] = 65m, ["D61"] = 145m
        };

        // Rotanın binişleri (ekrandaki parçalarla aynı kural: hat ya da araç değişince ya da aynı hatta yeniden binilince
        // yeni biniş). offsetMinutes: rota yola çıkıştan bu kadar sonra başlıyor (gezide önceki bacaklar + gezi süreleri)
        public static List<FareLeg> LegsOf(RouteResult route, Func<string, (double Lat, double Lon)?> locate, int offsetMinutes = 0)
        {
            var legs = new List<FareLeg>();
            FareLeg? current = null;
            for (int i = 0; i < route.Steps.Count; i++)
            {
                var s = route.Steps[i];
                double? km = locate(s.From) is { } a && locate(s.To) is { } b ? new StationPoint("", "", a.Lat, a.Lon).MetersTo(new StationPoint("", "", b.Lat, b.Lon)) / 1000 : null;
                if (current == null || current.Line != s.Line || current.Vehicle != s.Vehicle || route.Boardings.ContainsKey(i))
                {
                    int start = offsetMinutes + (route.StepStart(i) ?? 0) / 60;
                    current = new FareLeg(s.Vehicle, s.Line, s.From, s.To, 1, start, km);
                    legs.Add(current);
                }
                else
                {
                    current = current with { To = s.To, Hops = current.Hops + 1, Km = current.Km + km };
                    legs[^1] = current;
                }
            }
            return legs.Where(l => l.Vehicle != WalkingNetworkBuilder.Vehicle).ToList();
        }

        public static FareResult Compute(IEnumerable<FareLeg> legs)
        {
            decimal low = 0, high = 0;
            var unknown = new List<string>();
            int boardings = 0, windowStart = 0;   // İstanbulkart binişleri (aktarma basamağı) ve aktarma süresinin başı

            foreach (var leg in legs)
            {
                if (leg.Vehicle is "Minibüs" or "Dolmuş")   // nakit, aktarmaya girmez
                {
                    decimal? cash = leg.Vehicle == "Minibüs" ? MinibusFare(leg.Km) : Dolmus.TryGetValue(leg.Line, out var d) ? d : null;
                    if (cash is decimal c)
                    {
                        low += c;
                        high += c;
                    }
                    else
                        unknown.Add($"{leg.Vehicle} {leg.Line}");
                    continue;
                }

                if (boardings == 0 || leg.StartMinute - windowStart > TransferWindowMinutes)
                {
                    boardings = 0;
                    windowStart = leg.StartMinute;
                }
                int transfer = boardings;   // 0 = ilk biniş
                boardings++;

                (decimal Low, decimal High)? fare = leg.Vehicle switch
                {
                    "Metrobüs" => Same(ByHops(Metrobus, leg.Hops)),
                    "Marmaray" => Same(ByHops(Marmaray, leg.Hops)),
                    "Metro" when leg.Line == "M11" => Same(ByHops(M11, leg.Hops)),
                    "Vapur" => FerryFare(leg, transfer),
                    "Otobüs" when SpecialBus.TryGetValue(leg.Line, out var special) => special,
                    _ => Same(Ladder[Math.Min(transfer, Ladder.Length - 1)])
                };
                if (fare is var (l, h))
                {
                    low += l;
                    high += h;
                }
                else
                    unknown.Add($"{leg.Vehicle} {leg.From} → {leg.To}");
            }
            return new FareResult(low, high, unknown);
        }

        private static (decimal, decimal)? FerryFare(FareLeg leg, int transfer)
        {
            if (IslandPiers.Contains(leg.From) || IslandPiers.Contains(leg.To))
                return Same(Islands);
            if (transfer > 0)
                return Same(SeaTransfer[Math.Min(transfer, SeaTransfer.Length) - 1]);
            return Ferry.TryGetValue((leg.From, leg.To), out var fare) ? Same(fare) : null;
        }

        private static decimal? MinibusFare(double? km)
        {
            if (km is not double k)
                return null;
            foreach (var (maxKm, fare) in Minibus)
                if (k <= maxKm)
                    return fare;
            return 52m + 1.50m * (decimal)Math.Ceiling(k - 20);
        }

        private static decimal ByHops((int MaxHops, decimal Fare)[] table, int hops) => table.First(t => hops <= t.MaxHops).Fare;

        private static (decimal, decimal) Same(decimal fare) => (fare, fare);

        private static Dictionary<(string, string), decimal> Pairs((string A, string B, decimal Fare)[] pairs)
        {
            var result = new Dictionary<(string, string), decimal>();
            foreach (var (a, b, fare) in pairs)
            {
                result[(a, b)] = fare;
                result[(b, a)] = fare;
            }
            return result;
        }
    }
}
