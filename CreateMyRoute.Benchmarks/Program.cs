// ============================================================
// Program.cs (Benchmarks) — performans ölçümleri
// Çalıştırma: dotnet run -c Release --project CreateMyRoute.Benchmarks
// Her ölçüm önce ısınma için çalıştırılır, kısa işlemler en az 50 ms sürene kadar tekrarlanır,
// her ölçümden önce bellek temizlenir (GC) ve 7 ölçümün ortancası (medyan) alınır.
// Kod baştan en iyi haliyle derlenir (TieredCompilation kapalı), ölçüm sırasında yeniden derleme olmaz.
// İçindekiler:
//   - Sıralama: merge sort, quick sort (n = 1.000 … 1.000.000), beklenen büyüme n log n
//   - Binary search: arama başına süre, beklenen büyüme log n
//   - MyStack, MyQueue, MinHeap: işlem başına süre (O(1) / O(log n))
//   - Trie: önek arama (gerçek durak adları)
//   - Gerçek İstanbul grafı: BFS, 0-1 BFS, Dijkstra, RoutePlanner, kapanış ve trafik kopyaları
//   - Dijkstra büyüme: büyüyen yapay graflarda, beklenen büyüme E log E
//   - Measure, Median, Row: ölçüm yardımcıları
// ============================================================
using System.Diagnostics;
using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;

Console.OutputEncoding = System.Text.Encoding.UTF8;
var random = new Random(1);
int[] sizes = { 1_000, 10_000, 100_000, 1_000_000 };

Console.WriteLine($"Makine: {Environment.ProcessorCount} çekirdek, .NET {Environment.Version}, {(Debugger.IsAttached ? "hata ayıklayıcı AÇIK (sonuçlar yavaş)" : "Release")}");
Console.WriteLine();

// ---------------- Sıralama: n log n
Console.WriteLine("## Sıralama (rastgele tamsayılar)");
Console.WriteLine();
Console.WriteLine("| n | Merge sort | Quick sort | Ölçülen büyüme (merge / quick) | Beklenen büyüme (n log n) |");
Console.WriteLine("|---|---|---|---|---|");
double prevMerge = 0, prevQuick = 0;
for (int i = 0; i < sizes.Length; i++)
{
    int n = sizes[i];
    var data = Enumerable.Range(0, n).Select(_ => random.Next()).ToList();
    double merge = Measure(() => Sorting.MergeSort(data, (a, b) => a.CompareTo(b)));
    double quick = Measure(() => Sorting.QuickSort(new List<int>(data), (a, b) => a.CompareTo(b)));
    string growth = i == 0 ? "-" : $"×{merge / prevMerge:F1} / ×{quick / prevQuick:F1}";
    string expected = i == 0 ? "-" : $"×{NLogN(n) / NLogN(sizes[i - 1]):F1}";
    Console.WriteLine($"| {n:N0} | {Ms(merge)} | {Ms(quick)} | {growth} | {expected} |");
    prevMerge = merge;
    prevQuick = quick;
}
Console.WriteLine();
Console.WriteLine("Quick sort ölçümüne listenin kopyalanması (O(n)) da dahil; merge sort zaten yeni liste döndürür.");
Console.WriteLine();

// ---------------- Binary search: log n
Console.WriteLine("## Binary search (100.000 arama, arama başına)");
Console.WriteLine();
Console.WriteLine("| n | Arama başına | Karşılaştırma sayısı (log₂ n) |");
Console.WriteLine("|---|---|---|");
foreach (int n in sizes)
{
    var sorted = Enumerable.Range(0, n).Select(x => x * 2).ToList();
    var keys = Enumerable.Range(0, 100_000).Select(_ => random.Next(2 * n)).ToArray();
    double total = Measure(() =>
    {
        foreach (int k in keys)
            Searching.BinarySearch(sorted, k, (item, key) => item.CompareTo(key));
    });
    Console.WriteLine($"| {n:N0} | {Ns(total / keys.Length)} | ~{Math.Ceiling(Math.Log2(n))} |");
}
Console.WriteLine();

// ---------------- Yığın, kuyruk, öncelik kuyruğu: işlem başına
Console.WriteLine("## MyStack, MyQueue, MinHeap (n eleman ekle + hepsini çıkar, işlem başına)");
Console.WriteLine();
Console.WriteLine("| n | MyStack Push+Pop | MyQueue Enqueue+Dequeue | MinHeap Push+Pop |");
Console.WriteLine("|---|---|---|---|");
foreach (int n in sizes)
{
    var priorities = Enumerable.Range(0, n).Select(_ => random.Next()).ToArray();
    double stack = Measure(() =>
    {
        var s = new MyStack<int>();
        for (int i = 0; i < n; i++) s.Push(i);
        while (!s.IsEmpty) s.Pop();
    });
    double queue = Measure(() =>
    {
        var q = new MyQueue<int>();
        for (int i = 0; i < n; i++) q.Enqueue(i);
        while (!q.IsEmpty) q.Dequeue();
    });
    double heap = Measure(() =>
    {
        var h = new MinHeap<int>();
        for (int i = 0; i < n; i++) h.Push(i, priorities[i]);
        while (!h.IsEmpty) h.Pop();
    });
    Console.WriteLine($"| {n:N0} | {Ns(stack / n)} | {Ns(queue / n)} | {Ns(heap / n)} |");
}
Console.WriteLine();

// ---------------- Gerçek veri
// Uygulamanın açılışta kurduğu son graf (İETT, İBB, ORS verisiyle; App_Data/graf). Yoksa önce uygulama bir kez çalıştırılmalı.
string snapshot = FindSnapshotFolder();
if (!File.Exists(Path.Combine(snapshot, "baglantilar.tsv")))
{
    Console.WriteLine($"Gerçek graf bulunamadı ({snapshot}): önce uygulamayı bir kez çalıştırıp bir arama yapın.");
    return;
}
var graph = CsvLoader.LoadSnapshot(snapshot);
var stops = graph.Stops.OrderBy(s => s, StringComparer.Ordinal).ToList();
var trips = Enumerable.Range(0, 100).Select(_ => (From: stops[random.Next(stops.Count)], To: stops[random.Next(stops.Count)])).ToArray();

var trie = new Trie();
foreach (var s in stops)
    trie.Insert(s);
string[] prefixes = { "k", "ka", "kad", "be", "us", "m", "sultan", "levent" };
double trieTotal = Measure(() =>
{
    for (int r = 0; r < 1000; r++)
        foreach (var p in prefixes)
            trie.StartsWith(p, 8);
});

// Dijkstra / 0-1 BFS durumları: (durak, gelinen hat, yürüyerek mi) — her bağlantının vardığı durum bir kez; geçiş = durumun durağından çıkan bağlantılar
var states = graph.Stops.SelectMany(graph.GetNeighbors).Select(c => (c.To, c.Line, c.Line == "")).Distinct().ToList();
long transitions = states.Sum(s => (long)graph.GetNeighbors(s.To).Count);
Console.WriteLine($"## Gerçek İstanbul grafı ({graph.StopCount:N0} durak, {graph.ConnectionCount:N0} bağlantı; en fazla {states.Count:N0} durum, {transitions:N0} geçiş; rastgele yolculuk ortalaması)");
Console.WriteLine();
Console.WriteLine("| İşlem | Ortalama süre |");
Console.WriteLine("|---|---|");
Row("Trie önek arama (`StartsWith`, 8 öneri)", trieTotal / (1000 * prefixes.Length));
Row("BFS en az durak (`FindFewestStops`)", Measure(() => { foreach (var t in trips) Bfs.FindFewestStops(graph, t.From, t.To); }) / trips.Length);
Row("0-1 BFS en az aktarma (`FindFewestTransfers`)", Measure(() => { foreach (var t in trips) Bfs.FindFewestTransfers(graph, t.From, t.To); }) / trips.Length);
Row("Dijkstra en hızlı (`FindFastest`)", Measure(() => { foreach (var t in trips) Dijkstra.FindFastest(graph, t.From, t.To); }) / trips.Length);
Row("Dijkstra bütün duraklara (`AllTimesFrom`)", Measure(() => { foreach (var t in trips.Take(20)) Dijkstra.AllTimesFrom(graph, t.From); }) / 20);
var planner = new RoutePlanner(graph);
Row("Bütün rota kartları (`RoutePlanner.Plan`, alternatifler dahil)", Measure(() => { foreach (var t in trips.Take(10)) planner.Plan(t.From, t.To, RouteCriterion.Fastest); }, repeat: 3) / 10);
Row("Graf kopyası (`Clone`)", Measure(() => { for (int i = 0; i < 20; i++) graph.Clone(); }) / 20);
Row("Kapanış uygulama (`WithClosures`: M2 + 1 istasyon)", Measure(() => { for (int i = 0; i < 20; i++) graph.WithClosures(new[] { "M2" }, new[] { "Taksim" }); }) / 20);
Row("Trafik uygulama (`WithTraffic`, ×1,4)", Measure(() => { for (int i = 0; i < 20; i++) graph.WithTraffic(1.4); }) / 20);
Console.WriteLine();

// ---------------- Dijkstra büyüme: yapay graflar
// Izgara şeklinde graf: her satır bir metro hattı, her sütun bir otobüs hattı (aktarmalar gerçekçi olsun)
Console.WriteLine("## Dijkstra büyüme (ızgara graf, köşeden bütün duraklara `AllTimesFrom`)");
Console.WriteLine();
Console.WriteLine("| Durak (V) | Bağlantı (E) | Süre | Ölçülen büyüme | Beklenen büyüme (E log E) |");
Console.WriteLine("|---|---|---|---|---|");
int[] sides = { 25, 50, 100, 200 };
double prevDijkstra = 0;
int prevEdges = 0;
foreach (int side in sides)
{
    var grid = Grid(side, random);
    double time = Measure(() => Dijkstra.AllTimesFrom(grid, "0,0"), repeat: 5);
    int e = grid.ConnectionCount;
    string growth = prevDijkstra == 0 ? "-" : $"×{time / prevDijkstra:F1}";
    string expected = prevEdges == 0 ? "-" : $"×{NLogN(e) / NLogN(prevEdges):F1}";
    Console.WriteLine($"| {grid.StopCount:N0} | {e:N0} | {Ms(time)} | {growth} | {expected} |");
    prevDijkstra = time;
    prevEdges = e;
}

// ================= Yardımcılar =================

// Bir çağrının ortanca süresi (ms). Kısa işlemler tek ölçüm en az 50 ms sürene kadar art arda çalıştırılır
// (çok kısa süreler saat çözünürlüğüne ve gürültüye takılır). Her ölçümden önce bellek temizlenir (GC).
static double Measure(Action action, int repeat = 7)
{
    action();   // ısınma
    int calls = 1;
    var probe = Stopwatch.StartNew();
    action();
    double once = Math.Max(probe.Elapsed.TotalMilliseconds, 0.001);
    if (once < 50)
        calls = (int)Math.Ceiling(50 / once);

    var times = new List<double>();
    for (int i = 0; i < repeat; i++)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        var sw = Stopwatch.StartNew();
        for (int c = 0; c < calls; c++)
            action();
        times.Add(sw.Elapsed.TotalMilliseconds / calls);
    }
    return Median(times);
}

static double Median(List<double> values)
{
    values.Sort();
    return values[values.Count / 2];
}

static double NLogN(int n) => n * Math.Log2(n);

static string Ms(double ms) => ms >= 1 ? $"{ms:N1} ms" : $"{ms * 1000:N0} µs";

static string Ns(double ms) => $"{ms * 1_000_000:N0} ns";

static void Row(string name, double ms) => Console.WriteLine($"| {name} | {Ms(ms)} |");

static Graph Grid(int side, Random random)
{
    var g = new Graph();
    for (int r = 0; r < side; r++)
        for (int c = 0; c < side; c++)
            g.AddStop($"{r},{c}");
    for (int r = 0; r < side; r++)
        for (int c = 0; c < side; c++)
        {
            if (c + 1 < side)
                g.AddConnection(new Connection { From = $"{r},{c}", To = $"{r},{c + 1}", Vehicle = "Metro", Line = $"M{r}", DurationSec = random.Next(1, 5) * 60 });
            if (r + 1 < side)
                g.AddConnection(new Connection { From = $"{r},{c}", To = $"{r + 1},{c}", Vehicle = "Otobüs", Line = $"O{c}", DurationSec = random.Next(2, 8) * 60 });
        }
    return g;
}

static string FindSnapshotFolder()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir != null && !File.Exists(Path.Combine(dir.FullName, "CreateMyRoute.slnx")))
        dir = dir.Parent;
    return Path.Combine(dir?.FullName ?? throw new DirectoryNotFoundException("CreateMyRoute.slnx bulunamadı"), "CreateMyRoute", "App_Data", "graf");
}
