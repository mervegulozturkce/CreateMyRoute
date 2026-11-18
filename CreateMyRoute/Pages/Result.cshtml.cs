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

            GeminiResult = GeminiResult.Replace("```markdown", "").Replace("```", "").Trim();

            if (isError || !GeminiResult.TrimStart().StartsWith("|"))
            {
                GeminiResultHtml = $"<div class='error-message'>{System.Net.WebUtility.HtmlEncode(GeminiResult)}</div>";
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
                encoded = encoded.Replace("→", "<strong>→</strong>")
                                 .Replace("-&gt;", "<strong>→</strong>");
                return encoded;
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
            int[] columnMap = null;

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
                    continue;
                }

                sb.Append("<tr>");
                for (int i = 0; i < constTitle.Length; i++)
                {
                    string cell = i < cells.Length ? cells[i] : "";
                    sb.Append($"<td>{FormatCell(cell)}</td>");
                }
                sb.Append("</tr>");

            }

            sb.Append("</table>");
            return sb.ToString();
        }
    }
}