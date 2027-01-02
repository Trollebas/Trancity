using Common;
using Engine;
using System;

namespace Trancity
{
    public partial class Editor
    {
        private sealed class WireLookup
        {
            internal Контактный_провод[] CrossingCandidates(Контактный_провод[] wires, Контактный_провод[] added, int count)
            {
                var center = (added[0].начало + added[0].конец) / 2;
                double radius = 0;
                for (int i = 0; i < count; i++)
                {
                    radius = Math.Max(radius, (added[i].начало - center).Modulus);
                    radius = Math.Max(radius, (added[i].конец - center).Modulus);
                }
                if (!(radius < 128)) return wires;
                var indices = Find(wires, center, radius + 0.01, false);
                var result = new Контактный_провод[indices.Count];
                for (int i = 0; i < result.Length; i++) result[i] = wires[indices[i]];
                return result;
            }

            private Контактный_провод[] source;
            private MapGrid grid;
            private readonly System.Collections.Generic.List<int> hits = new System.Collections.Generic.List<int>();

            internal System.Collections.Generic.List<int> Find(Контактный_провод[] wires, DoublePoint cursor, double radius, bool pairs)
            {
                if (source != wires)
                {
                    grid = new MapGrid(16);
                    for (int i = 0; i < wires.Length; i++)
                    {
                        var w = wires[i];
                        if (w == null) continue;
                        grid.Add(i, (w.начало + w.конец) / 2, (w.конец - w.начало).Modulus / 2);
                        if (i % 2 == 0 && i + 1 < wires.Length && wires[i + 1] != null)
                        {
                            grid.Add(i, (w.начало + w.конец + wires[i + 1].начало + wires[i + 1].конец) / 4);
                            grid.Add(i, (w.начало + wires[i + 1].начало) / 2);
                            grid.Add(i, (w.конец + wires[i + 1].конец) / 2);
                        }
                    }
                    source = wires;
                }
                hits.Clear();
                grid.Collect(hits, cursor, radius);
                if (pairs)
                    for (int j = 0; j < hits.Count; j++) hits[j] &= ~1;
                MapGrid.Unique(hits);
                return hits;
            }
        }

        private readonly WireLookup trolleyLookup = new WireLookup();
        private readonly WireLookup tramLookup = new WireLookup();
        private int _lastWireEnd;


        private static void RotateWire(Строящиеся_провода line, double delta)
        {
            if (line.стадия == Стадия_стоительства.Нет)
            {
                line.направление = WrapAngle(line.направление + delta);
                line.направления[0] = line.направления[1] = line.направление;
                return;
            }
            // Стык задаётся биссектрисой. Не даём касательной пересечь полюс tan.
            int end = line.стадия == Стадия_стоительства.Первый_конец ? 0 : 1;
            double turn = WrapAngle(line.направления[end] - line.направление) + delta / 2;
            line.направления[end] = line.направление + Math.Max(-Math.PI / 4, Math.Min(Math.PI / 4, turn));
        }

        // Возвращает индекс подвижного конца. К началу существующей секции
        // подводим конец новой, к концу — начало. Порядок пары сохраняется.
        private int PositionWire(Строящиеся_провода line, Контактный_провод[] wires,
            DoublePoint cursor, DoublePoint free, double scale, bool straight, bool reverse = false)
        {
            bool tram = line is Строящиеся_трамвайные_провода;
            bool first = line.стадия == Стадия_стоительства.Нет;
            int moving = line.стадия == Стадия_стоительства.Второй_конец ? 1 : 0;
            int step = tram ? 1 : 2;
            double radius = Math.Min(4, 12 / Math.Max(1, scale));
            // Добавляем допуск только для уже захваченного конца до первого щелчка.
            double release = radius + 5 / Math.Max(1, scale);
            double best = radius * radius;
            int found = -1;
            DoublePoint center = default;
            foreach (int i in (tram ? tramLookup : trolleyLookup).Find(wires, cursor, release, !tram))
            {
                if (i + step > wires.Length) continue;
                var a = wires[i];
                var b = wires[i + step - 1];
                if (a == null || b == null || a == line.провода[0]) continue;
                for (int end = 0; end < 2; end++)
                {
                    if (!first && end == moving) continue;
                    if (first && end != (reverse ? 0 : 1)) continue;
                    var point = end == 0 ? (a.начало + b.начало) / 2 : (a.конец + b.конец) / 2;
                    var delta = point - cursor;
                    double d = delta.x * delta.x + delta.y * delta.y;
                    // На крупном масштабе курсор может быть прямо на одном из проводов пары.
                    if (!tram)
                    {
                        var da = (end == 0 ? a.начало : a.конец) - cursor;
                        var db = (end == 0 ? b.начало : b.конец) - cursor;
                        d = Math.Min(d, Math.Min(da.x * da.x + da.y * da.y, db.x * db.x + db.y * db.y));
                    }
                    bool retain = first && line.previewReverse == reverse && line.previewSnap == a;
                    if (retain && d <= release * release) d *= (radius * radius) / (release * release);
                    if (d >= best || (!first && (line.концы[1 - moving] - point).Modulus < 1)) continue;
                    if (!first)
                    {
                        var span = point - line.концы[1 - moving];
                        var axis = new DoublePoint(line.направление);
                        if ((span.x * axis.x + span.y * axis.y) * (moving == 0 ? -1 : 1) <= 0) continue;
                    }
                    best = d;
                    found = i;
                    moving = 1 - end;
                    center = point;
                }
            }

            line.previewSnap = first && found >= 0 ? wires[found] : null;
            line.previewReverse = reverse;
            if (first) { line.начало = null; line.конец = null; }
            if (found >= 0)
            {
                var points = new DoublePoint[step];
                for (int j = 0; j < step; j++)
                    points[j] = moving == 0 ? wires[found + j].конец : wires[found + j].начало;
                if (moving == 0) line.начало = points;
                else line.конец = points;
                line.концы[moving] = center;
                line.высота[moving] = wires[found].высота[1 - moving];
                double angle = wires[found].направление;
                if (!tram) angle = (points[1] - points[0]).Angle - Math.PI / 2;
                line.направления[moving] = angle;
                if (first)
                {
                    if (!tram && Math.Abs((points[1] - points[0]).Modulus - Контактный_провод.расстояние_между_проводами) > 0.001)
                        angle = 2 * angle - wires[found].направление;
                    line.направление = line.направления[1 - moving] = WrapAngle(angle);
                    line.высота[1 - moving] = line.высота[moving];
                }
            }
            else if (first)
            {
                moving = reverse ? 1 : 0;
                line.концы[moving] = free;
                line.направления[0] = line.направления[1] = line.направление;
            }
            else
            {
                if (moving == 0) line.начало = null;
                else line.конец = null;

                var anchor = line.концы[1 - moving];
                var axis = new DoublePoint(line.направление + (moving == 0 ? Math.PI : 0));
                var offset = free - anchor;
                offset.Divide(ref axis);
                if (straight) offset.y = 0;
                offset.x = Math.Max(1, offset.x);
                offset.Multyply(ref axis);
                line.концы[moving] = anchor + offset;
            }
            if (first)
                line.концы[1 - moving] = line.концы[moving] + new DoublePoint(line.направление) * (moving == 0 ? 20.0 : -20.0);
            line.previewStart = WrapAngle(2 * line.направления[0] - line.направление);
            line.previewEnd = WrapAngle(2 * line.направления[1] - line.направление);
            return moving;
        }
    }
}
