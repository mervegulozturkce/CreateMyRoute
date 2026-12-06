// ============================================================
// TurkishDates.cs — duyuru metinlerindeki tarihleri okur (Şehir Hatları ve İETT ortak kullanır)
// İçindekiler:
//   - Find: metindeki bütün tarihler ("12-13 Eylül 2026", "6 Aralık", "06.12.2026")
//   - StartDate: "... tarihinden itibaren" / "... itibarıyla" ile verilen başlangıç tarihi
//   - Parse: "28 Ekim 2026" biçimindeki tek tarih
// ============================================================
using System.Globalization;
using System.Text.RegularExpressions;

namespace CreateMyRoute.Services
{
    public static class TurkishDates
    {
        private static readonly CultureInfo Tr = new("tr-TR");

        private static readonly string[] Months =
            { "ocak", "şubat", "mart", "nisan", "mayıs", "haziran", "temmuz", "ağustos", "eylül", "ekim", "kasım", "aralık" };

        // "12-13 Eylül 2026", "19-20-21 Eylül", "6 Aralık 2026"
        private static readonly Regex TextDate = new(
            @"(\d{1,2}(?:\s*(?:[-–,]|ve)\s*\d{1,2})*)\s+(" + string.Join("|", Months) + @")(?:\s+(\d{4}))?",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // "06.12.2026", "6/12/2026"
        private static readonly Regex NumericDate = new(@"\b(\d{1,2})[./](\d{1,2})[./](\d{4})\b", RegexOptions.Compiled);

        // Metindeki bütün tarihler ve her tarihin metinde bittiği yer (End)
        public static List<(DateTime Date, int End)> Find(string text, int defaultYear)
        {
            var result = new List<(DateTime, int)>();
            foreach (Match m in TextDate.Matches(text))
            {
                int month = Array.IndexOf(Months, m.Groups[2].Value.ToLower(Tr)) + 1;
                int year = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : defaultYear;
                foreach (Match day in Regex.Matches(m.Groups[1].Value, @"\d{1,2}"))
                    if (int.Parse(day.Value) is int d and >= 1 and <= 31 && d <= DateTime.DaysInMonth(year, month))
                        result.Add((new DateTime(year, month, d), m.Index + m.Length));
            }
            foreach (Match m in NumericDate.Matches(text))
                if (ToDate(m) is DateTime d)
                    result.Add((d, m.Index + m.Length));
            return result;
        }

        // "29 Ekim 2026 tarihinden itibaren", "17.09.2026 Perşembe günü itibarıyla": tarihten sonraki birkaç kelimede "itibar" geçmeli
        public static DateTime? StartDate(string text, int defaultYear) =>
            Find(text, defaultYear)
                .Where(d => text.AsSpan(d.End, Math.Min(45, text.Length - d.End)).Contains("itibar", StringComparison.OrdinalIgnoreCase))
                .Select(d => (DateTime?)d.Date)
                .FirstOrDefault();

        // "28 Ekim 2026" → tarih
        public static DateTime? Parse(string text) =>
            DateTime.TryParseExact(text.Trim(), new[] { "d MMMM yyyy", "dd MMMM yyyy" }, Tr, DateTimeStyles.None, out var d) ? d : null;

        // Sayısal tarih ("06.12.2026"); ay / gün geçersizse null
        internal static DateTime? ToDate(Match m)
        {
            int d = int.Parse(m.Groups[1].Value), mo = int.Parse(m.Groups[2].Value), y = int.Parse(m.Groups[3].Value);
            return mo is >= 1 and <= 12 && d >= 1 && d <= DateTime.DaysInMonth(y, mo) ? new DateTime(y, mo, d) : null;
        }

        internal static Regex Numeric => NumericDate;
    }
}
