namespace CreateMyRoute.Models
{
    // Rotanın aynı hatla gidilen bir parçası: "Kadıköy → Ayrılık Çeşmesi, M4, 1 durak, 2 dk"
    public class RouteLeg
    {
        public string Vehicle { get; set; } = "";
        public string Line { get; set; } = "";
        public string From { get; set; } = "";
        public string To { get; set; } = "";
        public int StopCount { get; set; }
        public int Minutes { get; set; }
    }
}
