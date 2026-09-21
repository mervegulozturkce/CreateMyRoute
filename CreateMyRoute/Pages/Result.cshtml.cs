using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CreateMyRoute.Pages
{
    public class ResultModel : PageModel
    {
        public string GeminiResult { get; set; } = "";

        public string GeminiResultHtml { get; set; } = "";

        public void OnGet()
        {
            GeminiResult = TempData["GeminiResult"] as string ?? "Herhangi bir sonuç bulunamadı.";
            GeminiResultHtml = MarkdownTableToHtml(GeminiResult);
        }

        private string MarkdownTableToHtml(string markdown)
        {
            var lines = markdown.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var sb = new System.Text.StringBuilder();
            sb.Append("<table class='route-table'>");

            bool headerDone = false;
            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (!trimmed.StartsWith("|")) continue;

                // Ayırıcı satırı (| :--- | :--- |) atla
                if (trimmed.Replace("|", "").Replace("-", "").Replace(":", "").Trim() == "")
                    continue;

                var cells = trimmed.Trim('|').Split('|').Select(c => c.Trim()).ToArray();

                sb.Append("<tr>");
                foreach (var cell in cells)
                {
                    var tag = !headerDone ? "th" : "td";
                    sb.Append($"<{tag}>{System.Net.WebUtility.HtmlEncode(cell)}</{tag}>");
                }
                sb.Append("</tr>");

                if (!headerDone) headerDone = true;
            }

            sb.Append("</table>");
            return sb.ToString();
        }
    }
}