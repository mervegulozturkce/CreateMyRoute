// ============================================================
// OpeningHours.cs — OpenStreetMap açılış saati (opening_hours) yazımını okur
// İçindekiler:
//   - IsOpen: verilen anda açık mı (true / false; okunamazsa null)
// ============================================================
// Yalnızca sık kullanılan yazım okunur: "24/7", "closed" / "off", ';' ile ayrılmış kurallar,
// her kuralda isteğe bağlı gün listesi ("Mo-Fr", "Mo,We-Su") ve saat aralıkları ("09:00-17:00,19:00-23:00") ya da "off".
// Sonraki kural, söylediği günler için öncekini ezer (OSM kuralı). Gece yarısını geçen aralık ("18:00-02:00")
// ertesi günün ilk saatlerini de kapsar. Resmî tatil (PH) günleri bilinmediği için yok sayılır ("Mo,PH off" → "Mo off",
// "PH off" kuralı atlanır). Ay, gün doğumu gibi başka her şey okunamaz → null.

using System.Text.RegularExpressions;

namespace CreateMyRoute.Services
{
    public static class OpeningHours
    {
        private static readonly string[] Days = { "Mo", "Tu", "We", "Th", "Fr", "Sa", "Su" };

        private static readonly Regex Rule = new(
            @"^(?:(?<days>(?:Mo|Tu|We|Th|Fr|Sa|Su)(?:-(?:Mo|Tu|We|Th|Fr|Sa|Su))?(?:,(?:Mo|Tu|We|Th|Fr|Sa|Su)(?:-(?:Mo|Tu|We|Th|Fr|Sa|Su))?)*)\s+)?" +
            @"(?<times>off|closed|\d{1,2}:\d{2}\s*-\s*\d{1,2}:\d{2}(?:\s*,\s*\d{1,2}:\d{2}\s*-\s*\d{1,2}:\d{2})*)$");

        // Gün listesindeki resmî tatil ("Mo,PH" / "PH,Mo" içindeki PH)
        private static readonly Regex Holiday = new(@",PH(?=[\s,])|(?<=^)PH,");

        // at anında açık mı. Yazım okunamazsa ya da boşsa null (bilinmiyor)
        public static bool? IsOpen(string? hours, DateTime at)
        {
            if (string.IsNullOrWhiteSpace(hours))
                return null;
            string text = hours.Trim();
            if (text == "24/7")
                return true;
            if (text is "closed" or "off")
                return false;

            // Haftanın her günü için geçerli aralıklar (dakika; bitiş başlangıçtan küçükse ertesi güne taşar)
            var week = new List<(int From, int To)>?[7];
            foreach (var raw in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string part = Holiday.Replace(raw, "");
                if (part.StartsWith("PH "))
                    continue;
                var m = Rule.Match(part);
                if (!m.Success)
                    return null;
                var ranges = ParseTimes(m.Groups["times"].Value);
                if (ranges == null)
                    return null;
                foreach (int day in DayIndexes(m.Groups["days"].Success ? m.Groups["days"].Value : "Mo-Su"))
                    week[day] = ranges;
            }

            int today = ((int)at.DayOfWeek + 6) % 7;   // Pazartesi = 0
            int minute = at.Hour * 60 + at.Minute;
            foreach (var (from, to) in week[today] ?? new())
                if (from <= minute && (to <= from || minute < to))
                    return true;
            int yesterday = (today + 6) % 7;
            foreach (var (from, to) in week[yesterday] ?? new())
                if (to <= from && minute < to)   // dünden gece yarısını geçen aralık
                    return true;
            return false;
        }

        // "09:00-17:00,19:00-23:00" → aralıklar; "off" / "closed" → boş liste
        private static List<(int From, int To)>? ParseTimes(string times)
        {
            var result = new List<(int, int)>();
            if (times is "off" or "closed")
                return result;
            foreach (var range in times.Split(',', StringSplitOptions.TrimEntries))
            {
                var ends = range.Split('-', StringSplitOptions.TrimEntries);
                int? from = Minutes(ends[0]), to = Minutes(ends[1]);
                if (from == null || to == null)
                    return null;
                result.Add((from.Value, to.Value % (24 * 60)));   // "24:00" = gece yarısı
            }
            return result;
        }

        private static int? Minutes(string hhmm)
        {
            var p = hhmm.Split(':');
            int h = int.Parse(p[0]), m = int.Parse(p[1]);
            return h > 24 || m > 59 ? null : h * 60 + m;
        }

        // "Mo,We-Su" → 0, 2, 3, 4, 5, 6 ("Fr-Mo" gibi haftayı dolanan aralık da olur)
        private static IEnumerable<int> DayIndexes(string days)
        {
            foreach (var item in days.Split(','))
            {
                var ends = item.Split('-');
                int from = Array.IndexOf(Days, ends[0]), to = Array.IndexOf(Days, ends[^1]);
                for (int d = from; ; d = (d + 1) % 7)
                {
                    yield return d;
                    if (d == to)
                        break;
                }
            }
        }
    }
}
