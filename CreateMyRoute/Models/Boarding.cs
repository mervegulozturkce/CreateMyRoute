// ============================================================
// Boarding.cs — bir araca binerken durakta beklenen süre
// İçindekiler:
//   - BoardingKind: bekleme biliniyor mu, o saatten sonra sefer var mı
//   - Boarding: bekleme (saniye) ve binilen aracın duraktan geçiş saati
//   - IDepartures: "bu bağlantıya bu saatte binersem ne kadar beklerim, araç ne kadar sürede gider?" (Dijkstra sorar)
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
        public static readonly Boarding Unknown = new(BoardingKind.Unknown);
        public static readonly Boarding NoService = new(BoardingKind.NoService);
    }

    public interface IDepartures
    {
        // clock: durağa varış saati. c: binilecek bağlantı (yürüme değil)
        Boarding Board(Connection c, int clock);

        // Aynı araçta kalarak bağlantıya clock'ta girince seferin bu bağlantıdaki süresi (bilinmiyorsa 0):
        // clock'tan önce ya da tam o anda bağlantıya giren son sefer (yolcunun içinde olduğu sefer)
        int Ride(Connection c, int clock) => 0;

        // Bağlantının bütün seferlerindeki en kısa süre (bilinmiyorsa 0): A* tahmini bundan kısa olmamalı
        int MinRide(Connection c) => 0;
    }
}
