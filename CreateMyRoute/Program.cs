// ============================================================
// Program.cs — uygulamanın başlangıcı
// İçindekiler:
//   - Servislerin kaydı: graf, Trie, StopIndex, planlayıcılar, favoriler, gezi yerleri, semtler
//   - Canlı veri servisleri: Metro İstanbul, Şehir Hatları, İETT, İBB trafik, yapay zekâ
//   - Açılışta grafın yüklenmesi, İETT duyurularının arka planda okunması ve web uygulamasının ayarları
// ============================================================
// bu uygulamada iki sıralama algoritması =>merge sort-quick sort
// arama algoritması => binary search var
//BFS - dijkstra var
//Trie de var


//kodu çalıştırınca çalışan ilk sayfa
using CreateMyRoute.DataStructures;
using CreateMyRoute.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorPages();

builder.Services.AddDistributedMemoryCache(); // Session için gerekli (arama geçmişi orada tutulur)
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
    foreach (var place in sp.GetRequiredService<PlaceStore>().All)
        trie.Insert(place.Name);       // gezi yerleri: "Ayasofya"
    foreach (var (name, _) in sp.GetRequiredService<AreaStore>().All)
        trie.Insert(name);             // bölgeler: "Talatpaşa"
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

// Gezilecek yerler (Data/yerler.csv) ve gezi planlayıcı
builder.Services.AddSingleton(sp =>
{
    var env = sp.GetRequiredService<IWebHostEnvironment>();
    return new PlaceStore(Path.Combine(env.ContentRootPath, "Data", "yerler.csv"));
});

// İlçe / semt / mahalle adları → en yakın durak (Data/semtler.csv)
builder.Services.AddSingleton(sp =>
{
    var env = sp.GetRequiredService<IWebHostEnvironment>();
    return new AreaStore(Path.Combine(env.ContentRootPath, "Data", "semtler.csv"));
});

builder.Services.AddSingleton<TourPlanner>();

// Metro İstanbul'un resmî sefer durumu (kapalı hatlar rotalarda kullanılmaz); site yavaşsa en fazla 5 sn beklenir
builder.Services.AddHttpClient(MetroStatusService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(5);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("CreateMyRoute/1.0");
});
builder.Services.AddSingleton<MetroStatusService>();

// Şehir Hatları'nın bugünkü duyuruları (iptal edilen vapur hatları, saatli iptalde o saatler arasında, rotalarda kullanılmaz).
// Önce liste, sonra duyurular okunduğu için (iki adım) süre metrodan uzun: 10 sn
builder.Services.AddHttpClient(FerryStatusService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(10);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("CreateMyRoute/1.0");
});
builder.Services.AddSingleton<FerryStatusService>();

// İETT'nin bugünkü duyuruları (otobüs / metrobüs: çalışmayan hat, kapalı hat parçası, uğranmayan durak).
// Liste + duyuru sayfaları okunduğu için 10 sn
builder.Services.AddHttpClient(IettStatusService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(10);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("CreateMyRoute/1.0");
});
builder.Services.AddSingleton<IettStatusService>();

// İBB'nin canlı trafik indeksi (otobüs, minibüs, dolmuş süreleri trafiğe göre uzar)
builder.Services.AddHttpClient(TrafficService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(5);
    c.DefaultRequestHeaders.Accept.ParseAdd("application/json");   // istenmezse servis XML döndürüyor
});
builder.Services.AddSingleton<TrafficService>();

// Listede olmayan yer adı için en yakın durağı AI'a sorar (key yoksa devre dışı)
builder.Services.AddHttpClient(AiStopMatcher.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddSingleton<AiStopMatcher>();

var app = builder.Build();

// Graf açılışta yüklensin: CSV'de hata varsa uygulama ilk istekte değil, hemen başlarken hata versin
var graph = app.Services.GetRequiredService<Graph>();
Console.WriteLine($"Graf yüklendi: {graph.StopCount} durak, {graph.ConnectionCount} bağlantı");
Console.WriteLine(app.Services.GetRequiredService<AiStopMatcher>().IsEnabled
    ? "Yapay zekâ ile durak eşleştirme açık"
    : "Yapay zekâ kapalı (User Secrets'ta Gemini:ApiKey1 yok), sadece kendi listemiz kullanılıyor");

// İETT'nin bütün duyuruları (300+) ilk seferde okunur; ilk arama beklemesin diye site açılırken arka planda başlatılır
_ = app.Services.GetRequiredService<IettStatusService>().GetAsync();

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
