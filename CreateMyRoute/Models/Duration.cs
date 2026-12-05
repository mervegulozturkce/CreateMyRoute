// ============================================================
// Duration.cs — dakikayı okunur yazıya çevirir
// İçindekiler:
//   - Format: 130 → "2 saat 10 dk"
// ============================================================
//dakikayı okunur yazıya çeviren küçük yardımcı: 130 → "2 saat 10 dk".
namespace CreateMyRoute.Models
{
    public static class Duration
    {
        // Dakikayı okunur hale getirir:
        //   45  → "45 dk"
        //   60  → "1 saat"
        //   237 → "3 saat 57 dk"
        public static string Format(int minutes)
        {
            if (minutes < 60)
                return $"{minutes} dk";

            int hours = minutes / 60;   // tam saat
            int rest = minutes % 60;    // artan dakika

            return rest == 0 ? $"{hours} saat" : $"{hours} saat {rest} dk";
        }
    }
}
