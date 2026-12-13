// ============================================================
// AiPlaceLocator.cs — listede olmayan, adres aramasının da bulamadığı yerin konumunu yapay zekâya (Gemini) sorar
// İçindekiler:
//   - FindLocationAsync: yer adı → nokta (enlem, boylam); bulunamazsa null
//   - BuildPrompt, AskAsync, ReadText: kısa istem, istek, cevabı okuma
//   - ParseAnswer: yapay zekânın cevabından koordinatı okur (İstanbul dışı ya da biçimsizse null)
// ============================================================
//Kullanıcı "Nereye" kutusuna "Vadistanbul AVM" yazdı.
//Listemizde böyle bir durak yok, adres araması (Nominatim) da bulamadı.
//Her AVM'yi, hastaneyi, okulu listeye eklemek imkânsız: İstanbul'da on binlerce yer var.
//Gemini İstanbul'u biliyor: "Vadistanbul AVM 41.109, 28.992'de" diyebilir.
//Biz ondan durak adı değil, yerin konumunu istiyoruz. Konum, kullanıcı koordinat yazmış gibi işlenir:
//yakın duraklar ve oraya yürüme süresi kendi kodumuzla (PointAccessService) bulunur, süreye dahil olur.
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CreateMyRoute.DataStructures;

namespace CreateMyRoute.Services
{
    // Yapay zekâ sadece konum söyler; en yakın durağı, yürümeyi ve rotayı yine kendi grafımız ve algoritmalarımız bulur.
    // Konum tahmindir (birkaç yüz metre sapabilir); kullanıcıya not düşülür. API key yoksa hiç çalışmaz.
    public class AiPlaceLocator(IHttpClientFactory httpClientFactory, IConfiguration configuration)
    {
        public const string HttpClientName = "Gemini";

        // Sırayla denenir: ilki yoğunsa (503) ya da kotası dolduysa (429) yedeğe geçilir
        private static readonly string[] Models = { "gemini-3.5-flash-lite", "gemini-3.5-flash" };

        // Aynı yer için AI'a tekrar tekrar sorulmasın: normalize edilmiş ad → bulunan nokta (null = bulunamadı)
        private readonly ConcurrentDictionary<string, MapPoint?> _cache = new();

        // Cevaptaki iki ondalık sayı: "41.10950, 28.99250"
        private static readonly Regex Coordinates = new(@"(\d{1,2}\.\d+)\s*[,;\s]\s*(\d{1,2}\.\d+)", RegexOptions.Compiled);

        private string? ApiKey => configuration["Gemini:ApiKey1"];

        public bool IsEnabled => !string.IsNullOrWhiteSpace(ApiKey);

        // Bulursa yerin noktasını (etiketi yazılan ad), bulamazsa ya da AI'a ulaşılamazsa null döner
        public async Task<MapPoint?> FindLocationAsync(string placeName)
        {
            if (!IsEnabled || string.IsNullOrWhiteSpace(placeName))
                return null;

            string name = placeName.Trim();
            string key = Trie.Normalize(name);
            if (_cache.TryGetValue(key, out var cached))
                return cached;

            string? answer = await AskAsync(BuildPrompt(name));
            MapPoint? point = answer == null ? null : ParseAnswer(answer, name);

            if (answer != null)          // AI cevap verdiyse (bulsa da bulmasa da) sonucu hatırla
                _cache[key] = point;
            return point;
        }

        private static string BuildPrompt(string placeName) =>
            $"""
            İstanbul'daki "{placeName}" yerinin enlem ve boylamı nedir?
            Cümle kurma, açıklama yapma; sadece "enlem, boylam" yaz, örneğin: 41.02570, 29.01352. Bilmiyorsan ya da yer İstanbul'da değilse YOK yaz.
            """;

        // AI'ın cevabından nokta. Örnekler:
        // "41.10950, 28.99250" → nokta, "**41.1095, 28.9925**" → nokta
        // "YOK" → null, "39.92077, 32.85411" (Ankara) → null: İstanbul dışındaki nokta kabul edilmez
        // Etiket yazılan ad olur: rotada "📍 Vadistanbul AVM" görünür
        internal static MapPoint? ParseAnswer(string answer, string placeName)
        {
            var m = Coordinates.Match(answer);
            if (!m.Success)
                return null;
            double lat = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            double lon = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            // Etiket "lat, lon (etiket)" yazısında parantez içinde taşınır: içindeki parantezler okumayı bozmasın
            string label = placeName.Replace('(', ' ').Replace(')', ' ').Trim();
            return MapPoint.InIstanbul(lat, lon) ? new MapPoint(lat, lon, label.Length == 0 ? null : label) : null;
        }

        // Gemini'ye sorar, metin cevabı döner; hata / zaman aşımı / boş cevapta null
        private async Task<string?> AskAsync(string prompt)
        {
            var body = new
            {
                contents = new[] { new { parts = new[] { new { text = prompt } } } },
                generationConfig = new { temperature = 0, maxOutputTokens = 64 }   // cevap tek bir koordinat: uzun cevaba izin verme
            };
            string json = JsonSerializer.Serialize(body);
            var client = httpClientFactory.CreateClient(HttpClientName);

            foreach (var model in Models)
            {
                string url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent";
                try
                {
                    // Anahtar adreste değil başlıkta gider: adresler loglara düşebilir
                    using var request = new HttpRequestMessage(HttpMethod.Post, url)
                    {
                        Content = new StringContent(json, Encoding.UTF8, "application/json")
                    };
                    request.Headers.Add("x-goog-api-key", ApiKey);
                    using var response = await client.SendAsync(request);

                    if (response.StatusCode is System.Net.HttpStatusCode.ServiceUnavailable or System.Net.HttpStatusCode.TooManyRequests)
                        continue;   // model yoğun ya da bu modelin kotası doldu, yedeği dene
                    if (!response.IsSuccessStatusCode)
                        return null;   // key hatalı, kota doldu vb.: AI'sız devam

                    return ReadText(await response.Content.ReadAsStringAsync());
                }
                catch (TaskCanceledException)
                {
                    return null;   // zamanında cevap gelmedi
                }
                catch (HttpRequestException)
                {
                    return null;   // internet yok vb.
                }
            }
            return null;
        }

        // Gemini cevabından candidates[0].content.parts[0].text alanını çıkarır
        private static string? ReadText(string responseJson)
        {
            try
            {
                using var doc = JsonDocument.Parse(responseJson);
                if (doc.RootElement.TryGetProperty("candidates", out var candidates) &&
                    candidates.GetArrayLength() > 0 &&
                    candidates[0].TryGetProperty("content", out var content) &&
                    content.TryGetProperty("parts", out var parts) &&
                    parts.GetArrayLength() > 0 &&
                    parts[0].TryGetProperty("text", out var text))
                {
                    return text.GetString();
                }
            }
            catch (JsonException) { }
            return null;
        }
    }
}
