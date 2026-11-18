using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Json;
using static System.Net.WebRequestMethods;

namespace CreateMyRoute.Pages
{
    public class IndexModel : PageModel
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IConfiguration _configuration;

        public IndexModel(IHttpClientFactory httpClientFactory, IConfiguration configuration)
        {
            _httpClientFactory = httpClientFactory;
            _configuration = configuration;
        } 

        [BindProperty]
        public List<string> SelectedOptions { get; set; } = new(); // checkboxlar için

        [BindProperty]
        [Required(ErrorMessage = "Lütfen API key girin.")]
        public string ApiKey { get; set; } = "";

        [BindProperty]
        [Required(ErrorMessage = "Lütfen başlangıç noktasını girin.")]
        public string From { get; set; } = "";

        [BindProperty]
        [Required(ErrorMessage = "Lütfen varış noktasını girin.")]
        public string To { get; set; } = "";

        public List<string> AllOptions = new()
        {
            "Tarihi Yerler", "Doğal Güzellikler", "Müzeler", "Alışveriş Merkezleri", "Yöresel Lezzetler", "Deniz manzaralı", "Yürüyüş dostu", "Toplu taşıma"
        };

        public void OnGet()
        {
        }
        public async Task<IActionResult> OnPostAsync()
        {
            if (!ModelState.IsValid)
                return Page();   // key boşsa sayfada kal, hata mesajı göster

            string apiKey = ApiKey.Trim();

            string categories = SelectedOptions.Count > 0 ? string.Join(", ", SelectedOptions) : "Kategori tercihi yok";

            string prompt = $"Başlangıç noktası: {From}. Varış noktası: {To}. " +
                            $"Tercih edilen kategoriler: {categories}. " +
                            "Bu bilgilere göre gidilebilecek farklı rotalar öner. " +
                            "Cevabı SADECE markdown tablo olarak ver, açıklama, giriş cümlesi ya da yorum ekleme. " +
                            "Tablo tam olarak şu sütunlara sahip olmalı: " +
                            "| Rota Adı | Güzergah (Başlangıç → Ara Duraklar → Varış) | Gidilecek Yerler | Süre (dk) | Rota Açıklaması | " +
                            "Kurallar: HER hücre dolu olmalı, hiçbir hücre boş bırakılmayacak. " +
                            "'Güzergah' sütununda mutlaka durakların gerçek isimlerini sırayla yaz. " +
                            "'Gidilecek Yerler' sütununda gidilecek mekanların adını ve seçilen kategoriyle ilgisini kısaca yaz. " +
                            "'Rota Açıklaması' sütununda rotanın kısa bir özetini yaz. " +
                            "'Güzergah' sütununda her duraktan sonra parantez içinde o noktaya hangi araçla gidildiğini yaz. " +
                            "Örnek satır: | Tarihi Yarımada Turu | Kadıköy(m4 ile) → Eminönü → Sultanahmet(km29 ile) → Beşiktaş | Ayasofya, Topkapı Sarayı(Tarihi Yerler) | Rota için gerekli toplam süre: 90dk yol için gerekli ortalama süre: 50dk | Kadıköy'den M4 ile Eminönü'ne gidilir, Sultanahmet'te Ayasofya ve Topkapı Sarayı gezilir, ardından Beşiktaş'a geçilir. | ";

            var requestBody = new
            {
                contents = new[]
                {
                    new
                    {
                        parts = new[]
                        {
                            new { text = prompt }
                        }
                    }
                },

                generationConfig = new
                {
                    maxOutputTokens = 8192,   // tablo kesilmesin
                    temperature = 0.3,        // daha tutarlı format
                    thinkingConfig = new { thinkingLevel = "low" }   // daha az düşünsün, daha hızlı cevap versin
                }
            };

            var client = _httpClientFactory.CreateClient("Gemini");

            var content = new StringContent(JsonSerializer.Serialize(requestBody), Encoding.UTF8, "application/json");

            string[] models = { "gemini-3.6-flash", "gemini-3.5-flash", "gemini-3.5-flash-lite" };
            const int maxAttempts = 2;

            HttpResponseMessage response = null!;
            string responseString = "";

            foreach (var model in models)
            {
                string url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={apiKey}";

                for (int attempt = 1; attempt <= maxAttempts; attempt++)
                {
                    try
                    {
                        response = await client.PostAsync(url, content);
                        responseString = await response.Content.ReadAsStringAsync();
                    }
                    catch (TaskCanceledException)
                    {
                        HttpContext.Session.SetString("GeminiResult", "Gemini zamanında cevap vermedi, lütfen tekrar deneyin.");
                        HttpContext.Session.SetString("GeminiIsError", "1");
                        return RedirectToPage("/Result");
                    }

                    if (response.StatusCode != System.Net.HttpStatusCode.ServiceUnavailable)
                        break;   // başarı, 429 veya başka hata: tekrar denemenin anlamı yok

                    if (attempt < maxAttempts)   // son denemeden sonra boşuna bekleme
                    {
                        int delayMs = 2000 * attempt + Random.Shared.Next(0, 1000);   // 2-3sn, 4-5sn
                        await Task.Delay(delayMs);
                    }
                }

                if (response.StatusCode != System.Net.HttpStatusCode.ServiceUnavailable)
                    break;   // bu model cevap verdi, yedeğe geçme
            }

            if (!response.IsSuccessStatusCode)
            {
                string msg = (int)response.StatusCode switch
                {
                    429 => "API kotası doldu, biraz bekleyip tekrar deneyin.",
                    503 => "Gemini şu an çok yoğun, biraz sonra tekrar deneyin.",
                    400 => "İstek geçersiz: API key veya istek ayarları hatalı olabilir.",
                    401 or 403 => "API key geçersiz.",
                    404 => "Model bulunamadı, model adını kontrol edin.",
                    _ => $"Gemini hata döndürdü ({(int)response.StatusCode})."
                };
                HttpContext.Session.SetString("GeminiResult", msg);
                HttpContext.Session.SetString("GeminiIsError", "1");
                return RedirectToPage("/Result");
            }

            string resultText = "Cevap alınamadı.";
            bool ok = false;
            try
            {
                using var doc = JsonDocument.Parse(responseString);
                var root = doc.RootElement;

                if (root.TryGetProperty("promptFeedback", out var feedback) &&
                    feedback.TryGetProperty("blockReason", out _))
                {
                    // Gemini isteği hiç işlemeye almadı
                    resultText = "Gemini bu isteği yanıtlamadı, lütfen farklı bir giriş deneyin.";
                }
                else if (root.TryGetProperty("candidates", out var candidates) && candidates.GetArrayLength() > 0)
                {
                    var candidate = candidates[0];
                    string finishReason = candidate.TryGetProperty("finishReason", out var fr) ? fr.GetString() ?? "" : "";

                    if (finishReason == "MAX_TOKENS")
                    {
                        resultText = "Cevap çok uzun olduğu için yarıda kesildi, lütfen tekrar deneyin.";
                    }
                    else if (finishReason != "" && finishReason != "STOP")
                    {
                        // SAFETY, RECITATION vb.
                        resultText = "Gemini bu isteği yanıtlamadı, lütfen farklı bir giriş deneyin.";
                    }
                    else if (candidate.TryGetProperty("content", out var c) &&
                             c.TryGetProperty("parts", out var parts) &&
                             parts.GetArrayLength() > 0 &&
                             parts[0].TryGetProperty("text", out var text) &&
                             !string.IsNullOrWhiteSpace(text.GetString()))
                    {
                        resultText = text.GetString()!;
                        ok = true;
                    }
                }
            }
            catch (JsonException) { }
            HttpContext.Session.SetString("GeminiResult", resultText);
            HttpContext.Session.SetString("GeminiIsError", ok ? "0" : "1");
            return RedirectToPage("/Result");
        }
    }
}