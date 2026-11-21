//graf kulandım
using CreateMyRoute.Models;

namespace CreateMyRoute.DataStructures
{
    // Yönsüz graf: her durak için o duraktan çıkan bağlantıların listesi (komşuluk listesi)
    public class Graph
    {
        private readonly Dictionary<string, List<Connection>> _adjacency = new();

        public int StopCount => _adjacency.Count;
        public int ConnectionCount { get; private set; }
        public IEnumerable<string> Stops => _adjacency.Keys;

        public void AddStop(string name)
        {
            if (!_adjacency.ContainsKey(name))
                _adjacency[name] = new List<Connection>();
        }

        // CSV'deki tek satır iki yönlü eklenir: A→B ve B→A
        public void AddConnection(Connection c)
        {
            if (!_adjacency.ContainsKey(c.From) || !_adjacency.ContainsKey(c.To))
                throw new ArgumentException($"Bilinmeyen durak: {c.From} - {c.To}");

            _adjacency[c.From].Add(c);
            _adjacency[c.To].Add(new Connection
            {
                From = c.To,
                To = c.From,
                Vehicle = c.Vehicle,
                Line = c.Line,
                DurationMin = c.DurationMin
            });
            ConnectionCount++;
        }

        public bool HasStop(string name) => _adjacency.ContainsKey(name);

        public List<Connection> GetNeighbors(string stop) =>
            _adjacency.TryGetValue(stop, out var list) ? list : new List<Connection>();
    }
}