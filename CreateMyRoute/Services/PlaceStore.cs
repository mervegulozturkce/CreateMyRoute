// ============================================================
// PlaceStore.cs — yerler.csv'yi okur (gezilecek yerler ve kategoriler)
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

        public PlaceStore(string csvPath)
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
                    Chain = p.Length > 4 && !string.IsNullOrWhiteSpace(p[4]) ? p[4].Trim() : null   // isteğe bağlı 5. sütun
                };
                _byName[place.Name] = place;

                if (!Categories.Contains(place.Category))
                    Categories.Add(place.Category);   // CSV'deki sırayla
            }
        }

        public List<string> Categories { get; } = new();
        public IEnumerable<Place> All => _byName.Values;

        public Place? Find(string name) => _byName.GetValueOrDefault(name.Trim());
    }
}
