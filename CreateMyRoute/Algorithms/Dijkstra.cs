// ============================================================
// Dijkstra.cs — en kısa süreli rota (MinHeap kullanır)
// İçindekiler:
//   - FindFastest: iki durak arası en hızlı rota; durakta bekleme (sefer saatleri), aktarma cezası, allow, cost ayarlanabilir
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
        // Zaman: O(E log E) (her binişte bir ikili arama, O(log s), s: o duraktan geçen sefer sayısı), bellek: O(E)
        //
        // transferPenaltyMin: aktarma başına eklenen tercih cezası (0 = gerçek süre). Ekrandaki süreye eklenmez; sadece
        // "az aktarmalı" rotaları bulmak için (RoutePlanner).
        // allow: hangi bağlantılar kullanılabilir (null = hepsi), örn. "sadece raylı sistem"
        // cost:  bir bağlantının algoritmaya göre maliyeti, saniye (null = süresi), örn. vapuru cazip göstermek için
        public static RouteResult? FindFastest(
            Graph graph,
            string from,
            string to,
            int transferPenaltyMin = 0,
            Func<Connection, bool>? allow = null,
            Func<Connection, int>? cost = null,
            IDepartures? departures = null,
            int startClock = 0)
        {
            if (!graph.HasStop(from) || !graph.HasStop(to))
                return null;
            if (from == to)
                return new RouteResult();

            var search = new Search(graph, transferPenaltyMin * 60, allow, cost, departures, startClock);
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

            var search = new Search(graph, transferPenaltyMin * 60, null, null, departures, startClock);
            search.Run(from, null);
            return search.FirstTime.ToDictionary(r => r.Key, r => Connection.Minutes(r.Value));
        }

        private static SearchState Key(string stop, string line, bool walked) => new(stop, line, walked);

        // Bir aramanın durumu. FindFastest ve AllTimesFrom aynı döngüyü kullanır.
        private sealed class Search(Graph graph, int penalty, Func<Connection, bool>? allow, Func<Connection, int>? cost,
                                    IDepartures? departures, int startClock)
        {
            public SearchState StartKey { get; private set; }

            // Hangi duruma hangi bağlantıyla gelindi (rotayı geri kurmak için)
            public Dictionary<SearchState, (Connection Conn, SearchState PrevKey)> CameBy { get; } = new();

            // Durak → o durağa ilk kesinleşen süre (hangi hatla gelinirse gelinsin; o durağın en kısası)
            public Dictionary<string, int> FirstTime { get; } = new();

            // to == null: bütün grafı gez. Varışa ulaşan durumu döner (yoksa null)
            public SearchState? Run(string from, string? to)
            {
                StartKey = Key(from, "", false);   // başlangıçta henüz hiçbir hatta değiliz
                var bestTime = new Dictionary<SearchState, int> { [StartKey] = 0 };   // şimdiye kadar bulunan en kısa süre
                var done = new HashSet<SearchState>();                                  // süresi kesinleşen durumlar
                var heap = new MinHeap<(string Stop, string Line, bool Walked)>();
                heap.Push((from, "", false), 0);
                // Durak → araçla (yürümeden) en erken varan durum: budama için
                var firstRide = new Dictionary<string, (int Time, string Line, SearchState Key)>();

                while (!heap.IsEmpty)
                {
                    var ((stop, line, walked), time) = heap.Pop();   // henüz kesinleşmemiş en yakın durum
                    var key = Key(stop, line, walked);
                    if (!done.Add(key))
                        continue;   // aynı durumun daha eski (daha uzun) kaydı, atla

                    FirstTime.TryAdd(stop, time);
                    if (!walked)
                        firstRide.TryAdd(stop, (time, line, key));
                    if (stop == to)
                        return key;   // varışa ilk ulaşan durum en kısa olandır

                    bool hasFirst = firstRide.TryGetValue(stop, out var first) && first.Key != key;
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

                        if (Arrive(c, line, walked, time) is not int newTime)
                            continue;   // bu saatten sonra seferi yok

                        // Aktarma = araçtan inip farklı hatta binmek. Yürüme hat sayılmaz:
                        // yürürken en son binilen hat akılda kalır (RouteResult.TransferCount ile aynı kural).
                        string nextLine = isWalk ? line : c.Line;
                        var nextKey = Key(c.To, nextLine, isWalk);
                        if (!bestTime.TryGetValue(nextKey, out int oldTime) || newTime < oldTime)
                        {
                            bestTime[nextKey] = newTime;   // daha kısa bir yol bulundu
                            CameBy[nextKey] = (c, key);
                            heap.Push((c.To, nextLine, isWalk), newTime);
                        }
                    }
                }
                return null;   // varışa giden yol yok
            }

            // Bağlantının sonuna varış süresi; o saatten sonra seferi yoksa null.
            // Araca biniş: ilk araç, yürüdükten sonraki araç ya da başka hattın aracı (aynı hatta devam eden araçta kalır).
            private int? Arrive(Connection c, string line, bool walked, int time)
            {
                int t = time;
                if (c.Line != "")
                {
                    if (RouteResult.Boards(c, line, walked) && departures != null)
                    {
                        var boarding = departures.Board(c, startClock + time);
                        if (boarding.Kind == BoardingKind.NoService)
                            return null;
                        t += boarding.WaitSec;
                    }
                    if (line != "" && c.Line != line)
                        t += penalty;   // aktarma (tercih cezası)
                }
                return t + (cost?.Invoke(c) ?? c.DurationSec);
            }
        }
    }
}
