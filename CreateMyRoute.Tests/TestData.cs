// ============================================================
// TestData.cs — testlerin ortak yardımcıları
// İçindekiler:
//   - Folder: projenin gerçek Data klasörü (duraklar.csv, baglantilar.csv...)
//   - RealGraph / RealStops: gerçek İstanbul grafı ve durak dizini (bir kez yüklenir)
//   - Fares: projedeki İBB tarife PDF'lerinden (Data/tarife) okunan ücret tabloları (bir kez okunur)
//   - SmallGraph: elle kurulmuş, sonucu kâğıt üzerinde bilinen küçük graf
//   - TransferGraph: en hızlı rotanın aktarmalı, en az aktarmalı rotanın yavaş olduğu graf
//   - AssertValidRoute: bir rotanın kopuksuz ve graftaki bağlantılardan oluştuğunu kontrol eder
// ============================================================
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public static class TestData
    {
        private static readonly Lazy<Graph> _realGraph = new(() => CsvLoader.LoadGraph(Folder));
        private static readonly Lazy<StopIndex> _realStops = new(() =>
            new StopIndex(RealGraph, new PlaceStore(Path.Combine(Folder, "yerler.csv")), new AreaStore(Path.Combine(Folder, "semtler.csv"))));

        private static readonly Lazy<FareTables> _fares = new(() =>
        {
            string Text(string file) => TariffParser.Text(File.ReadAllBytes(Path.Combine(Folder, "tarife", file + ".pdf")));
            return new FareTables(TariffParser.Taxi(Text("taksi"))!, TariffParser.Card(Text("istanbulkart"))!,
                TariffParser.Minibus(Text("minibus"))!, TariffParser.Dolmus(Text("dolmus"))!);
        });

        // Test programı bin klasöründen çalışır; çözüm dosyasını (CreateMyRoute.slnx) bulana kadar yukarı çıkılır
        public static string Folder
        {
            get
            {
                var dir = new DirectoryInfo(AppContext.BaseDirectory);
                while (dir != null && !File.Exists(Path.Combine(dir.FullName, "CreateMyRoute.slnx")))
                    dir = dir.Parent;
                return Path.Combine(dir?.FullName ?? throw new DirectoryNotFoundException("CreateMyRoute.slnx bulunamadı"),
                    "CreateMyRoute", "Data");
            }
        }

        public static Graph RealGraph => _realGraph.Value;
        public static StopIndex RealStops => _realStops.Value;
        public static FareTables Fares => _fares.Value;

        // A ─M1(2)─ B ─M1(2)─ C ─M1(2)─ D      metro: 3 durak, 6 dk
        // A ─X(5)── E ─X(5)── D                otobüs: 2 durak, 10 dk
        // Beklenen: en hızlı A→D metro (6 dk), en az duraklı otobüs (2 durak)
        public static Graph SmallGraph()
        {
            var g = new Graph();
            foreach (var s in new[] { "A", "B", "C", "D", "E" })
                g.AddStop(s);
            Add(g, "A", "B", "Metro", "M1", 2);
            Add(g, "B", "C", "Metro", "M1", 2);
            Add(g, "C", "D", "Metro", "M1", 2);
            Add(g, "A", "E", "Otobüs", "X", 5);
            Add(g, "E", "D", "Otobüs", "X", 5);
            return g;
        }

        // S ─L1(1)─ X ─L2(1)─ T     2 dk + 1 aktarma (5 dk) = 7 dk
        // S ─L3(4)─ Y ─L3(4)─ T     8 dk, aktarmasız
        // Beklenen: en hızlı L1+L2 (aktarmalı), en az aktarmalı L3
        public static Graph TransferGraph()
        {
            var g = new Graph();
            foreach (var s in new[] { "S", "X", "Y", "T" })
                g.AddStop(s);
            Add(g, "S", "X", "Metro", "L1", 1);
            Add(g, "X", "T", "Metro", "L2", 1);
            Add(g, "S", "Y", "Metro", "L3", 4);
            Add(g, "Y", "T", "Metro", "L3", 4);
            return g;
        }

        public static void Add(Graph g, string from, string to, string vehicle, string line, int minutes) =>
            g.AddConnection(new Connection { From = from, To = to, Vehicle = vehicle, Line = line, DurationSec = minutes * 60 });

        // Rota from'da başlamalı, to'da bitmeli, her adım bir öncekinin bittiği yerden başlamalı
        // ve graftaki gerçek bir bağlantı olmalı
        public static void AssertValidRoute(RouteResult route, string from, string to, Graph graph)
        {
            Assert.NotEmpty(route.Steps);
            Assert.Equal(from, route.Steps[0].From);
            Assert.Equal(to, route.Steps[^1].To);
            for (int i = 0; i < route.Steps.Count; i++)
            {
                var step = route.Steps[i];
                if (i > 0)
                    Assert.Equal(route.Steps[i - 1].To, step.From);
                Assert.Contains(graph.GetNeighbors(step.From),
                    c => c.To == step.To && c.Line == step.Line && c.DurationSec == step.DurationSec);
            }
        }
    }
}
