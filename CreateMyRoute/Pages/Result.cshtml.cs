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
            GeminiResult = TempData["GeminiResult"] as string ?? "Herhangi bir sonuç bulunamadı.";

            if (GeminiResult.Contains("bulunamadı") || GeminiResult.Contains("KOTA_DOLDU") || !GeminiResult.TrimStart().StartsWith("|"))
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
            var lines = markdown.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var sb = new System.Text.StringBuilder();
            sb.Append("<table class='route-table'>");

            // Sabit başlıklar - AI ne yazarsa yazsın bunlar değişmeyecek
            string[] sabitBasliklar = { "Rota Adı", "Ulaşım Araçları ve Güzergah", "Duraklar", "Tahmini Süre", "Rota Anlatımı" };
            sb.Append("<tr>");
            foreach (var baslik in sabitBasliklar)
            {
                sb.Append($"<th>{System.Net.WebUtility.HtmlEncode(baslik)}</th>");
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

                // İlk gerçek veri satırı = AI'nin kendi header'ı, onu atla
                if (!headerSkipped)
                {
                    headerSkipped = true;
                    continue;
                }

                sb.Append("<tr>");

//// -> işareti ile güzergahı göstermesini istiyorum bold ama:) orada hata var düzelttim ama tokenım doldu:) tekrara ihtiyaç var

                foreach (var cell in cells)
                {
                    var encoded = System.Net.WebUtility.HtmlEncode(cell);
                    encoded = Regex.Replace(encoded, @"\*\*(.+?)\*\*", "<strong>$1</strong>");
                    encoded = encoded.Replace("→", "<strong class='ok-isareti'>→</strong>");
                    sb.Append($"<td>{encoded}</td>");
                }
                sb.Append("</tr>");
            }

            sb.Append("</table>");
            return sb.ToString();
        }
    }
}