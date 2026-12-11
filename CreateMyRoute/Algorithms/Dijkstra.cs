// ============================================================
// Dijkstra.cs — en kısa süreli rota (MinHeap kullanır)
// İçindekiler:
//   - FindFastest: iki durak arası en hızlı rota; durakta bekleme (sefer saatleri), aktarma cezası, allow, cost ayarlanabilir;
//     estimate verilirse A* (hedefe kalan sürenin alt sınırıyla hedef yönüne öncelik)
//   - AllTimesFrom: bir duraktan bütün duraklara en kısa süre (gezi planı için)
//   - Search: ikisinin ortak arama döngüsü
//   - Arrive: bir bağlantıdan geçince varış süresi (binişte bekleme + ceza + yol)
// Art arda iki yürüme yok (kullanıcının kararı): yürüme en fazla 10 dk'lık tek parça, sonra bir araca binilir
// ============================================================
//BFS adım sayıyordu, Dijkstra süre sayar (saniye; aktarma cezası dakika olarak verilir, saniyeye çevrilir)
//Henüz kesinleşmemiş durakların içinden, başlangıca en yakın olanı al. Onun süresi artık kesindir. Komşularına "benim üzerimden gelirsen şu kadar sürer" diye haber ver. Tekrarla.
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Algorithms
{
    public static class Dijkstra
    {
        // En kısa süreli rota.
        //
        // Durum = (durak, o durağa gelinen hat, yürüyerek mi gelindi). Aynı durağa farklı hatlarla gelmek farklı durumdur:
        // aynı hatta devam eden araçta kalır (beklemez), başka hatta geçen iner ve bekler. Yürüyerek gelinen durumdan
        // yeniden yürünemez (iki kısa yürüyüş birleşip 10 dk sınırını aşmasın).
        //
        // Bekleme (departures verilirse): araca her binişte (başlangıçta, aktarmada, yürüdükten sonra) durağa varış
        // saatinden sonra o duraktan geçen ilk aracın saatine kadar beklenir. Saat = startClock + o ana kadarki süre.
        // Seferi saatli olmayan hatlarda (metro vb.) bekleme bilinmez, 0 sayılır; o saatten sonra seferi kalmayan hat kullanılmaz.
        // Erken varan hiçbir zaman geç varandan sonra yola çıkmaz (sonraki araç ya aynı araç ya daha erkeni), bu yüzden
        // Dijkstra'nın "en yakını kesinleştir" kuralı beklemeyle de doğru kalır.
        // Eşitlik: aynı süreli iki yoldan daha az aktarmalısı, o da eşitse daha az yürünenlisi seçilir (Tie). Aynı otobüse
        // aktarmasız binen yol aktarmalısıyla, yakın durakta bekleyen yol uzak durağa yürüyenle aynı sürede varır.
        // Zaman: O(E log E) (her binişte bir ikili arama, O(log s), s: o duraktan geçen sefer sayısı), bellek: O(E)
        //
        // transferPenaltyMin: aktarma başına eklenen tercih cezası (0 = gerçek süre). Ekrandaki süreye eklenmez; sadece
        // "az aktarmalı" rotaları bulmak için (RoutePlanner).
        // allow: hangi bağlantılar kullanılabilir (null = hepsi), örn. "sadece raylı sistem"
        // cost:  bir bağlantının algoritmaya göre maliyeti, saniye (null = süresi), örn. vapuru cazip göstermek için
        // estimate: verilirse A*. Sıra "şimdiye kadarki süre + hedefe kalan sürenin alt sınırı" ile belirlenir: hedef
        //   yönündeki durumlar önce açılır. Alt sınır gerçek kalan süreden büyük olmadığı sürece sonuç Dijkstra'nınkiyle
        //   aynı süreli (LowerBound). Konumu bilinmeyen durakta tahmin 0 olduğundan tahmin her bağlantıda tutarlı olmayabilir:
        //   bir duruma daha kısa yol bulunursa durum yeniden açılır (Dijkstra'da bu hiç olmaz).
        public static RouteResult? FindFastest(
            Graph graph,
            string from,
            string to,
            int transferPenaltyMin = 0,
            Func<Connection, bool>? allow = null,
            Func<Connection, int>? cost = null,
            IDepartures? departures = null,
            int startClock = 0,
            LowerBound? estimate = null)
        {
            if (!graph.HasStop(from) || !graph.HasStop(to))
                return null;
            if (from == to)
                return new RouteResult();

            var search = new Search(graph, transferPenaltyMin * 60, allow, cost, departures, startClock, estimate?.To(to));
            var endKey = search.Run(from, to);
            return endKey == null ? null : PathBuilder.Build(search.CameBy, search.StartKey, endKey.Value);
        }

        // Tek bir başlangıçtan BÜTÜN duraklara en kısa süre (bekleme ve aktarma cezası dahil).
        // FindFastest ile aynı algoritma; farkı, varışta durmayıp tüm grafı gezmesi.
        // Gezi planında kullanılır: "her yer başlangıca / varışa kaç dakika?" sorusunu tek seferde cevaplar.
        // Hesap saniyeyle yapılır, sonuç dakikaya yuvarlanır (RouteResult.EstimatedMinutes ile aynı).
        // Zaman: O(E log E), bellek: O(E)
        public static Dictionary<string, int> AllTimesFrom(Graph graph, string from, int transferPenaltyMin = 0,
                                                           IDepartures? departures = null, int startClock = 0)
        {
            if (!graph.HasStop(from))
                return new Dictionary<string, int>();

            var search = new Search(graph, transferPenaltyMin * 60, null, null, departures, startClock, null);
            search.Run(from, null);
            return search.FirstTime.ToDictionary(r => r.Key, r => Connection.Minutes(r.Value));
        }

        private static SearchState Key(string stop, string line, bool walked) => new(stop, line, walked);

        // Bir aramanın durumu. FindFastest ve AllTimesFrom aynı döngüyü kullanır.
        // remaining: hedefe kalan sürenin alt sınırı (A*); null = Dijkstra
        private sealed class Search(Graph graph, int penalty, Func<Connection, bool>? allow, Func<Connection, int>? cost,
                                    IDepartures? departures, int startClock, Func<string, int>? remaining)
        {
            // Eşitlik ölçüsünde bir aktarma, her yürüme saniyesinden ağır basar (yürüme saniye olarak eklenir)
            private const int TransferTie = 1_000_000;

            public SearchState StartKey { get; private set; }

            // Hangi duruma hangi bağlantıyla gelindi (rotayı geri kurmak için)
            public Dictionary<SearchState, (Connection Conn, SearchState PrevKey)> CameBy { get; } = new();

            // Durak → o durağa en kısa süre (hangi hatla gelinirse gelinsin; AllTimesFrom)
            public Dictionary<string, int> FirstTime { get; } = new();

            // Açılan durum sayısı (ölçüm için: A*'ın Dijkstra'dan kaç durum az açtığı)
            public int Expanded { get; private set; }

            // to == null: bütün grafı gez. Varışa ulaşan durumu döner (yoksa null)
            public SearchState? Run(string from, string? to)
            {
                StartKey = Key(from, "", false);   // başlangıçta henüz hiçbir hatta değiliz
                // Şimdiye kadar bulunan en kısa süre ve eşitlik ölçüsü (Tie: aktarma, yürüme)
                var bestTime = new Dictionary<SearchState, (int Time, int Tie)> { [StartKey] = (0, 0) };
                var expandedAt = new Dictionary<SearchState, (int Time, int Tie)>();   // durum hangi süreyle açıldı
                // Öncelik: Dijkstra'da süre, A*'da süre + kalan tahmini. Süre (Time) ve eşitlik ölçüsü ayrıca taşınır.
                var heap = new MinHeap<(string Stop, string Line, bool Walked, int Time, int Tie)>();
                heap.Push((from, "", false, 0, 0), remaining?.Invoke(from) ?? 0);
                // Durak → araçla (yürümeden) en erken varan durum: budama için
                var firstRide = new Dictionary<string, (int Time, string Line, SearchState Key)>();

                while (!heap.IsEmpty)
                {
                    var ((stop, line, walked, time, tie), _) = heap.Pop();   // henüz açılmamış en öncelikli durum
                    var key = Key(stop, line, walked);
                    if (Better(bestTime[key], (time, tie)) || expandedAt.TryGetValue(key, out var at) && !Better((time, tie), at))
                        continue;   // aynı durumun daha iyi kaydı var ya da bu kadar iyisiyle zaten açıldı, atla
                    expandedAt[key] = (time, tie);
                    Expanded++;

                    if (!FirstTime.TryGetValue(stop, out int known) || time < known)
                        FirstTime[stop] = time;
                    if (!walked)
                        firstRide.TryAdd(stop, (time, line, key));
                    if (stop == to)
                        return key;   // varışa ilk ulaşan durum en kısa olandır (A*'da da: tahmin kalan süreyi aşmaz)

                    bool hasFirst = firstRide.TryGetValue(stop, out var first) && first.Key != key;
                    var previous = CameBy.TryGetValue(key, out var came) ? came.Conn : null;   // bu durağa gelinen bağlantı
                    foreach (var c in graph.GetNeighbors(stop))
                    {
                        if (allow != null && !allow(c))
                            continue;   // bu bağlantı türü bu aramada kullanılmıyor

                        bool isWalk = c.Line == "";
                        if (isWalk && walked)
                            continue;   // art arda ikinci yürüme yok

                        // Budama (sonucu değiştirmez): bu durağa araçla daha önce varan yolcu buradan yürürse bizden
                        // erken varır; hattı farklıysa ileride en fazla bir aktarma cezası kadar geride kalabilir.
                        // Bir otobüs durağından 15 hat geçiyorsa 15 ayrı yürüme durumu oluşuyordu; çoğu bu kuralla açılmaz.
                        // (Araç bağlantılarında gerek yok: varılan durum aynı, bestTime zaten eler.)
                        if (isWalk && hasFirst && first.Time + (first.Line == line ? 0 : penalty) <= time)
                            continue;

                        if (Arrive(c, line, walked, previous, time) is not int newTime)
                            continue;   // bu saatten sonra seferi yok

                        // Aktarma = araçtan inip farklı hatta binmek. Yürüme hat sayılmaz:
                        // yürürken en son binilen hat akılda kalır (RouteResult.TransferCount ile aynı kural).
                        string nextLine = isWalk ? line : c.Line;
                        var nextKey = Key(c.To, nextLine, isWalk);
                        int nextTie = tie + (isWalk ? newTime - time : line != "" && c.Line != line ? TransferTie : 0);
                        if (!bestTime.TryGetValue(nextKey, out var old) || Better((newTime, nextTie), old))
                        {
                            bestTime[nextKey] = (newTime, nextTie);   // daha kısa (ya da eşit sürede daha az aktarmalı / yürümeli) yol
                            CameBy[nextKey] = (c, key);
                            heap.Push((c.To, nextLine, isWalk, newTime, nextTie), newTime + (remaining?.Invoke(c.To) ?? 0));
                        }
                    }
                }
                return null;   // varışa giden yol yok
            }

            // a, b'den iyi mi: süre kısa, eşitse az aktarma / az yürüme
            private static bool Better((int Time, int Tie) a, (int Time, int Tie) b) =>
                a.Time < b.Time || a.Time == b.Time && a.Tie < b.Tie;

            // Bağlantının sonuna varış süresi; o saatten sonra seferi yoksa null.
            // Araca biniş: ilk araç, yürüdükten sonraki araç, başka hattın aracı ya da aynı hatta ters yöne dönüş
            // (aynı hatta aynı yöne devam eden araçta kalır).
            // Sefer saatleri biliniyorsa süre binilen seferin kendi süresi (sabah / akşam farklı), yoksa ortalama süre.
            private int? Arrive(Connection c, string line, bool walked, Connection? previous, int time)
            {
                int t = time;
                int ride = 0;
                int clock = startClock + time;   // araca girilen an (binişte bekleme sonrası)
                if (c.Line != "")
                {
                    if (RouteResult.Boards(c, line, walked, previous))
                    {
                        if (departures != null)
                        {
                            var boarding = departures.Transfer(c, startClock + time, line, walked);
                            if (boarding.Kind == BoardingKind.NoService)
                                return null;
                            t += boarding.WalkSec + boarding.WaitSec;   // istasyon içi yürüme + bekleme
                            clock += boarding.WalkSec + boarding.WaitSec;
                            ride = boarding.RideSec;
                        }
                    }
                    else if (departures != null)
                        ride = departures.Ride(c, startClock + time);   // aynı araçta devam
                    if (line != "" && c.Line != line)
                        t += penalty;   // aktarma (tercih cezası)
                }
                // Süre o saatin trafiğiyle (yola çıkış saatinden sonraki saatlerde olağan trafik)
                return t + (cost?.Invoke(c) ?? departures?.Seconds(c, ride, clock) ?? c.SecondsFor(ride));
            }
        }
    }
}
