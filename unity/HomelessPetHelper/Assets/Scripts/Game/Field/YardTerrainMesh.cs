using System;
using System.Collections.Generic;
using HomelessPetHelper.Modules.Approach;
using UnityEngine;
using UnityEngine.UI;

namespace HomelessPetHelper.Game.Field
{
    /// <summary>Static 2.5D surface in field coordinates, rendered behind the battle and prop meshes.</summary>
    internal sealed class YardTerrainMesh
    {
        private readonly List<(Vector2 point, Color32 color)> _vertices =
            new List<(Vector2 point, Color32 color)>();
        private readonly List<int> _triangles = new List<int>();
        private readonly float _width, _height;
        private readonly Rect _grid;
        private readonly Vector2 _stride;
        private readonly ApproachTemplate _template;
        private readonly System.Random _scatter = new System.Random(910);
        private static Color32 Ink(byte r, byte g, byte b, byte a = 255) => new Color32(r, g, b, a);

        internal YardTerrainMesh(OutingFieldLayout layout)
        {
            _width = layout.Width;
            _height = layout.Height;
            _grid = layout.Grid;
            _template = layout.Opening.Get(ApproachMode.Cleanup);
            _stride = new Vector2(_grid.width / _template.Columns, _grid.height / _template.Rows);
            DrawGrass();
            DrawPaving();
            ScatterPebbles();
            DrawBeds();
            DressPerimeter();
            var gate = layout.CellPoint(_template.Entrance);
            Rectangle(new Rect(gate.x - 20, _grid.yMax - 5, 40, 13), 4, 2, Ink(201, 157, 112), Ink(141, 102, 77));
        }

        private void ScatterPebbles()
        {
            for (int y = 0; y < _template.Rows; y++)
            for (int x = 0; x < _template.Columns; x++)
            {
                if (Tile(x, y) != '.') continue;
                var cell = ProjectCellCorner(new Vector2Int(x, y));
                for (int i = 0; i < 4; i++)
                {
                    var at = cell + new Vector2(8 + Sample() * (_stride.x - 16), 8 + Sample() * (_stride.y - 16));
                    Oval(at, 2.1f + Sample() * 2.4f, 1.25f + Sample(),
                        i % 3 == 0 ? Ink(185, 153, 117, 156) : Ink(250, 231, 194, 178));
                }
            }
        }

        private void DressPerimeter()
        {
            Fence(_grid.xMin - 5, _grid.yMin - 41);
            Fence(_grid.xMax - 38, _grid.yMin - 41);
            Fence(_grid.xMax - 38, _grid.yMax + 27);
            for (int i = 0; i < 3; i++)
            {
                float y = _grid.yMin + 75 + i * 83;
                float x = i % 2 == 0 ? _grid.xMin + 4 : _grid.xMax - 2;
                var at = new Vector2(x, y);
                Oval(at + new Vector2(1, 5), 7, 3, Ink(109, 121, 89, 115));
                Quad(at + new Vector2(-6, -2), at + new Vector2(6, -2), at + new Vector2(4, 4),
                    at + new Vector2(-4, 4), Ink(183, 111, 86));
                Oval(at + new Vector2(0, -2), 6.5f, 3, Ink(220, 153, 114));
                Oval(at + new Vector2(0, -3), 4, 1.8f, Ink(107, 113, 69));
                Oval(at + new Vector2(-2, -6), 2, 2.5f, Ink(249, 216, 143));
                Oval(at + new Vector2(2, -7), 2, 2, Ink(247, 192, 169));
            }
        }

        private void Fence(float x, float y)
        {
            Rectangle(new Rect(x - 2, y + 3, 43, 5), 1.5f, 2, Ink(166, 116, 82), Ink(132, 99, 74));
            for (int i = 0; i < 5; i++)
                Rectangle(new Rect(x + i * 8, y - 4, 5, 17), 2.4f, 1, Ink(232, 193, 147), Ink(169, 122, 88));
        }

        private void DrawGrass()
        {
            const float margin = OutingGroundImage.GrassMargin;
            var ground = new Rect(0, -margin, _width, _height + 2 * margin);
            var lawn = Ink(174, 190, 144);
            Quad(ground.min, new Vector2(ground.xMax, ground.yMin), ground.max,
                new Vector2(ground.xMin, ground.yMax), lawn);
            for (int i = 0; i < 710; i++)
            {
                var point = new Vector2(Sample() * ground.width, ground.yMin + Sample() * ground.height);
                var tip = point + new Vector2(1 + Sample() * 3, -1 - Sample() * 3);
                Triangle(point - Vector2.right, point + Vector2.right, tip,
                    i % 3 == 0 ? Ink(127, 154, 106, 95) : Ink(220, 225, 179, 115));
            }
        }

        private char Tile(int x, int y) => x < 0 || y < 0 || x >= _template.Columns || y >= _template.Rows
            ? '#' : _template.Terrain(y * _template.Columns + x);

        private bool PlantingStrip(int x, int y) => x > 1 && x < _template.Columns - 2 &&
            Tile(x, y) == '#' && Tile(x - 1, y) == '.' && Tile(x + 1, y) == '.';

        private bool Paved(int x, int y) => Tile(x, y) == '.' || PlantingStrip(x, y);

        private Vector2 ProjectCellCorner(Vector2Int point) => _grid.min + Vector2.Scale(_stride, (Vector2)point);

        private void DrawPaving()
        {
            var edges = new Dictionary<Vector2Int, Vector2Int>();
            for (int y = 0; y < _template.Rows; y++)
            for (int x = 0; x < _template.Columns; x++)
            {
                if (!Paved(x, y)) continue;
                var nw = new Vector2Int(x, y);
                var ne = new Vector2Int(x + 1, y);
                var se = new Vector2Int(x + 1, y + 1);
                var sw = new Vector2Int(x, y + 1);
                if (!Paved(x, y - 1)) edges.Add(nw, ne);
                if (!Paved(x + 1, y)) edges.Add(ne, se);
                if (!Paved(x, y + 1)) edges.Add(se, sw);
                if (!Paved(x - 1, y)) edges.Add(sw, nw);
            }
            while (edges.Count > 0)
            {
                var keys = edges.Keys.GetEnumerator();
                keys.MoveNext();
                var cursor = keys.Current;
                var corners = new List<Vector2>();
                while (edges.TryGetValue(cursor, out var next))
                {
                    corners.Add(ProjectCellCorner(cursor));
                    edges.Remove(cursor);
                    cursor = next;
                }
                var rim = Round(corners, 10);
                Surface(rim, 4, Ink(230, 210, 175), Ink(162, 128, 98));
                RimLine(rim, 1.7f, Ink(249, 231, 192));
            }
        }

        private void DrawBeds()
        {
            for (int x = 1; x < _template.Columns - 1; x++)
            for (int first = 0; first < _template.Rows; first++)
            {
                if (!PlantingStrip(x, first)) continue;
                int end = first + 1;
                while (PlantingStrip(x, end)) end++;
                var top = ProjectCellCorner(new Vector2Int(x, first));
                var bounds = new Rect(top.x + 1, top.y + 1, _stride.x - 2, (end - first) * _stride.y - 11);
                Rectangle(bounds, 14, 9, Ink(221, 164, 122), Ink(151, 96, 77));
                RimLine(RoundedRect(bounds, 14), 2, Ink(247, 202, 154));
                var planting = Rect.MinMaxRect(bounds.xMin + 4, bounds.yMin + 4, bounds.xMax - 4, bounds.yMax - 4);
                Rectangle(planting, 10, 0, Ink(131, 156, 92), default);
                DecorateBed(planting, x);
                first = end - 1;
            }
        }

        private void DecorateBed(Rect bed, int strip)
        {
            var cream = Ink(252, 223, 152);
            var blush = Ink(237, 177, 162);
            for (float y = bed.yMin + 12; y < bed.yMax - 8; y += 9 + 6 * Sample())
            {
                float x = bed.xMin + bed.width * (.27f + .46f * Sample());
                var at = new Vector2(x, y);
                Oval(at + new Vector2(-3, 2), 3, 1.5f, Ink(161, 181, 113));
                Oval(at + new Vector2(3, 1), 2.5f, 1, Ink(102, 133, 78));
                if (Sample() < .19f) continue;
                Color32 petal = (strip < 3) == (Sample() < .7f) ? blush : cream;
                for (int step = 0; step < 5; step++)
                    Oval(at + Direction(step, 5) * 2, 1.6f, 1.6f, petal);
                Oval(at, 1.1f, 1.1f, Ink(216, 158, 74));
            }
        }

        private float Sample() => (float)_scatter.NextDouble();

        private static List<Vector2> Round(List<Vector2> corners, float radius)
        {
            var result = new List<Vector2>(corners.Count * 5);
            for (int i = 0; i < corners.Count; i++)
            {
                var p = corners[i];
                var before = corners[(i + corners.Count - 1) % corners.Count] - p;
                var after = corners[(i + 1) % corners.Count] - p;
                if (Mathf.Abs(Cross(before, after)) < .001f) continue;
                var a = p + before.normalized * Mathf.Min(radius, before.magnitude * .45f);
                var b = p + after.normalized * Mathf.Min(radius, after.magnitude * .45f);
                for (int s = 0; s <= 5; s++)
                {
                    float t = s / 5f;
                    result.Add(Vector2.Lerp(Vector2.Lerp(a, p, t), Vector2.Lerp(p, b, t), t));
                }
            }
            return result;
        }

        private static List<Vector2> RoundedRect(Rect box, float radius) => Round(new List<Vector2>
        {
            box.min, new Vector2(box.xMax, box.yMin), box.max, new Vector2(box.xMin, box.yMax)
        }, radius);

        private void Rectangle(Rect box, float radius, float depth, Color32 top, Color32 side) =>
            Surface(RoundedRect(box, radius), depth, top, side);

        private void Surface(List<Vector2> rim, float depth, Color32 top, Color32 side)
        {
            var down = Vector2.up * depth;
            for (int i = 0; depth > 0 && i < rim.Count; i++)
            {
                var a = rim[i]; var b = rim[(i + 1) % rim.Count];
                if (b.x >= a.x) continue;
                float facing = Mathf.Clamp01((a.x - b.x) / (b - a).magnitude);
                Color32 wall = Color.Lerp(side, (Color)side * new Color(.81f, .81f, .81f, 1), facing * .24f);
                Quad(a, b, b + down, a + down, wall);
            }
            Fill(rim, top);
        }

        private void RimLine(List<Vector2> rim, float width, Color32 color)
        {
            for (int i = 0; i < rim.Count; i++)
            {
                var a = rim[i]; var b = rim[(i + 1) % rim.Count];
                var n = Vector2.Perpendicular(b - a).normalized * (width / 2);
                Quad(a - n, b - n, b + n, a + n, color);
            }
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        // Ear clipping runs once on the small rounded continuous polygon, not on canvas rebuilds.
        private void Fill(List<Vector2> rim, Color32 color)
        {
            int start = _vertices.Count;
            var nodes = new List<int>(rim.Count);
            for (int i = 0; i < rim.Count; i++) { nodes.Add(i); _vertices.Add((rim[i], color)); }
            while (nodes.Count > 2)
            {
                int ear = FindEar(rim, nodes);
                if (ear < 0) throw new InvalidOperationException("Yard terrain contains a non-simple outline.");
                _triangles.Add(start + nodes[(ear + nodes.Count - 1) % nodes.Count]);
                _triangles.Add(start + nodes[ear]);
                _triangles.Add(start + nodes[(ear + 1) % nodes.Count]);
                nodes.RemoveAt(ear);
            }
        }

        private static int FindEar(List<Vector2> points, List<int> nodes)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                int previous = nodes[(i + nodes.Count - 1) % nodes.Count];
                int current = nodes[i], next = nodes[(i + 1) % nodes.Count];
                var a = points[previous]; var b = points[current]; var c = points[next];
                if (Cross(b - a, c - a) <= .00001f) continue;
                bool overlaps = false;
                foreach (int index in nodes)
                {
                    if (index == previous || index == current || index == next) continue;
                    var p = points[index];
                    if (Cross(b - a, p - a) < 0 || Cross(c - b, p - b) < 0 || Cross(a - c, p - c) < 0) continue;
                    overlaps = true;
                    break;
                }
                if (!overlaps) return i;
            }
            return -1;
        }

        private void Oval(Vector2 center, float rx, float ry, Color32 color)
        {
            for (int i = 0; i < 8; i++)
                Triangle(center, center + Vector2.Scale(Direction(i, 8), new Vector2(rx, ry)),
                    center + Vector2.Scale(Direction(i + 1, 8), new Vector2(rx, ry)), color);
        }

        private static Vector2 Direction(int step, int count)
        {
            float radians = step * (2 * Mathf.PI / count);
            return new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
        }

        private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color)
        {
            Triangle(a, b, c, color);
            Triangle(a, c, d, color);
        }

        private void Triangle(Vector2 a, Vector2 b, Vector2 c, Color32 color)
        {
            int first = _vertices.Count;
            _vertices.Add((a, color)); _vertices.Add((b, color)); _vertices.Add((c, color));
            _triangles.Add(first); _triangles.Add(first + 1); _triangles.Add(first + 2);
        }

        internal void Draw(VertexHelper mesh, Rect rect, Color tint)
        {
            mesh.Clear();
            const float margin = OutingGroundImage.GrassMargin;
            foreach (var vertex in _vertices)
            {
                float x = Mathf.LerpUnclamped(rect.xMin, rect.xMax, vertex.point.x / _width);
                float y = Mathf.LerpUnclamped(rect.yMax, rect.yMin, (vertex.point.y + margin) / (_height + 2 * margin));
                mesh.AddVert(new Vector3(x, y, 0), vertex.color * tint, Vector2.zero);
            }
            for (int i = 0; i < _triangles.Count; i += 3)
                mesh.AddTriangle(_triangles[i], _triangles[i + 1], _triangles[i + 2]);
        }
    }
}
