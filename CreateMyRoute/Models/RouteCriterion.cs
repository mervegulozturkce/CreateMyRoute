// ============================================================
// RouteCriterion.cs — rotaların neye göre sıralanacağı
// İçindekiler:
//   - RouteCriterion: ölçütler (en kısa süre, en az aktarma, en az yürüme...)
//   - RouteCriteria: ölçütlerin ekrandaki adları ve karşılaştırma fonksiyonları
// ============================================================
//Tek bir "en iyi" rota yok; kime göre en iyi olduğuna bağlı.
//kullanıcının "rotaları neye göre sıralayayım?" seçimi.
namespace CreateMyRoute.Models
{
    // Kullanıcının seçebileceği sıralama ölçütleri
    public enum RouteCriterion
    {
        Fastest,
        FewestTransfers,
        FewestStops,
        FewestVehicleTypes,
        LeastWalking,
        MostRail,
        MostFerry
    }

    public static class RouteCriteria
    {
        public static readonly (RouteCriterion Value, string Label)[] All =
        {
            (RouteCriterion.Fastest, "En kısa süre"),
            (RouteCriterion.FewestTransfers, "En az aktarma"),
            (RouteCriterion.FewestStops, "En az durak"),
            (RouteCriterion.FewestVehicleTypes, "En az ulaşım aracı türü"),
            (RouteCriterion.LeastWalking, "En az yürüme"),
            (RouteCriterion.MostRail, "Trafiksiz (en çok raylı sistem)"),
            (RouteCriterion.MostFerry, "Manzaralı (en çok vapur)")
        };

        // Ekranda aynı dakika görünen rotalardan önce az aktarmalısı, sonra az yürümelisi
        public static Comparison<RouteResult> ByTime { get; } =
            (a, b) => a.EstimatedMinutes != b.EstimatedMinutes ? a.EstimatedMinutes.CompareTo(b.EstimatedMinutes)
                : a.TransferCount != b.TransferCount ? a.TransferCount.CompareTo(b.TransferCount)
                : a.WalkingMinutes.CompareTo(b.WalkingMinutes);

        // Sadece ana ölçütü karşılaştırır. Eşitlikte süreye göre sıra, kararlı (stable) merge sort
        // sayesinde korunur: önce süreye, sonra bu ölçüte göre sıralanır (bkz. RoutePlanner).
        public static Comparison<RouteResult> For(RouteCriterion criterion) => criterion switch
        {
            RouteCriterion.FewestTransfers => (a, b) => a.TransferCount.CompareTo(b.TransferCount),
            RouteCriterion.FewestStops => (a, b) => a.StopCount.CompareTo(b.StopCount),
            RouteCriterion.FewestVehicleTypes => (a, b) => a.VehicleTypeCount.CompareTo(b.VehicleTypeCount),
            RouteCriterion.LeastWalking => (a, b) => a.WalkingMinutes.CompareTo(b.WalkingMinutes),
            RouteCriterion.MostRail => (a, b) => b.RailPercent.CompareTo(a.RailPercent),     // büyükten küçüğe
            RouteCriterion.MostFerry => (a, b) => b.FerryMinutes.CompareTo(a.FerryMinutes),  // büyükten küçüğe
            _ => ByTime
        };
    }
}
