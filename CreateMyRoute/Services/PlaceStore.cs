// ============================================================
// PlaceStore.cs — yerler.csv'yi ve açılış saatlerini (acilis-saatleri.tsv) okur (gezilecek yerler ve kategoriler)
// İçindekiler:
//   - All, Categories, Find
// ============================================================
//Her yerin adını, kategorisini, süresini tutuyor.
using CreateMyRoute.Models;

namespace CreateMyRoute.Services
{
    // Data/yerler.csv dosyasındaki gezilecek yerler
    public class PlaceStore
    {
        private readonly Dictionary<string, Place> _byName = new();

        // hoursPath: isteğe bağlı açılış saatleri dosyası (Ad<TAB>AcilisSaati; saatlerde virgül olduğu için ayrı dosya)
        public PlaceStore(string csvPath, string? hoursPath = null)
        {
            foreach (var line in File.ReadLines(csvPath).Skip(1))   // ilk satır başlık
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                var p = line.Split(',');
                var place = new Place
                {
                    Name = p[0].Trim(),
                    Category = p[1].Trim(),
                    Stop = p[2].Trim(),
                    VisitMinutes = int.Parse(p[3].Trim()),
                    Chain = p.Length > 4 && !string.IsNullOrWhiteSpace(p[4]) ? p[4].Trim() : null,   // isteğe bağlı 5. sütun
                    District = p.Length > 5 && !string.IsNullOrWhiteSpace(p[5]) ? p[5].Trim() : null   // isteğe bağlı 6. sütun
                };
                _byName[place.Name] = place;

                if (!Categories.Contains(place.Category))
                    Categories.Add(place.Category);   // CSV'deki sırayla
            }

            if (hoursPath != null && File.Exists(hoursPath))
                foreach (var line in File.ReadLines(hoursPath).Skip(1))
                {
                    var p = line.Split('\t');
                    if (p.Length == 2 && _byName.TryGetValue(p[0].Trim(), out var place))
                        place.OpeningHours = p[1].Trim();
                }
        }

        public List<string> Categories { get; } = new();
        public IEnumerable<Place> All => _byName.Values;

        public Place? Find(string name) => _byName.GetValueOrDefault(name.Trim());
    }
}
