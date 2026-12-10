// ============================================================
// Boarding.cs — bir araca binerken durakta beklenen süre
// İçindekiler:
//   - BoardingKind: bekleme biliniyor mu, o saatten sonra sefer var mı
//   - Boarding: bekleme (saniye) ve binilen aracın duraktan geçiş saati
//   - IDepartures: "bu bağlantıya bu saatte binersem ne kadar beklerim?" (Dijkstra sorar)
// ============================================================
// Bekleme = durağa gelen ilk uygun aracın saati − durağa varış saati (kullanıcının kararı, Aralık 2026).
// Saatler aramanın başladığı günün gece yarısından itibaren saniye.
namespace CreateMyRoute.Models
{
    public enum BoardingKind
    {
        Unknown,     // bu hattın sefer saatleri yok (metro, Marmaray, tramvay, minibüs...): bekleme bilinmiyor, 0 sayılır
        Timed,       // sefer saatinden bulundu
        NoService    // hattın saatleri var ama bu saatten sonra (bugün) sefer yok: bağlantı kullanılamaz
    }

    // At: binilen aracın duraktan geçiş saati (Timed ise)
    public readonly record struct Boarding(BoardingKind Kind, int WaitSec = 0, int At = 0)
    {
        public static readonly Boarding Unknown = new(BoardingKind.Unknown);
        public static readonly Boarding NoService = new(BoardingKind.NoService);
    }

    public interface IDepartures
    {
        // clock: durağa varış saati. c: binilecek bağlantı (yürüme değil)
        Boarding Board(Connection c, int clock);
    }
}
