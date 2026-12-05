// ============================================================
// TourResult.cs — gezi rotası
// İçindekiler:
//   - TourLeg: bir noktadan sonrakine ulaşım + varınca gezilecek yer
//   - TourResult: bacaklar, yol / gezi / toplam süre
// ============================================================
// bulunan gezi rotasının kendisi
namespace CreateMyRoute.Models
{
    // Gezi rotasının bir parçası: bir noktadan sonraki yere ulaşım + varınca gezilecek yer
    // (son parçada Visit null'dır: varış noktasına gidilir)
    public record TourLeg(RouteResult Route, Place? Visit);

    // Başlangıçtan varışa, seçilen yerlere en iyi sırayla uğrayan gezi
    public class TourResult
    {
        public List<TourLeg> Legs { get; } = new();

        public int TravelMinutes => Legs.Sum(l => l.Route.EstimatedMinutes);
        public int VisitMinutes => Legs.Sum(l => l.Visit?.VisitMinutes ?? 0);
        public int TotalMinutes => TravelMinutes + VisitMinutes;
    }
}
