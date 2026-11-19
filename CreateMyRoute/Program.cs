using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorPages();

builder.Services.AddHttpClient("Gemini", c => c.Timeout = TimeSpan.FromMinutes(3));
builder.Services.AddDistributedMemoryCache(); // Session için gerekli
builder.Services.AddSession();

// Graf uygulama açılırken bir kez yüklenir, tüm istekler aynı grafı kullanır
builder.Services.AddSingleton(sp =>
{
    var env = sp.GetRequiredService<IWebHostEnvironment>();
    return CsvLoader.LoadGraph(Path.Combine(env.ContentRootPath, "Data"));
});

// Durak adı otomatik tamamlama için Trie, graftaki duraklardan bir kez kurulur
builder.Services.AddSingleton(sp =>
{
    var trie = new Trie();
    foreach (var stop in sp.GetRequiredService<Graph>().Stops)
        trie.Insert(stop);
    return trie;
});

// Durak adlarının sıralı listesi (quick sort + binary search) ve rota planlayıcı
builder.Services.AddSingleton<StopIndex>();
builder.Services.AddSingleton<RoutePlanner>();

// Favori rotalar Data/favoriler.json dosyasında saklanır
builder.Services.AddSingleton(sp =>
{
    var env = sp.GetRequiredService<IWebHostEnvironment>();
    return new FavoriteStore(Path.Combine(env.ContentRootPath, "Data", "favoriler.json"));
});

var app = builder.Build();

// Geçici kontrol: graf doğru yüklendi mi?
var graph = app.Services.GetRequiredService<Graph>();
Console.WriteLine($"Graf yüklendi: {graph.StopCount} durak, {graph.ConnectionCount} bağlantı");

// Geçici test: Queue ve Stack doğru çalışıyor mu?
var testQueue = new MyQueue<string>();
testQueue.Enqueue("A");
testQueue.Enqueue("B");
testQueue.Enqueue("C");
Console.WriteLine($"Queue: {testQueue.Dequeue()} {testQueue.Dequeue()} {testQueue.Dequeue()}");

var testStack = new MyStack<string>();
testStack.Push("A");
testStack.Push("B");
testStack.Push("C");
Console.WriteLine($"Stack: {testStack.Pop()} {testStack.Pop()} {testStack.Pop()}");

// Geçici test: BFS
var bfsRoute = Bfs.FindFewestStops(graph, "Kadıköy", "Taksim");
Console.WriteLine(bfsRoute == null ? "BFS: rota yok" : $"BFS: {bfsRoute}");

var bfsLong = Bfs.FindFewestStops(graph, "Halkalı", "Sabiha Gökçen Havalimanı");
Console.WriteLine(bfsLong == null ? "BFS: rota yok" : $"BFS: {bfsLong}");

// Geçici test: MinHeap en küçüğü önce vermeli
var testHeap = new MinHeap<string>();
testHeap.Push("beş", 5);
testHeap.Push("bir", 1);
testHeap.Push("üç", 3);
Console.WriteLine($"MinHeap: {testHeap.Pop().Item} {testHeap.Pop().Item} {testHeap.Pop().Item}");

// Geçici test: Dijkstra (BFS ile aynı yolculuklar, karşılaştırma için)
var fastRoute = Dijkstra.FindFastest(graph, "Kadıköy", "Taksim");
Console.WriteLine(fastRoute == null ? "Dijkstra: rota yok" : $"Dijkstra: {fastRoute}");

var fastLong = Dijkstra.FindFastest(graph, "Halkalı", "Sabiha Gökçen Havalimanı");
Console.WriteLine(fastLong == null ? "Dijkstra: rota yok" : $"Dijkstra: {fastLong}");

// Geçici test: Trie otomatik tamamlama
var trie = app.Services.GetRequiredService<Trie>();
Console.WriteLine($"Trie: {trie.NameCount} ad yüklendi");
foreach (var prefix in new[] { "kad", "USK", "havalim", "sul", "xyz" })
    Console.WriteLine($"Trie '{prefix}': {string.Join(", ", trie.StartsWith(prefix))}");
Console.WriteLine($"Trie Contains('Taksim'): {trie.Contains("Taksim")}, Contains('Taks'): {trie.Contains("Taks")}");

// Geçici test: sıralama algoritmaları
var numbers = new List<int> { 5, 3, 8, 1, 9, 2, 7 };
Console.WriteLine($"MergeSort: {string.Join(" ", Sorting.MergeSort(numbers, (a, b) => a.CompareTo(b)))}");
var quickNumbers = new List<int>(numbers);
Sorting.QuickSort(quickNumbers, (a, b) => a.CompareTo(b));
Console.WriteLine($"QuickSort: {string.Join(" ", quickNumbers)}");

// Geçici test: StopIndex (quick sort ile sıralı liste + binary search)
var stopIndex = app.Services.GetRequiredService<StopIndex>();
Console.WriteLine($"Sıralı ilk 5 durak: {string.Join(", ", stopIndex.Names.Take(5))}");
Console.WriteLine($"Resolve: kadikoy → {stopIndex.Resolve("kadikoy")}, ÜSKÜDAR → {stopIndex.Resolve("ÜSKÜDAR")}, yok → {stopIndex.Resolve("yok") ?? "(bulunamadı)"}");

// Geçici test: 7 ölçüte göre sıralanmış rota önerileri
var planner = app.Services.GetRequiredService<RoutePlanner>();
foreach (var (criterion, label) in RouteCriteria.All)
{
    var routes = planner.Plan("Kadıköy", "Taksim", criterion);
    Console.WriteLine($"[{label}] 1. {routes[0].Summary}");
}
Console.WriteLine("Kadıköy → Taksim için bulunan tüm rotalar (süreye göre):");
foreach (var r in planner.Plan("Kadıköy", "Taksim", RouteCriterion.Fastest))
    Console.WriteLine($"   {r.Summary}");

// Geçici test: geri al / yinele (iki yığın)
var history = new SearchHistory();
history.Visit(new RouteQuery("Kadıköy", "Taksim", RouteCriterion.Fastest));
history.Visit(new RouteQuery("Üsküdar", "Levent", RouteCriterion.FewestTransfers));
history.Visit(new RouteQuery("Bakırköy", "Sultanahmet", RouteCriterion.MostRail));
Console.WriteLine($"Geçmiş, şu an: {history.Current}");
Console.WriteLine($"Geri al: {history.Undo()}");
Console.WriteLine($"Geri al: {history.Undo()}");
Console.WriteLine($"Geri al (boş): {history.Undo()?.ToString() ?? "(geri alınacak yok)"}");
Console.WriteLine($"Yinele: {history.Redo()}");

var restored = SearchHistory.FromJson(history.ToJson());
Console.WriteLine($"JSON'dan geri yüklendi, şu an: {restored.Current}, geri alınabilir: {restored.CanUndo}, yinelenebilir: {restored.CanRedo}");

history.Visit(new RouteQuery("Kartal", "Taksim", RouteCriterion.Fastest));
Console.WriteLine($"Yeni arama yapıldı, yinelenebilir: {history.CanRedo}");

// Geçici test: favorileri JSON dosyasına yaz / oku (asıl dosyayı kirletmemek için geçici bir dosyada)
string testFile = Path.Combine(Path.GetTempPath(), "createmyroute-favori-test.json");
File.Delete(testFile);
var testStore = new FavoriteStore(testFile);
var favQuery = new RouteQuery("Kadıköy", "Taksim", RouteCriterion.Fastest);
testStore.Add(SavedRoute.From(favQuery, planner.Plan(favQuery.From, favQuery.To, favQuery.Criterion)[0]));
testStore.Add(SavedRoute.From(new RouteQuery("Üsküdar", "Levent", RouteCriterion.Fastest),
    planner.Plan("Üsküdar", "Levent", RouteCriterion.Fastest)[0]));
Console.WriteLine($"Favoriler kaydedildi: {testStore.GetAll().Count} rota");
testStore.Remove(0);
var favs = testStore.GetAll();
Console.WriteLine($"Biri silindi, kalan: {favs.Count} → {favs[0].Query}, ~{favs[0].EstimatedMinutes} dk, {favs[0].Steps.Count} adım");
Console.WriteLine("JSON dosyasının başı:");
Console.WriteLine(string.Join(Environment.NewLine, File.ReadLines(testFile).Take(12)));
File.Delete(testFile);

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseRouting();

app.UseSession();

app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

app.Run();
