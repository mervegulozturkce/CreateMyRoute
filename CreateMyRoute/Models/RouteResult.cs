using System.Text;

namespace CreateMyRoute.Models
{
    // Bulunan bir rota: sırayla binilen bağlantılar
    public class RouteResult
    {
        // Aktarma başına tahmini yürüme + bekleme süresi
        public const int TransferMinutes = 5;

        private static readonly HashSet<string> RailVehicles = new() { "Metro", "Marmaray", "Tramvay", "Füniküler", "Teleferik" };

        public List<Connection> Steps { get; } = new();

        // Rotayı hangi strateji buldu ("En hızlı", "Sadece raylı sistem"...)
        public string Label { get; set; } = "";

        public int StopCount => Steps.Count;

        // Sadece araçta / yolda geçen süre
        public int TotalMinutes => Steps.Sum(s => s.DurationMin);

        // Aktarmalarda geçen süre de eklenmiş, gerçeğe yakın toplam
        public int EstimatedMinutes => TotalMinutes + TransferCount * TransferMinutes;

        // Art arda iki adımın hattı farklıysa bir aktarma yapılmış demektir
        public int TransferCount
        {
            get
            {
                int count = 0;
                for (int i = 1; i < Steps.Count; i++)
                    if (Steps[i].Line != Steps[i - 1].Line)
                        count++;
                return count;
            }
        }

        public int VehicleTypeCount => Steps.Select(s => s.Vehicle).Distinct().Count();
        public int WalkingMinutes => Steps.Where(s => s.Vehicle == "Yürüme").Sum(s => s.DurationMin);
        public int FerryMinutes => Steps.Where(s => s.Vehicle == "Vapur").Sum(s => s.DurationMin);

        // Yolun yüzde kaçı raylı sistemle (trafikten etkilenmeden) geçiyor
        public int RailPercent =>
            TotalMinutes == 0 ? 0 : 100 * Steps.Where(s => IsRail(s.Vehicle)).Sum(s => s.DurationMin) / TotalMinutes;

        // Aynı rotayı iki strateji bulursa birini elemek için
        public string Signature => string.Join(";", Steps.Select(s => $"{s.From}>{s.To}>{s.Line}"));

        public string Summary =>
            $"{Label}: ~{EstimatedMinutes} dk, {TransferCount} aktarma, {StopCount} durak, " +
            $"{VehicleTypeCount} araç türü, {WalkingMinutes} dk yürüme, %{RailPercent} raylı, {FerryMinutes} dk vapur";

        public static bool IsRail(string vehicle) => RailVehicles.Contains(vehicle);

        public override string ToString()
        {
            if (Steps.Count == 0)
                return "Başlangıç ve varış aynı.";

            var sb = new StringBuilder(Steps[0].From);
            foreach (var s in Steps)
                sb.Append($" →({(s.Line == "" ? s.Vehicle : s.Line)}) {s.To}");
            sb.Append($" | {StopCount} durak, {TotalMinutes} dk, {TransferCount} aktarma");
            return sb.ToString();
        }
    }
}
