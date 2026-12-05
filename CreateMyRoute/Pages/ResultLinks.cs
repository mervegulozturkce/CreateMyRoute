// ============================================================
// ResultLinks.cs — sonuç sayfasının adresini üretir (/Result?from=...&to=...)
// ============================================================
//sonuç sayfasının adresini (/Result?from=...&to=...) üreten küçük yardımcı.
using CreateMyRoute.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace CreateMyRoute.Pages
{
    // Bir aramanın sonuç sayfası adresi: /Result?from=..&to=..&criterion=..&categories=..&places=..
    // Kategori ve yerler tekrar eden parametre olarak gider (form checkbox'larının gönderdiği gibi).
    public static class ResultLinks
    {
        public static string For(RouteQuery q)
        {
            var pairs = new List<KeyValuePair<string, StringValues>>
            {
                new("from", q.From),
                new("to", q.To),
                new("criterion", q.Criterion.ToString())
            };
            if (q.Categories != "")
                pairs.Add(new("categories", q.Categories.Split(',')));
            if (q.Places != "")
                pairs.Add(new("places", q.Places.Split(',')));

            return "/Result" + QueryString.Create(pairs);
        }
    }
}
