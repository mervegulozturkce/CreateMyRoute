// ============================================================
// CsvLoader.cs — duraklar.csv ve baglantilar.csv'yi okuyup grafı kurar
// İçindekiler:
//   - LoadGraph: başlangıç grafı (Data klasöründeki CSV'ler)
//   - SaveSnapshot / LoadSnapshot: açılışta kurulan son grafın kopyası (App_Data/graf; benchmark için)
// ============================================================
// csv'yi okur grafı kurar, csv tablo = virgülle ayrılmış tablo
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Services
{
    public static class CsvLoader
    {
        public static Graph LoadGraph(string dataFolder)
        {
            var graph = new Graph();

            // Skip(1): ilk satır başlık
            foreach (var line in File.ReadLines(Path.Combine(dataFolder, "duraklar.csv")).Skip(1))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var p = line.Split(',');
                graph.AddStop(p[0].Trim());
            }

            foreach (var line in File.ReadLines(Path.Combine(dataFolder, "baglantilar.csv")).Skip(1))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var p = line.Split(',');
                graph.AddConnection(new Connection
                {
                    From = p[0].Trim(),
                    To = p[1].Trim(),
                    Vehicle = p[2].Trim(),
                    Line = p[3].Trim(),
                    DurationSec = int.Parse(p[4].Trim()) * 60   // CSV'de dakika
                });
            }

            return graph;
        }

        // Açılışta kurulan son graf (İETT, İBB, ORS verisiyle): benchmark ölçümleri bunun üzerinde yapılır.
        // Ad içinde virgül olabildiği için sekmeyle ayrılır; bağlantılar tek yönlü, süre saniye (yürüme iki yönde farklı olabilir).
        public static void SaveSnapshot(Graph graph, string folder)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllLines(Path.Combine(folder, "duraklar.tsv"), graph.Stops.Order(StringComparer.Ordinal));
            File.WriteAllLines(Path.Combine(folder, "baglantilar.tsv"),
                graph.Stops.SelectMany(graph.GetNeighbors).Select(c => $"{c.From}\t{c.To}\t{c.Vehicle}\t{c.Line}\t{c.DurationSec}"));
        }

        public static Graph LoadSnapshot(string folder)
        {
            var graph = new Graph();
            foreach (var stop in File.ReadLines(Path.Combine(folder, "duraklar.tsv")).Where(l => l != ""))
                graph.AddStop(stop);
            foreach (var line in File.ReadLines(Path.Combine(folder, "baglantilar.tsv")).Where(l => l != ""))
            {
                var p = line.Split('\t');
                graph.AddDirected(new Connection { From = p[0], To = p[1], Vehicle = p[2], Line = p[3], DurationSec = int.Parse(p[4]) });
            }
            return graph;
        }
    }
}
