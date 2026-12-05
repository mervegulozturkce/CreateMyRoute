// ============================================================
// RouteQuery.cs — bir aramanın bilgileri
// İçindekiler:
//   - nereden, nereye, ölçüt, gezi kategorileri, seçilen yerler
// ============================================================
//Kullanıcının yaptığı bir aramanın bilgilerini bir arada tutuyor:
//nereden, nereye, hangi sıralama, hangi gezi yerleri.
namespace CreateMyRoute.Models
{
    // Kullanıcının yaptığı bir arama: nereden, nereye, hangi ölçüte göre,
    // gezmek istediği kategoriler ve uğramak istediği yerler (virgülle ayrılmış; record eşitliği metinle kolay)
    public record RouteQuery(string From, string To, RouteCriterion Criterion, string Categories = "", string Places = "");
}
