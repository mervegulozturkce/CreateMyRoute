namespace CreateMyRoute.Models
{
    // Kullanıcının yaptığı bir arama: nereden, nereye, hangi ölçüte göre
    public record RouteQuery(string From, string To, RouteCriterion Criterion)
    {
        public override string ToString() => $"{From} → {To} ({Criterion})";
    }
}
