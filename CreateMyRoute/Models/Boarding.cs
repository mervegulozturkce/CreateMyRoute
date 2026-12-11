// ============================================================
// Boarding.cs — bir araca binerken durakta beklenen süre
// İçindekiler:
//   - BoardingKind: bekleme biliniyor mu, o saatten sonra sefer var mı
//   - Boarding: bekleme (saniye) ve binilen aracın duraktan geçiş saati
//   - IDepartures: "bu bağlantıya bu saatte binersem ne kadar beklerim, araç ne kadar sürede gider?" (Dijkstra sorar);
//     TrafficAt / Seconds: karayolu süresinin o saatin trafiğine göre katsayısı ve bağlantının o saatteki süresi
// ============================================================
// Bekleme = durağa gelen ilk uygun aracın saati − durağa varış saati (kullanıcının kararı, Aralık 2026).
// Saatler aramanın başladığı günün gece yarısından itibaren saniye.
namespace CreateMyRoute.Models
{
    public enum BoardingKind
    {
        Unknown,     // bu hattın sefer saatleri yok (M11, minibüs...): bekleme bilinmiyor, sabit tahmin eklenir (DepartureBoard)
        Timed,       // sefer saatinden bulundu
        Range,       // sefer saati yok, yalnızca bekleme aralığı biliniyor (Marmaray 8–15 dk): ortası sayılır
        NoService    // bu saatten sonra (bugün) sefer yok ya da gece dolmuş / minibüse binilmez: bağlantı kullanılamaz
    }

    // At: binilen aracın duraktan geçiş saati (Timed ise). MinSec / MaxSec: bekleme aralığı (Range ise)
    // RideSec: binilen seferin bu bağlantıdaki süresi (0: bilinmiyor, bağlantının ortalama süresi)
    public readonly record struct Boarding(BoardingKind Kind, int WaitSec = 0, int At = 0, int MinSec = 0, int MaxSec = 0,
                                           int RideSec = 0)
    {
        // Kullanıcının kararı (Aralık 2026): saati bilinen bir araca aktarmada gelen araç en az 3 dk sonra olmalı. Otobüsün
        // ara durağa geliş saati tahmini (sefer süresi mesafeyle bölünüyor), 0–1 dk'lık aktarmalar gerçekte çoğunlukla kaçar;
        // İETT verisinde resmî en az aktarma süresi yok (tahmini, ekranda belirtilir).
        public const int TransferMarginSec = 3 * 60;

        public static readonly Boarding Unknown = new(BoardingKind.Unknown);
        public static readonly Boarding NoService = new(BoardingKind.NoService);
    }

    public interface IDepartures
    {
        // clock: durağa varış saati. c: binilecek bağlantı (yürüme değil)
        Boarding Board(Connection c, int clock);

        // transfer: daha önce bir araca binilmiş (aktarma). Saati bilinen araçta en az TransferMarginSec sonra gelen
        // araca binilir; bekleme payı da içerir. Saati bilinmeyen (aralık / tahmini bekleme) araçta pay eklenmez.
        Boarding Board(Connection c, int clock, bool transfer)
        {
            if (!transfer)
                return Board(c, clock);
            var boarding = Board(c, clock + Boarding.TransferMarginSec);
            return boarding.Kind == BoardingKind.Timed
                ? boarding with { WaitSec = boarding.WaitSec + Boarding.TransferMarginSec }
                : Board(c, clock);
        }

        // Aynı araçta kalarak bağlantıya clock'ta girince seferin bu bağlantıdaki süresi (bilinmiyorsa 0):
        // clock'tan önce ya da tam o anda bağlantıya giren son sefer (yolcunun içinde olduğu sefer)
        int Ride(Connection c, int clock) => 0;

        // Bağlantının bütün seferlerindeki en kısa süre (bilinmiyorsa 0): A* tahmini bundan kısa olmamalı
        int MinRide(Connection c) => 0;

        // Bağlantıya clock'ta girince süresine ek katsayı: graftaki (yola çıkış saatinin) trafiğe göre o saatin trafiği.
        // Karayolu dışında ve saatlik trafik bilinmiyorsa 1
        double TrafficAt(Connection c, int clock) => 1;

        // TrafficAt'in en küçük değeri: A* tahmini (en yüksek hız) bununla kurulur, trafiğin hafiflediği saatte de aşılmaz
        double MinTraffic => 1;

        // Bağlantıya clock'ta girince süresi (saniye): binilen seferin süresi (ride; 0 = bağlantının süresi) × o saatin katsayısı
        int Seconds(Connection c, int ride, int clock)
        {
            int seconds = c.SecondsFor(ride);
            double factor = TrafficAt(c, clock);
            return factor == 1 ? seconds : Math.Max(1, (int)Math.Round(seconds * factor));
        }
    }
}
