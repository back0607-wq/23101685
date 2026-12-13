using System;
using System.Collections.Generic;
using UnityEngine;

namespace FireworkStudio.EditorTools
{
    internal static class FireworkLineArtBaker
    {
        const int GridLimit = 320;
        const int SparkLimit = 1500;
        internal const int StrokeLimit = 12000;

        internal static (Vector2[] points, Color32[] colors, FireworkImageOutline.StrokeSegment[] strokes) Bake(
            (Color32[] pixels, int width, int height) source,
            (Color32[] pixels, int width, int height) lineArt)
        {
            float sourceAspect = source.width / (float)source.height;
            float lineArtAspect = lineArt.width / (float)lineArt.height;
            if (Mathf.Abs(sourceAspect / lineArtAspect - 1f) > .005f)
                throw new InvalidOperationException("The line-art PNG must use the same crop and aspect ratio as the color PNG.");

            bool useAlpha = Array.Exists(lineArt.pixels, pixel => pixel.a < 128);
            int borderSum = 0, borderCount = 0;
            if (!useAlpha)
            {
                for (int y = 0; y < lineArt.height; y++)
                for (int x = 0; x < lineArt.width; x++)
                {
                    if (x != 0 && y != 0 && x != lineArt.width - 1 && y != lineArt.height - 1) continue;
                    borderSum += Luma(lineArt.pixels[y * lineArt.width + x]);
                    borderCount++;
                }
            }
            bool lightBackground = borderSum >= borderCount * 128;
            float scale = Mathf.Min(1f, GridLimit / (float)Mathf.Max(lineArt.width, lineArt.height));
            int columns = Mathf.Max(1, Mathf.RoundToInt(lineArt.width * scale));
            int rows = Mathf.Max(1, Mathf.RoundToInt(lineArt.height * scale));
            int stride = columns + 2;
            var mask = new bool[stride * (rows + 2)];
            var strokeOpacity = new byte[mask.Length];
            for (int y = 0; y < lineArt.height; y++)
            for (int x = 0; x < lineArt.width; x++)
            {
                Color32 pixel = lineArt.pixels[y * lineArt.width + x];
                bool ink = useAlpha ? pixel.a >= 64 : (Luma(pixel) < 128) == lightBackground;
                if (!ink) continue;
                int cell = (y * rows / lineArt.height + 1) * stride + x * columns / lineArt.width + 1;
                mask[cell] = true;
                strokeOpacity[cell] = useAlpha ? Math.Max(pixel.a, strokeOpacity[cell]) : (byte)255;
            }

            Thin(mask, stride);
            var stroke = new List<(Vector2 point, byte opacity)>();
            var min = new Vector2(columns, rows);
            var max = Vector2.zero;
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++)
            {
                int cell = (y + 1) * stride + x + 1;
                if (!mask[cell]) continue;
                Vector2 point = new Vector2(x + .5f, y + .5f);
                stroke.Add((point, strokeOpacity[cell]));
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }

            if (stroke.Count < 8)
                throw new InvalidOperationException("No usable strokes found. Use dark lines on white or visible strokes on transparency.");

            float extent = Mathf.Max(max.x - min.x, max.y - min.y);
            Vector2 centre = (min + max) * .5f;
            Color32 SampleColor(Vector2 point, byte opacity)
            {
                int x = Mathf.Min(source.width - 1, (int)(point.x * source.width / columns));
                int y = Mathf.Min(source.height - 1, (int)(point.y * source.height / rows));
                Color32 color = source.pixels[y * source.width + x];
                color.a = opacity;
                return color;
            }

            int pointCount = Mathf.Min(SparkLimit, stroke.Count);
            var points = new Vector2[pointCount];
            var colors = new Color32[pointCount];
            for (int i = 0; i < pointCount; i++)
            {
                var (point, opacity) = stroke[i * stroke.Count / pointCount];
                points[i] = (point - centre) / extent;
                colors[i] = SampleColor(point, opacity);
            }

            var strokes = BuildStrokeSegments(mask, columns, rows, stride, centre, extent,
                (point, cell) => SampleColor(point, strokeOpacity[cell]));
            return (points, colors, strokes);
        }

        internal static FireworkImageOutline.StrokeSegment[] BuildStrokeSegments(bool[] mask, int columns, int rows,
            int stride, Vector2 centre, float extent, Func<Vector2, int, Color32> sample, int padding = 1, float cellOffset = .5f)
        {
            var links = new List<(int start, int end)>();
            var neighbors = new (int first, int second, int count)[mask.Length];
            var positions = new Vector2[mask.Length];
            var strokeColors = new Color32[mask.Length];
            void AddNeighbor(int cell, int neighbor)
            {
                ref var node = ref neighbors[cell];
                if (node.count == 0) node.first = neighbor;
                if (node.count == 1) node.second = neighbor;
                node.count++;
            }
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++)
            {
                int cell = (y + padding) * stride + x + padding;
                if (!mask[cell]) continue;
                var start = new Vector2(x + cellOffset, y + cellOffset);
                positions[cell] = start;
                strokeColors[cell] = sample(start, cell);
                bool right = x + 1 < columns && mask[cell + 1];
                bool up = y + 1 < rows && mask[cell + stride];
                void Connect(int dx, int dy)
                {
                    int end = cell + dx + dy * stride;
                    links.Add((cell, end));
                    AddNeighbor(cell, end);
                    AddNeighbor(end, cell);
                }

                if (right) Connect(1, 0);
                if (up) Connect(0, 1);
                if (!up && y + 1 < rows)
                {
                    // A diagonal only bridges a stroke when there is no orthogonal corner to follow.
                    if (x + 1 < columns && !right && mask[cell + stride + 1]) Connect(1, 1);
                    if (x > 0 && !mask[cell - 1] && mask[cell + stride - 1]) Connect(-1, 1);
                }
                if (links.Count > StrokeLimit) return Array.Empty<FireworkImageOutline.StrokeSegment>();
            }

            // Relax only the middle of a stroke. Fixed endpoints and junctions preserve gaps and joins.
            var smoothed = new Vector2[positions.Length];
            for (int pass = 0; pass < 3; pass++)
            {
                for (int i = 0; i < positions.Length; i++)
                {
                    var (first, second, count) = neighbors[i];
                    smoothed[i] = count == 2
                        ? Vector2.Lerp(positions[i], (positions[first] + positions[second]) * .5f, .44f)
                        : positions[i];
                }
                (positions, smoothed) = (smoothed, positions);
            }

            var segments = new FireworkImageOutline.StrokeSegment[links.Count];
            for (int i = 0; i < links.Count; i++)
            {
                var (start, end) = links[i];
                segments[i] = new FireworkImageOutline.StrokeSegment((positions[start] - centre) / extent,
                    (positions[end] - centre) / extent, strokeColors[start], strokeColors[end]);
            }
            return segments;
        }

        static int Luma(Color32 color) => (54 * color.r + 183 * color.g + 19 * color.b) >> 8;

        static void Thin(bool[] mask, int stride)
        {
            // Zhang–Suen thinning removes outer pixels in two passes while preserving junctions.
            int[] neighbors = { stride, stride + 1, 1, 1 - stride, -stride, -stride - 1, -1, stride - 1 };
            var remove = new List<int>();
            bool changed;
            do
            {
                changed = false;
                for (int pass = 0; pass < 2; pass++)
                {
                    remove.Clear();
                    for (int i = stride + 1; i < mask.Length - stride - 1; i++)
                    {
                        if (!mask[i]) continue;
                        int active = 0, transitions = 0;
                        for (int j = 0; j < neighbors.Length; j++)
                        {
                            bool current = mask[i + neighbors[j]];
                            if (current) active++;
                            if (!current && mask[i + neighbors[(j + 1) % neighbors.Length]]) transitions++;
                        }
                        if (active < 2 || active > 6 || transitions != 1) continue;

                        bool north = mask[i + stride], east = mask[i + 1], south = mask[i - stride], west = mask[i - 1];
                        bool keep = pass == 0 ? (north && east && south) || (east && south && west)
                            : (north && east && west) || (north && south && west);
                        if (!keep) remove.Add(i);
                    }
                    foreach (int i in remove) mask[i] = false;
                    changed |= remove.Count > 0;
                }
            } while (changed);
        }
    }
}
