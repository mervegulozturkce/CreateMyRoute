namespace CreateMyRoute.Models
{
    // İki durak arasındaki tek bir bağlantı (metro, vapur, otobüs...)
    public class Connection
    {
        public string From { get; set; } = "";
        public string To { get; set; } = "";
        public string Vehicle { get; set; } = "";   // Metro, Vapur, Tramvay...
        public string Line { get; set; } = "";      // M4, T1, Marmaray...
        public int DurationMin { get; set; }
    }
}
