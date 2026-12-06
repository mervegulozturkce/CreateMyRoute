// ============================================================
// CsvLoader.cs — duraklar.csv ve baglantilar.csv'yi okuyup grafı kurar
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
    }
}
