using Engine;
using System;
using System.Collections.Generic;

namespace Trancity
{
    // Store original indices so ties (switches, overlapping models) keep map order.
    internal sealed class MapGrid
    {
        private readonly double size;
        private readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>();
        private readonly List<int> large = new List<int>();

        internal MapGrid(double size) { this.size = size; }
        private int Cell(double value) => (int)Math.Floor(value / size);
        private static long Key(int x, int y) => ((long)x << 32) | (uint)y;

        internal void Add(int index, DoublePoint p, double radius = 0)
        {
            if (!(radius >= 0 && radius <= size * 8)) { large.Add(index); return; }
            int x0 = Cell(p.x - radius), y0 = Cell(p.y - radius);
            int x1 = Cell(p.x + radius), y1 = Cell(p.y + radius);
            for (long x = x0; x <= x1; x++)
            for (long y = y0; y <= y1; y++)
            {
                long key = Key((int)x, (int)y);
                if (!cells.TryGetValue(key, out var bucket)) cells.Add(key, bucket = new List<int>());
                if (bucket.Count == 0 || bucket[bucket.Count - 1] != index) bucket.Add(index);
            }
        }

        internal void Collect(List<int> result, DoublePoint p, double radius)
        {
            result.AddRange(large);
            int x1 = Cell(p.x + radius), y1 = Cell(p.y + radius);
            for (long x = Cell(p.x - radius); x <= x1; x++)
            for (long y = Cell(p.y - radius); y <= y1; y++)
                if (cells.TryGetValue(Key((int)x, (int)y), out var bucket)) result.AddRange(bucket);
        }

        internal static void Unique(List<int> items)
        {
            items.Sort();
            int n = 0;
            for (int i = 0; i < items.Count; i++)
                if (n == 0 || items[i] != items[n - 1]) items[n++] = items[i];
            items.RemoveRange(n, items.Count - n);
        }

        internal static void Connect(Road[] roads, Road[] changed = null)
        {
            var grid = new MapGrid(0.1);
            for (int i = 0; i < roads.Length; i++)
            {
                if (roads[i] == null) continue;
                grid.Add(i, roads[i].концы[0]);
                grid.Add(i, roads[i].концы[1]);
            }
            var targets = new List<int>();
            if (changed == null)
            {
                for (int i = 0; i < roads.Length; i++)
                    if (roads[i] != null) targets.Add(i);
            }
            else
            {
                // Removed segments still carry the endpoints of their former neighbours.
                foreach (var road in changed)
                {
                    grid.Collect(targets, road.концы[0], 0.01);
                    grid.Collect(targets, road.концы[1], 0.01);
                }
                Unique(targets);
            }
            var candidates = new List<int>();
            foreach (int i in targets)
            {
                var road = roads[i];
                candidates.Clear();
                grid.Collect(candidates, road.концы[0], 0.01);
                grid.Collect(candidates, road.концы[1], 0.01);
                Unique(candidates);
                var neighbours = new Road[candidates.Count];
                for (int j = 0; j < neighbours.Length; j++) neighbours[j] = roads[candidates[j]];
                road.ОбновитьСледующиеДороги(neighbours);
            }
        }
    }
}

