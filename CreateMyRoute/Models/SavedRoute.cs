// ============================================================
// SavedRoute.cs — favorilere eklenen rota (favoriler.json'a yazılır)
// İçindekiler:
//   - From: arama + rotadan kaydedilecek bilgiyi oluşturur
// ============================================================
// Favorilere ekle"ye bastığında o rotanın bilgileri bir SavedRoute'a konup
// favoriler.json dosyasına yazılıyor
namespace CreateMyRoute.Models
{
    // Favorilere kaydedilen arama ve kaydedildiği andaki özeti (süre, aktarma).
    // Favoriye tıklanınca rota güncel verilerle yeniden aranır.(duraklar arası mesafeler değişebilir...)
    public class SavedRoute
    {
        public RouteQuery Query { get; set; } = new("", "", RouteCriterion.Fastest);
        public string Label { get; set; } = "";
        public int EstimatedMinutes { get; set; }
        public int TransferCount { get; set; }
        public DateTime SavedAt { get; set; }

        public static SavedRoute From(RouteQuery query, RouteResult route) => new()
        {
            Query = query,
            Label = route.Label,
            EstimatedMinutes = route.EstimatedMinutes,
            TransferCount = route.TransferCount,
            SavedAt = DateTime.Now
        };
    }
}
