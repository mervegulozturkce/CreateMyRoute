// ============================================================
// SearchHistory.cs — arama geçmişi, geri al / yinele (iki MyStack)
// İçindekiler:
//   - Visit, Undo, Redo: geçmişte ilerleme
//   - ToJson / FromJson: oturumda saklamak için JSON'a çevirme
// ============================================================
//aramalrın geçmişini tutar, geri al / yinele işlevselliği sağlar
using System.Text.Json;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Services
{
    // Aramalar arasında geri al / yinele: tarayıcıdaki geri-ileri düğmeleri gibi iki yığınla çalışır.
    //
    //   _undo (geri)      Current      _redo (ileri)
    //   [A, B]      ←      C      →    [D]
    //
    // Geri al: Current ileri yığınına, geri yığınının tepesi Current'a geçer.
    // Yinele:  tersi.
    // Yeni arama: Current geri yığınına girer, ileri yığını silinir (eski "gelecek" artık geçersiz).
    public class SearchHistory
    {
        private readonly MyStack<RouteQuery> _undo = new();
        private readonly MyStack<RouteQuery> _redo = new();

        public RouteQuery? Current { get; private set; }
        public bool CanUndo => !_undo.IsEmpty;
        public bool CanRedo => !_redo.IsEmpty;

        // O(1) (ileri yığınını silmek O(n))
        public void Visit(RouteQuery query)
        {
            if (query == Current)
                return;   // aynı aramayı tekrar yapmak geçmişe yeni kayıt eklemez

            if (Current != null)
                _undo.Push(Current);
            Current = query;
            _redo.Clear();
        }

        // O(1): geri alınacak bir şey yoksa null
        public RouteQuery? Undo()
        {
            if (_undo.IsEmpty)
                return null;

            _redo.Push(Current!);
            Current = _undo.Pop();
            return Current;
        }

        // O(1): yinelenecek bir şey yoksa null
        public RouteQuery? Redo()
        {
            if (_redo.IsEmpty)
                return null;

            _undo.Push(Current!);
            Current = _redo.Pop();
            return Current;
        }

        // Geçmiş her kullanıcının oturumunda (Session) JSON metni olarak saklanır
        public string ToJson() =>
            JsonSerializer.Serialize(new Snapshot(_undo.ToArray(), Current, _redo.ToArray()));

        public static SearchHistory FromJson(string? json)
        {
            var history = new SearchHistory();
            if (string.IsNullOrEmpty(json))
                return history;

            Snapshot? snapshot;
            try
            {
                snapshot = JsonSerializer.Deserialize<Snapshot>(json);
            }
            catch (JsonException)
            {
                return history;   // okunamayan geçmiş (ör. biçimi değişmiş eski kayıt): boş geçmişle devam, sayfa çökmesin
            }
            if (snapshot == null)
                return history;

            foreach (var q in snapshot.Undo)   // alttan üste sırayla geri koy
                history._undo.Push(q);
            history.Current = snapshot.Current;
            foreach (var q in snapshot.Redo)
                history._redo.Push(q);
            return history;
        }

        private record Snapshot(RouteQuery[] Undo, RouteQuery? Current, RouteQuery[] Redo);
    }
}
