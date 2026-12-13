// ============================================================
// TransitFare.cs — toplu taşımayla gidilirse kaç TL (İstanbulkart tam bilet, İBB ücret tarifesi)
// İçindekiler:
//   - FareLeg / FareResult: ücreti hesaplanan biniş, sonuç (en az / en çok TL, ücreti bilinmeyen binişler)
//   - LegsOf: rotayı binişlere böler (hat, durak sayısı, biniş dakikası; minibüste duraklar arası kuş uçuşu km)
//   - Compute: binişlerin toplam ücreti (aktarma basamakları, 120 dk aktarma süresi)
// ============================================================
// Kaynak: İBB Toplu Ulaşım Hizmetleri Müdürlüğü ücret tarifeleri (https://tuhim.ibb.gov.tr/ucret-tarifeler/):
// "İstanbulkart (Elektronik Bilet) Ücret Tarifeleri", "Minibüs Taşımacılığı Ücret Tarifesi", "Taksi Dolmuş Taşımacılığı
// Ücret Tarifeleri". Rakamlar koda yazılmaz, PDF'ten okunur (FareTables: TariffParser; TariffService günde bir kez İBB'den
// yenisini indirir). Hepsi "Tam" (indirimsiz) İstanbulkart ücretidir; aşağıdaki rakamlar 20.07.2026 tarifesinden örnektir.
//
// Kurallar (tarifenin "Elektronik Bilet Ücret Tarifesi Esasları"ndan):
//   - Otobüs, metro, tramvay, füniküler, teleferik: ilk biniş 46,20 TL, sonraki binişler aktarma basamağıyla
//     (34,40 / 26,42 / 17,18). Aktarma süresi ilk binişten itibaren 120 dk; sonra yeniden ilk biniş.
//   - Metrobüs ve Marmaray durak sayısına göre ücretlenir, aktarma indirimi almaz ama sonraki biniş için aktarma sayılır.
//   - M11 istasyon sayısına göre; tarife "aktarma alır" der ama indirimin nasıl uygulandığını yazmaz: tam ücret yazılır.
//   - Vapur: ilk binişte iskele çiftinin ücreti (tabloda olmayan çift "bilinmiyor"; tarife eksik matrise atıf yapıyor;
//     çok iskeleli hatta yalnızca baştan sona ücreti var),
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

        private static readonly HashSet<string> IslandPiers = new() { "Büyükada", "Heybeliada", "Burgazada", "Kınalıada", "Sedef Adası" };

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

        public static FareResult Compute(IEnumerable<FareLeg> legs, FareTables tables)
        {
            var card = tables.Card;
            decimal low = 0, high = 0;
            var unknown = new List<string>();
            int boardings = 0, windowStart = 0;   // İstanbulkart binişleri (aktarma basamağı) ve aktarma süresinin başı

            foreach (var leg in legs)
            {
                if (leg.Vehicle is "Minibüs" or "Dolmuş")   // nakit, aktarmaya girmez
                {
                    decimal? cash = leg.Vehicle == "Minibüs" ? MinibusFare(tables.Minibus, leg.Km) : tables.Dolmus.TryGetValue(IettGtfsService.Code(leg.Line), out var d) ? d : null;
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
                    "Metrobüs" => Same(ByHops(card.Metrobus, leg.Hops)),
                    "Marmaray" => Same(ByHops(card.Marmaray, leg.Hops)),
                    "Metro" when leg.Line == "M11" => Same(ByHops(card.M11, leg.Hops)),
                    "Vapur" => FerryFare(card, leg, transfer),
                    "Otobüs" when card.SpecialBus.TryGetValue(leg.Line, out var special) => special,
                    _ => Same(card.Ladder[Math.Min(transfer, card.Ladder.Length - 1)])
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

        private static (decimal, decimal)? FerryFare(CardTariff card, FareLeg leg, int transfer)
        {
            if (IslandPiers.Contains(leg.From) || IslandPiers.Contains(leg.To))
                return Same(card.Islands);
            if (transfer > 0)
                return Same(card.SeaTransfer[Math.Min(transfer, card.SeaTransfer.Length) - 1]);
            return card.Ferry.TryGetValue((leg.From, leg.To), out var fare) ? Same(fare) : null;
        }

        private static decimal? MinibusFare(MinibusTariff tariff, double? km)
        {
            if (km is not double k)
                return null;
            foreach (var (maxKm, fare) in tariff.Table)
                if (k <= maxKm)
                    return fare;
            return k <= tariff.OverKm ? tariff.Table[^1].Fare : tariff.OverFare + tariff.ExtraPerKm * (decimal)Math.Ceiling(k - tariff.OverKm);
        }

        private static decimal ByHops((int MaxHops, decimal Fare)[] table, int hops) => table.First(t => hops <= t.MaxHops).Fare;

        private static (decimal, decimal) Same(decimal fare) => (fare, fare);

    }
}
