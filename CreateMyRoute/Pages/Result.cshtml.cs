using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Text.RegularExpressions;

namespace CreateMyRoute.Pages
{                             
    public class ResultModel : PageModel
    {
        public string GeminiResult { get; set; } = "";

        public string GeminiResultHtml { get; set; } = "";
        public void OnGet()
        {
            GeminiResult = HttpContext.Session.GetString("GeminiResult") ?? "Herhangi bir sonuç bulunamadı.";
            bool isError = HttpContext.Session.GetString("GeminiIsError") != "0";

            HttpContext.Session.Remove("GeminiResult");
            HttpContext.Session.Remove("GeminiIsError");

            GeminiResult = GeminiResult.Replace("```markdown", "").Replace("```", "").Trim();

            bool hasTable = GeminiResult.Split('\n').Any(l => l.TrimStart().StartsWith("|"));
            if (isError || !hasTable)
            {
                GeminiResultHtml = $"<p class='text-danger'>{System.Net.WebUtility.HtmlEncode(GeminiResult)}</p>";
            } 
            else
            {
                GeminiResultHtml = MarkdownTableToHtml(GeminiResult);
            }
        }
        private string MarkdownTableToHtml(string markdown)
        {
            string FormatCell(string text)
            {
                var encoded = System.Net.WebUtility.HtmlEncode(text);
                encoded = Regex.Replace(encoded, @"\*\*(.+?)\*\*", "<strong>$1</strong>");
                encoded = encoded.Replace("→", "<span class='ok-isareti'>→</span>")
                .Replace("-&gt;", "<span class='ok-isareti'>→</span>");
                return encoded;
            }
            string FormatDuration(string text)
            {
                var matches = Regex.Matches(text, @"(\d+)\s*(dk|dakika)");
                if (matches.Count < 2)
                    return FormatCell(text);   // beklenen biçimde değilse olduğu gibi göster

                return $"Rota için gerekli toplam süre: {matches[0].Groups[1].Value}dk<br>" +
                       $"Yol için gerekli ortalama süre: {matches[1].Groups[1].Value}dk";
            }

            var lines = markdown.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var sb = new System.Text.StringBuilder();
            sb.Append("<table class='route-table'>");

            // Sabit başlıklar - AI ne yazarsa yazsın bunlar değişmeyecek
            string[] constTitle = { "Rota Adı", "Ulaşım Araçları ve Güzergah", "Duraklar", "Tahmini Süre", "Rota Anlatımı" };
            sb.Append("<tr>");
            foreach (var title in constTitle)
            {
                sb.Append($"<th>{System.Net.WebUtility.HtmlEncode(title)}</th>");
            }
            sb.Append("</tr>");

            bool headerSkipped = false;

            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (!trimmed.StartsWith("|")) continue;

                // Ayırıcı satırı (| :--- | :--- |) atla

                if (trimmed.Replace("|", "").Replace("-", "").Replace(":", "").Trim() == "")
                    continue;

                var cells = trimmed.Trim('|').Split('|').Select(c => c.Trim()).ToArray();

                // AI'nin kendi header satırını atla
                if (!headerSkipped)
                {
                    headerSkipped = true;
                    if (cells.Length > 0 && cells[0].Contains("Rota Adı"))
                        continue;   // sadece gerçekten başlık satırıysa atla
                }

                sb.Append("<tr>");
                for (int i = 0; i < constTitle.Length; i++)
                {
                    string cell = i < cells.Length ? cells[i] : "";
                    string html = i == 3 ? FormatDuration(cell) : FormatCell(cell);   // 3 = Tahmini Süre sütunu
                    sb.Append($"<td>{html}</td>");
                }
                sb.Append("</tr>");

            }

            sb.Append("</table>");
            return sb.ToString();
        }
    }
}