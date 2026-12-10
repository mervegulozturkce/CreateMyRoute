// ============================================================
// StopLocations.cs — graftaki durakların konumları (A* tahmini için)
// ============================================================
// Konumlar açılışta graf kurulurken toplanır (raylı istasyonlar ve iskeleler İBB'den, otobüs durakları İETT'den,
// minibüs durakları İBB'den; Program.cs atar). Konumu bilinmeyen durakta A*'ın tahmini 0'dır.
namespace CreateMyRoute.Services
{
    public class StopLocations
    {
        public IReadOnlyDictionary<string, (double Lat, double Lon)> All { get; set; } =
            new Dictionary<string, (double Lat, double Lon)>();
    }
}
