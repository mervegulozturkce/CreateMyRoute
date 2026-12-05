// ============================================================
// PathBuilder.cs — algoritmanın bulduğu yolu baştan sona doğru sıraya dizer (MyStack kullanır)
// İçindekiler:
//   - Build (iki sürüm): varıştan geriye 'nereden geldim' kayıtlarını izler, yığına koyar
//   - ToResult: yığından çıkararak rotayı doğru sırayla RouteResult'a yazar
// ============================================================
// rotayı tersten gelebiliriz, stack gerekli
//beşiktaş-> kadıköy ile kaıköy->beşiktaş gibi
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Algorithms
{
    // BFS ve Dijkstra ortak kullanır: "hangi duruma hangi bağlantıyla gelindi" bilgisinden rotayı çıkarır.
    // Varıştan geriye doğru yürürüz, adımlar ters sırada gelir.
    // Yığına atıp geri çekince sıra kendiliğinden düzelir (son giren ilk çıkar).
    public static class PathBuilder
    {
        // BFS için: durum = durak adı
        public static RouteResult Build(Dictionary<string, Connection> cameBy, string from, string to)
        {
            var stack = new MyStack<Connection>();
            string current = to;
            while (current != from)
            {
                var step = cameBy[current];
                stack.Push(step);
                current = step.From;
            }

            return ToResult(stack);
        }

        // Dijkstra için: durum = durak + hat, her durum kendinden önceki durumu da tutar
        public static RouteResult Build(Dictionary<string, (Connection Conn, string PrevKey)> cameBy, string startKey, string endKey)
        {
            var stack = new MyStack<Connection>();
            string current = endKey;
            while (current != startKey)
            {
                var (conn, prevKey) = cameBy[current];
                stack.Push(conn);
                current = prevKey;
            }

            return ToResult(stack);
        }

        private static RouteResult ToResult(MyStack<Connection> stack)
        {
            var result = new RouteResult();
            while (!stack.IsEmpty)
                result.Steps.Add(stack.Pop());
            return result;
        }
    }
}
