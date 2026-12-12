// ============================================================
// Place.cs — gezilecek yer bilgisi
// İçindekiler:
//   - Place: ad, kategori, yakın durak, gezme süresi, zincir, açılış saati
//   - PlaceCandidate: yola eklediği süreyle birlikte önerilen yer (ArriveMinutes: yola çıkıştan yere varış, dk)
// ============================================================
//sadece bir yerin adını, kategorisini, süresini tutuyor.
namespace CreateMyRoute.Models
{
    // Gezilecek bir yer: hangi kategoride, hangi durağa yakın, gezmesi ne kadar sürer
    public class Place
    {
        public string Name { get; set; } = "";
        public string Category { get; set; } = "";
        public string Stop { get; set; } = "";
        public int VisitMinutes { get; set; }

        // Şubesi olan zincirin adı ("Faruk Güllüoğlu"); öneride zincirin yalnızca yola en yakın şubesi gösterilir. Zincir değilse null
        public string? Chain { get; set; }

        // OpenStreetMap açılış saati ("Tu-Su 09:00-18:00"; Data/acilis-saatleri.tsv). Bilinmiyorsa null
        public string? OpeningHours { get; set; }
    }

    // Güzergâha göre önerilen yer: yola ne kadar sapma ekliyor
    public record PlaceCandidate(Place Place, int DetourMinutes, int ArriveMinutes = 0);
}
