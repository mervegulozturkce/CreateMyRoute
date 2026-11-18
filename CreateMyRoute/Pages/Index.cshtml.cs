using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Json;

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
        public string From { get; set; } = "";

        [BindProperty]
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

            string prompt = $"Başlangıç noktası: {From}. Varış noktası: {To}. " +
                            $"Tercih edilen kategoriler: {string.Join(", ", SelectedOptions)}. " +
                            "Bu bilgilere göre gidilebilecek farklı rotalar öner. " +
                            "Cevabı SADECE markdown tablo olarak ver, açıklama, giriş cümlesi ya da yorum ekleme. " +
                            "Tablo tam olarak şu sütunlara sahip olmalı: " +
                            "| Rota Adı | Güzergah (Başlangıç → Ara Duraklar → Varış) | Gidilecek Yerler | Süre (dk) | Ulaşım Aracı | " +
                            "Kurallar: HER hücre dolu olmalı, hiçbir hücre boş bırakılmayacak. " +
                            "'Güzergah' sütununda mutlaka durakların gerçek isimlerini sırayla yaz. " +
                            "'Gidilecek Yerler' sütununda gidilecek mekanların adını ve seçilen kategoriyle ilgisini kısaca yaz. " +
                            "'Ulaşım Aracı' sütununda rotada kullanılacak tüm araçları sırasıyla yaz (ör. Metro M4 + Vapur + Tramvay T1 + Yürüyüş). Hat numarası biliniyorsa mutlaka belirt. " +
                            "'Güzergah' sütununda her duraktan sonra parantez içinde o noktaya hangi araçla gidildiğini yaz. " +
                            "Örnek satır: | Tarihi Yarımada Turu | Kadıköy(m4 ile) → Eminönü → Sultanahmet(km29 ile) → Beşiktaş | Ayasofya, Topkapı Sarayı (Tarihi Yerler) |rota için gerekli toplam süre: 90dk yol için gerkeli ortalama süre: 50dk | Vapur + Yürüyüş |";
           
//yolda geçen süreyi ve rotada geçen süreyi yazmasını istedim ancak test etmedim test gerekli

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
                    temperature = 0.3         // daha tutarlı format
                }
            };

            var client = _httpClientFactory.CreateClient();
            string url = $"https://generativelanguage.googleapis.com/v1beta/models/gemini-3.6-flash:generateContent?key={apiKey}";

            var content = new StringContent(JsonSerializer.Serialize(requestBody), Encoding.UTF8, "application/json");

            HttpResponseMessage response;
            string responseString;

            // burada sıkıntı var yaniii ekrana uygun rota aranıyo yazmıyor, 503 geçene dek while döngüsü doğru çalışıyor mu emin değilim kotam doldu, test edemedim detaylıca:)
            // 429 hatası çok token yiyor so while döngüsünü dzetlmemm gerek=> while da sıkıntı var

            const int maxAttempts = 3;
            int attempt = 0;
            do
            {
                attempt++;
                response = await client.PostAsync(url, content);
                responseString = await response.Content.ReadAsStringAsync();

                if (response.StatusCode != System.Net.HttpStatusCode.ServiceUnavailable)
                    break;   // başarı, 429 veya başka hata: tekrar denemenin anlamı yok

                await Task.Delay(2000 * attempt);   // 2sn, 4sn, 6sn
            } while (attempt < maxAttempts);

            if (!response.IsSuccessStatusCode)
            {
                string msg = (int)response.StatusCode switch
                {
                    429 => "API kotası doldu, biraz bekleyip tekrar deneyin.",
                    503 => "Gemini şu an çok yoğun, biraz sonra tekrar deneyin.",
                    400 or 401 or 403 => "API key geçersiz.",
                    404 => "Model bulunamadı, model adını kontrol edin.",
                    _ => $"Gemini hata döndürdü ({(int)response.StatusCode})."
                };
                HttpContext.Session.SetString("GeminiResult", msg);
                HttpContext.Session.SetString("GeminiIsError", "1");
                return RedirectToPage("/Result");
            }

            string resultText = "Cevap alınamadı.";
            try
            {
                using var doc = JsonDocument.Parse(responseString);
                if (doc.RootElement.TryGetProperty("candidates", out var candidates) &&
                    candidates.GetArrayLength() > 0 &&
                    candidates[0].TryGetProperty("content", out var c) &&
                    c.TryGetProperty("parts", out var parts) &&
                    parts.GetArrayLength() > 0 &&
                    parts[0].TryGetProperty("text", out var text))
                {
                    resultText = text.GetString() ?? resultText;
                }
            }
            catch (JsonException) { }

            bool ok = resultText != "Cevap alınamadı.";
            HttpContext.Session.SetString("GeminiResult", resultText);
            HttpContext.Session.SetString("GeminiIsError", ok ? "0" : "1");
            return RedirectToPage("/Result");
        }
    }
}