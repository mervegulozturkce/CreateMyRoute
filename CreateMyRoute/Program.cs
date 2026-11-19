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

// Graf açılışta yüklensin: CSV'de hata varsa uygulama ilk istekte değil, hemen başlarken hata versin
var graph = app.Services.GetRequiredService<Graph>();
Console.WriteLine($"Graf yüklendi: {graph.StopCount} durak, {graph.ConnectionCount} bağlantı");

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
