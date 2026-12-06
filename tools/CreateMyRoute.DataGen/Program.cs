// ============================================================
// Program.cs (DataGen) — durak / bağlantı CSV üretici (uygulamanın parçası değil, veri hazırlama aracı)
// Eski tools/gen.py'nin C# hâli ("tek dil" kuralı). Veri IstanbulLines.cs'te.
// Kullanım (depo kökünden):  dotnet run --project tools/CreateMyRoute.DataGen
//                           (çıktı klasörü verilmezse CreateMyRoute/Data'ya yazar)
// İçindekiler:
//   - Hatlardan bağlantı listesi kurma: "A|B:4|C" → A→B (varsayılan dk), B→C (4 dk)
//   - Kontroller: durak adında virgül olmamalı, her duraktan her durağa yol olmalı
//     (uygulamanın kendi Graph + Dijkstra.AllTimesFrom'u ile)
//   - duraklar.csv ve baglantilar.csv yazma (UTF-8, BOM'suz, satır sonu \n)
// ============================================================
using System.Text;
using CreateMyRoute.Algorithms;
using CreateMyRoute.DataGen;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

Console.OutputEncoding = Encoding.UTF8;
string outFolder = args.Length > 0 ? args[0] : DefaultDataFolder();

// Durakların ilk görüldükleri sıra korunur (CSV'de de bu sırayla yazılır)
var stops = new List<string>();
var seen = new HashSet<string>();
var edges = new List<Connection>();

void AddStop(string name)
{
    if (seen.Add(name))
        stops.Add(name);
}

foreach (var spec in IstanbulLines.Lines)
{
    string? prev = null;
    foreach (var part in spec.Stops.Split('|'))
    {
        // "Sirkeci:4" → durak Sirkeci, bir önceki duraktan 4 dk; ":dk" yoksa hattın varsayılan süresi
        int colon = part.IndexOf(':');
        string name = colon < 0 ? part : part[..colon];
        int minutes = colon < 0 ? spec.DefaultMinutes : int.Parse(part[(colon + 1)..]);

        AddStop(name);
        if (prev != null)
            edges.Add(new Connection { From = prev, To = name, Vehicle = spec.Vehicle, Line = spec.Line, DurationSec = minutes * 60 });
        prev = name;
    }
}

foreach (var s in IstanbulLines.Singles)
{
    AddStop(s.From);   // sadece yürüyerek ulaşılan duraklar (Nişantaşı, Cihangir...) burada eklenir
    AddStop(s.To);
    edges.Add(new Connection { From = s.From, To = s.To, Vehicle = s.Vehicle, Line = s.Line, DurationSec = s.Minutes * 60 });
}

// CSV virgülle ayrıldığı için durak adında virgül olamaz
var withComma = stops.Where(s => s.Contains(',')).ToList();
if (withComma.Count > 0)
    return Fail($"Durak adında virgül var: {string.Join(" | ", withComma)}");

// Bağlılık kontrolü: ilk duraktan bütün duraklara yol olmalı (graf iki yönlü, yani her duraktan her durağa)
var graph = new Graph();
foreach (var s in stops)
    graph.AddStop(s);
foreach (var e in edges)
    graph.AddConnection(e);

var reachable = Dijkstra.AllTimesFrom(graph, stops[0]);
var missing = stops.Where(s => !reachable.ContainsKey(s)).ToList();
if (missing.Count > 0)
    return Fail($"Bağlı olmayan duraklar: {string.Join(", ", missing)}");

Directory.CreateDirectory(outFolder);
var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);   // BOM'suz

var stopsCsv = new StringBuilder("Ad,Sehir\n");
foreach (var s in stops)
    stopsCsv.Append($"{s},İstanbul\n");
File.WriteAllText(Path.Combine(outFolder, "duraklar.csv"), stopsCsv.ToString(), utf8);

var edgesCsv = new StringBuilder("Kaynak,Hedef,Arac,Hat,SureDk\n");
foreach (var e in edges)
    edgesCsv.Append($"{e.From},{e.To},{e.Vehicle},{e.Line},{e.DurationSec / 60}\n");
File.WriteAllText(Path.Combine(outFolder, "baglantilar.csv"), edgesCsv.ToString(), utf8);

Console.WriteLine($"{stops.Count} durak, {edges.Count} bağlantı, hepsi bağlı → {Path.GetFullPath(outFolder)}");
return 0;

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}

// Depo kökü (CreateMyRoute.slnx'in olduğu klasör) / CreateMyRoute / Data
static string DefaultDataFolder()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir != null && !File.Exists(Path.Combine(dir.FullName, "CreateMyRoute.slnx")))
        dir = dir.Parent;
    return Path.Combine(dir?.FullName ?? throw new DirectoryNotFoundException("CreateMyRoute.slnx bulunamadı"), "CreateMyRoute", "Data");
}
