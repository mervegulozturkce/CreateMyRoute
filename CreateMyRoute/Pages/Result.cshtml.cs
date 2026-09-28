using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Text.RegularExpressions;

// text box açıp ekrandna api key girdirip birden fazla api keyle token doldurdukça yeniden api key açarak gün içinde daha fazla çalışabilirim.

// consttitledakileri tarayıp başlık oluşturma kısmı doğruysa birden dazla api key açmayı halledeceğim :)) constlisti gite pushlamadım:)

namespace CreateMyRoute.Pages
{                             
    public class ResultModel : PageModel
    {
        public string GeminiResult { get; set; } = "";

        public string GeminiResultHtml { get; set; } = "";
        //public void OnGet()
        //{
        //    GeminiResult = TempData["GeminiResult"] as string ?? "Herhangi bir sonuç bulunamadı.";

        //    if (GeminiResult.Contains("bulunamadı") || GeminiResult.Contains("KOTA_DOLDU") || !GeminiResult.TrimStart().StartsWith("|"))
        //    {
        //        GeminiResultHtml = $"<p class='text-danger'>{System.Net.WebUtility.HtmlEncode(GeminiResult)}</p>";
        //    }
        //    else
        //    {
        //        GeminiResultHtml = MarkdownTableToHtml(GeminiResult);
        //    }
        //}
        public void OnGet()
        {
            GeminiResult = TempData["GeminiResult"] as string ?? "Herhangi bir sonuç bulunamadı.";

            // Buraya ekle
            GeminiResult = GeminiResult.Replace("```markdown", "").Replace("```", "").Trim();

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
            //string FormatCell(string text)
            //{
            //    var encoded = System.Net.WebUtility.HtmlEncode(text);
            //    encoded = System.Text.RegularExpressions.Regex.Replace(
            //        encoded, @"\*\*(.+?)\*\*", "<strong>$1</strong>");
            //    return encoded;
            //}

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

                //var cells = trimmed.Trim('|').Split('|').Select(c => c.Trim()).ToArray();

                //// İlk gerçek veri satırı = AI'nin kendi header'ı, onu atla
                //if (!headerSkipped)
                //{
                //    headerSkipped = true;
                //    columnMap = new int[cells.Length];
                //    for (int i = 0; i < cells.Length; i++)
                //    {
                //        // Gemini'nin başlık metnini sabit başlıklarla eşleştir
                //        int matchIndex = Array.FindIndex(constTitle,
                //        b => b.Equals(cells[i], StringComparison.OrdinalIgnoreCase)
                //          || cells[i].IndexOf(b.Split(' ')[0], StringComparison.OrdinalIgnoreCase) >= 0);
                //        columnMap[i] = matchIndex ;
                //    }
                //    continue;
                //}

                //var orderedCells = new string[constTitle.Length];
                //for (int i = 0; i < constTitle.Length; i++) orderedCells[i] = ""; // önce hepsini boşla
                //for (int i = 0; i < cells.Length && i < columnMap.Length; i++)
                //{
                //    int targetIndex = columnMap[i];
                //    if (targetIndex >= 0 && targetIndex < orderedCells.Length)
                //        orderedCells[targetIndex] = cells[i];
                //}

                //sb.Append("<tr>");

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

                //// -> işareti ile güzergahı göstermesini istiyorum bold ama:) orada hata var düzelttim ama tokenım doldu:) tekrara ihtiyaç var

                //foreach (var cell in orderedCells)
                //{
                //    sb.Append($"<td>{FormatCell(cell)}</td>");
                //}
                //sb.Append("</tr>");
            }

            sb.Append("</table>");
            return sb.ToString();
        }
    }
}