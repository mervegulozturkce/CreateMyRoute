// ============================================================
// Place.cs — gezilecek yer bilgisi
// İçindekiler:
//   - Place: ad, kategori, yakın durak, gezme süresi, zincir, ilçe, açılış saati; Label: ekranda "Ad (İlçe)"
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

        // Yerin ilçesi ("Fatih"; OpenStreetMap ilçe sınırlarından, yerler.csv 6. sütun). Bilinmiyorsa null
        public string? District { get; set; }

        // OpenStreetMap açılış saati ("Tu-Su 09:00-18:00"; Data/acilis-saatleri.tsv). Bilinmiyorsa null
        public string? OpeningHours { get; set; }

        // Ekranda gösterilen ad: "Ayasofya (Fatih)"; adda semt varsa "Mado (Bebek, Beşiktaş)", semt ilçeyle aynıysa "Mado (Kadıköy)"
        public string Label
        {
            get
            {
                if (District == null)
                    return Name;
                var m = System.Text.RegularExpressions.Regex.Match(Name, @"^(.*)\(([^()]*)\)$");
                if (!m.Success)
                    return $"{Name} ({District})";
                string area = m.Groups[2].Value;
                return area == District ? Name : $"{m.Groups[1].Value}({area}, {District})";
            }
        }
    }

    // Güzergâha göre önerilen yer: yola ne kadar sapma ekliyor
    public record PlaceCandidate(Place Place, int DetourMinutes, int ArriveMinutes = 0);
}
