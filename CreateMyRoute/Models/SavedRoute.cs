namespace CreateMyRoute.Models
{
    // Favorilere kaydedilen rota. Adımlar da saklanır: CSV sonradan değişse bile kayıt aynı kalır.
    public class SavedRoute
    {
        public RouteQuery Query { get; set; } = new("", "", RouteCriterion.Fastest);
        public string Label { get; set; } = "";
        public int EstimatedMinutes { get; set; }
        public int TransferCount { get; set; }
        public List<Connection> Steps { get; set; } = new();
        public DateTime SavedAt { get; set; }

        public static SavedRoute From(RouteQuery query, RouteResult route) => new()
        {
            Query = query,
            Label = route.Label,
            EstimatedMinutes = route.EstimatedMinutes,
            TransferCount = route.TransferCount,
            Steps = new List<Connection>(route.Steps),
            SavedAt = DateTime.Now
        };
    }
}
