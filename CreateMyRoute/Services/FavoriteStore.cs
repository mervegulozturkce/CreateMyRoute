// ============================================================
// FavoriteStore.cs — favori rotaları favoriler.json'da saklar (JSON okuma / yazma)
// İçindekiler:
//   - GetAll, Add, Remove: favori listesi işlemleri
//   - Load, Save: dosyadan okuma / dosyaya yazma (kilitle)
// ============================================================
//favorilere ekle2ye tıklayınca burası çalışır.Favori rotaları
//bir JSON dosyasında saklar (Data/favoriler.json). Dosya tüm kullanıcılar
//için ortaktır; aynı anda iki istek yazmasın diye kilit kullanılır.
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using CreateMyRoute.Models;

namespace CreateMyRoute.Services
{
    // Favori rotaları bir JSON dosyasında saklar (Data/favoriler.json).
    // Dosya tüm kullanıcılar için ortaktır; aynı anda iki istek yazmasın diye kilit kullanılır.
    public class FavoriteStore(string filePath)
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,                                   // dosya elle okunabilsin
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,  // "Kadıköy" ı olarak değil, düz yazılsın
            Converters = { new JsonStringEnumConverter() }          // ölçüt 0 değil "Fastest" olarak yazılsın
        };

        private readonly object _lock = new();

        public List<SavedRoute> GetAll()
        {
            lock (_lock)
                return Load();
        }

        public void Add(SavedRoute route)
        {
            lock (_lock)
            {
                var all = Load();
                all.Add(route);
                Save(all);
            }
        }

        // Sıra numarası geçersizse false
        public bool Remove(int index)
        {
            lock (_lock)
            {
                var all = Load();
                if (index < 0 || index >= all.Count)
                    return false;

                all.RemoveAt(index);
                Save(all);
                return true;
            }
        }

        private List<SavedRoute> Load()
        {
            if (!File.Exists(filePath))
                return new List<SavedRoute>();

            string json = File.ReadAllText(filePath);
            return JsonSerializer.Deserialize<List<SavedRoute>>(json, JsonOptions) ?? new List<SavedRoute>();
        }

        private void Save(List<SavedRoute> all)
        {
            // Önce geçici dosyaya yaz, sonra yerine taşı: yazarken hata olursa eski dosya bozulmaz
            string tempPath = filePath + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(all, JsonOptions));
            File.Move(tempPath, filePath, overwrite: true);
        }
    }
}
