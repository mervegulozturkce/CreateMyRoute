// ============================================================
// AreaStore.cs — semtler.csv'yi okur (ilçe / semt / mahalle → en yakın durak)
// ============================================================
// Data/semtler.csv: ilçe, semt ve mahalle adları → en yakın durak.
// Kullanıcı durak yerine bölge adı da yazabilsin diye ("Talatpaşa" → Gültepe).
namespace CreateMyRoute.Services
{
    public class AreaStore
    {
        public AreaStore(string csvPath)
        {
            foreach (var line in File.ReadLines(csvPath).Skip(1))   // ilk satır başlık
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                var p = line.Split(',');
                All.Add((p[0].Trim(), p[1].Trim()));
            }
        }

        public List<(string Name, string Stop)> All { get; } = new();
    }
}
