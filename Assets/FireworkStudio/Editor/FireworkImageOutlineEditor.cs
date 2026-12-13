using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FireworkStudio.EditorTools
{
    [CustomEditor(typeof(FireworkImageOutline))]
    public sealed class FireworkImageOutlineEditor : UnityEditor.Editor
    {
        const string CreateMenu = "Assets/Firework Studio/Create Image Outline from PNG";
        const int GridLimit = 192;
        const int SparkLimit = 420;
        const int DetailLimit = 900;
        const int InputLimit = 4096;
        string bakeError;

        [MenuItem(CreateMenu, true)]
        static bool CanCreate() => Selection.activeObject is Texture2D &&
            AssetDatabase.GetAssetPath(Selection.activeObject).EndsWith(".png", StringComparison.OrdinalIgnoreCase);

        [MenuItem(CreateMenu)]
        static void Create()
        {
            try
            {
                var pattern = GetOrCreate((Texture2D)Selection.activeObject);
                Selection.activeObject = pattern;
                EditorGUIUtility.PingObject(pattern);
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException)
            {
                EditorUtility.DisplayDialog("Image Outline", exception.Message, "OK");
            }
        }

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var outline = (FireworkImageOutline)target;
            if (!outline.IsBaked) return;

            if (outline.SourcePng != null)
            {
                EditorGUILayout.LabelField("Color source", outline.SourcePng.name);
                if (GUILayout.Button(outline.LineArtPng != null ? "Bake Line Art" : "Bake Illustration Lines"))
                    BakeFromInspector(outline, true);
                if (outline.IllustrationLines && GUILayout.Button("Bake Silhouette"))
                    BakeFromInspector(outline, false);
            }
            if (!string.IsNullOrEmpty(bakeError)) EditorGUILayout.HelpBox(bakeError, MessageType.Warning);
            EditorGUILayout.LabelField($"{outline.Points.Count} {(outline.IllustrationLines ? "illustration" : "outline")} points", EditorStyles.miniLabel);
            Rect view = GUILayoutUtility.GetRect(80f, 220f, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(view, new Color(.06f, .08f, .13f));
            float scale = Mathf.Min(view.width, view.height) * .87f;
            if (outline.Strokes.Count > 0)
            {
                Handles.BeginGUI();
                Color previousColor = Handles.color;
                foreach (var segment in outline.Strokes)
                {
                    Color tint = outline.HasSourceColors ? segment.StartColor : new Color(.62f, .93f, 1f);
                    Handles.color = Color.Lerp(tint, Color.white, .2f);
                    Handles.DrawLine(view.center + new Vector2(segment.Start.x, -segment.Start.y) * scale,
                        view.center + new Vector2(segment.End.x, -segment.End.y) * scale);
                }
                Handles.color = previousColor;
                Handles.EndGUI();
                return;
            }
            for (int i = 0; i < outline.Points.Count; i++)
            {
                Vector2 point = outline.Points[i];
                Vector2 position = view.center + new Vector2(point.x, -point.y) * scale;
                Color tint = outline.HasSourceColors ? outline.OutlineColors[i] : new Color(.62f, .93f, 1f);
                EditorGUI.DrawRect(new Rect(position.x - 1f, position.y - 1f, 2f, 2f), tint);
            }
        }

        void BakeFromInspector(FireworkImageOutline outline, bool illustration)
        {
            try { Rebuild(outline, illustration); bakeError = null; }
            catch (Exception exception) when (exception is InvalidOperationException or IOException)
            { bakeError = exception.Message; }
        }

        internal static FireworkImageOutline GetOrCreate(Texture2D png)
        {
            string path = AssetDatabase.GetAssetPath(png);
            if (!path.StartsWith("Assets/", StringComparison.Ordinal) ||
                !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Import a PNG under Assets, then drag it into the field.");
            string preferredPath = Path.ChangeExtension(path, null) + " Outline.asset";
            var preferred = AssetDatabase.LoadAssetAtPath<FireworkImageOutline>(preferredPath);
            if (preferred != null && preferred.SourcePng == png && preferred.IsBaked) return preferred;
            foreach (string guid in AssetDatabase.FindAssets("t:FireworkImageOutline", new[] { "Assets" }))
            {
                var existing = AssetDatabase.LoadAssetAtPath<FireworkImageOutline>(AssetDatabase.GUIDToAssetPath(guid));
                if (existing != null && existing.SourcePng == png && existing.IsBaked) return existing;
            }

            var (points, colors, strokes) = TracePng(path);
            var pattern = CreateInstance<FireworkImageOutline>();
            pattern.SetBakedPoints(png, points, colors, outlineStrokes: strokes);
            AssetDatabase.CreateAsset(pattern, AssetDatabase.GenerateUniqueAssetPath(preferredPath));
            AssetDatabase.SaveAssetIfDirty(pattern);
            return pattern;
        }

        internal static void Rebuild(FireworkImageOutline pattern, bool? illustration = null)
        {
            Texture2D png = pattern.SourcePng;
            bool useIllustrationLines = illustration ?? pattern.IllustrationLines;
            string sourcePath = AssetDatabase.GetAssetPath(png);
            var (points, colors, strokes) = useIllustrationLines && pattern.LineArtPng != null
                ? FireworkLineArtBaker.Bake(ReadPng(sourcePath), ReadPng(AssetDatabase.GetAssetPath(pattern.LineArtPng)))
                : TracePng(sourcePath, useIllustrationLines);
            Undo.RecordObject(pattern, "Rebuild Firework Outline");
            pattern.SetBakedPoints(png, points, colors, useIllustrationLines, strokes);
            EditorUtility.SetDirty(pattern);
            AssetDatabase.SaveAssetIfDirty(pattern);
        }

        static (Vector2[] points, Color32[] colors, FireworkImageOutline.StrokeSegment[] strokes) TracePng(string path, bool illustration = false)
        {
            var source = ReadPng(path);
            var baked = Trace(source.pixels, source.width, source.height, illustration);
            if (baked.points.Length == 0)
                throw new InvalidOperationException("No outline found. Use a transparent background or high-contrast line art.");
            return baked;
        }

        static (Color32[] pixels, int width, int height) ReadPng(string path)
        {
            if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || !(AssetImporter.GetAtPath(path) is TextureImporter importer))
                throw new InvalidOperationException("Select an imported PNG in the Project window.");
            importer.GetSourceTextureWidthAndHeight(out int width, out int height);
            if (Mathf.Max(width, height) > InputLimit)
                throw new InvalidOperationException($"Use a PNG up to {InputLimit} pixels per side.");

            var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(source, File.ReadAllBytes(path)))
                    throw new InvalidOperationException("Unity could not decode this PNG.");
                return (source.GetPixels32(), source.width, source.height);
            }
            finally
            {
                DestroyImmediate(source);
            }
        }

        static (Vector2[] points, Color32[] colors, FireworkImageOutline.StrokeSegment[] strokes) Trace(Color32[] pixels, int width, int height, bool illustration)
        {
            int transparent = 0, borderTotal = 0, borderCount = 0;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                Color32 pixel = pixels[y * width + x];
                if (pixel.a < 128) transparent++;
                if (x != 0 && y != 0 && x != width - 1 && y != height - 1) continue;
                borderTotal += Luma(pixel);
                borderCount++;
            }
            bool useAlpha = transparent > 0;
            if (illustration && !useAlpha)
                throw new InvalidOperationException("Use an illustration PNG with a transparent background to extract the character's lines.");
            bool lightBackground = borderTotal >= 128 * borderCount;
            float scale = Mathf.Min(1f, GridLimit / (float)Mathf.Max(width, height));
            int columns = Mathf.Max(1, Mathf.RoundToInt(width * scale));
            int rows = Mathf.Max(1, Mathf.RoundToInt(height * scale));
            var counts = new int[columns * rows];
            var sums = new Vector3[counts.Length];
            int inkPixels = 0, coloredPixels = 0;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                Color32 pixel = pixels[y * width + x];
                bool ink = useAlpha ? pixel.a >= 128 : (Luma(pixel) < 128) == lightBackground;
                if (!ink) continue;
                int index = (y * rows / height) * columns + x * columns / width;
                counts[index]++;
                sums[index] += new Vector3(pixel.r, pixel.g, pixel.b);
                inkPixels++;
                if (Mathf.Max(pixel.r, Mathf.Max(pixel.g, pixel.b)) - Mathf.Min(pixel.r, Mathf.Min(pixel.g, pixel.b)) >= 14)
                    coloredPixels++;
            }

            bool Filled(int x, int y) => x >= 0 && x < columns && y >= 0 && y < rows && counts[y * columns + x] > 0;
            var segments = new List<(Vector2 start, Vector2 end)>();
            var crossings = new Vector2[4];
            for (int y = -1; y < rows; y++)
            for (int x = -1; x < columns; x++)
            {
                bool lowerLeft = Filled(x, y), lowerRight = Filled(x + 1, y);
                bool upperLeft = Filled(x, y + 1), upperRight = Filled(x + 1, y + 1);
                int count = 0;
                if (lowerLeft != lowerRight) crossings[count++] = new Vector2(x + .5f, y);
                if (lowerRight != upperRight) crossings[count++] = new Vector2(x + 1f, y + .5f);
                if (upperRight != upperLeft) crossings[count++] = new Vector2(x + .5f, y + 1f);
                if (upperLeft != lowerLeft) crossings[count++] = new Vector2(x, y + .5f);
                if (count == 2) segments.Add((crossings[0], crossings[1]));
                if (count != 4) continue;
                // Separate diagonally adjacent ink pixels when all four edges intersect.
                segments.Add((crossings[0], crossings[lowerLeft ? 3 : 1]));
                segments.Add((crossings[2], crossings[lowerLeft ? 1 : 3]));
            }
            var (points, centre, extent) = Sample(segments);
            bool InsideCrop(Vector2 point) => point.x > -.4f && point.x < columns - .6f && point.y > -.4f && point.y < rows - .6f;
            if (illustration && points.Length != 0)
            {
                // A crop through the subject can produce artificial straight edges along the PNG frame.
                var visibleOutline = new List<Vector2>(points.Length);
                foreach (Vector2 point in points)
                {
                    Vector2 pixel = point * extent + centre;
                    if (InsideCrop(pixel))
                        visibleOutline.Add(point);
                }
                points = visibleOutline.ToArray();
            }
            if (extent == 0f) return (points, Array.Empty<Color32>(), Array.Empty<FireworkImageOutline.StrokeSegment>());

            Color32 CellColor(int index)
            {
                Vector3 rgb = sums[index] / counts[index];
                return new Color32((byte)rgb.x, (byte)rgb.y, (byte)rgb.z, 255);
            }

            Color32 ColorAt(Vector2 gridPoint)
            {
                int left = Mathf.FloorToInt(gridPoint.x), bottom = Mathf.FloorToInt(gridPoint.y);
                float nearest = float.PositiveInfinity;
                var color = new Color32(255, 255, 255, 255);
                for (int y = bottom; y <= bottom + 1; y++)
                for (int x = left; x <= left + 1; x++)
                {
                    float distance = (gridPoint - new Vector2(x, y)).sqrMagnitude;
                    if (!Filled(x, y) || distance >= nearest) continue;
                    color = CellColor(y * columns + x);
                    nearest = distance;
                }
                return color;
            }

            bool hasColor = illustration || coloredPixels * 100 >= inkPixels * 3;
            var colors = hasColor ? new Color32[points.Length] : Array.Empty<Color32>();
            for (int i = 0; i < colors.Length; i++) colors[i] = ColorAt(points[i] * extent + centre);

            var strokes = new List<FireworkImageOutline.StrokeSegment>();
            if (segments.Count <= FireworkLineArtBaker.StrokeLimit)
            {
                foreach (var (start, end) in segments)
                {
                    if (illustration && (!InsideCrop(start) || !InsideCrop(end))) continue;
                    strokes.Add(new FireworkImageOutline.StrokeSegment((start - centre) / extent, (end - centre) / extent,
                        ColorAt(start), ColorAt(end)));
                }
            }
            if (!illustration) return (points, colors, strokes.ToArray());

            var illustrationPoints = new List<Vector2>(points);
            var illustrationColors = new List<Color32>(colors);
            strokes.AddRange(AppendDetailLines(illustrationPoints, illustrationColors, counts, sums, columns, rows, centre, extent));
            return (illustrationPoints.ToArray(), illustrationColors.ToArray(),
                strokes.Count <= FireworkLineArtBaker.StrokeLimit ? strokes.ToArray() : Array.Empty<FireworkImageOutline.StrokeSegment>());
        }

        static FireworkImageOutline.StrokeSegment[] AppendDetailLines(List<Vector2> points, List<Color32> colors, int[] counts, Vector3[] sums,
            int columns, int rows, Vector2 centre, float extent)
        {
            var cellColors = new Vector3[counts.Length];
            var strength = new float[counts.Length];
            var normalStep = new int[counts.Length];
            for (int i = 0; i < counts.Length; i++)
                if (counts[i] != 0) cellColors[i] = sums[i] / counts[i];

            for (int y = 2; y < rows - 2; y++)
            for (int x = 2; x < columns - 2; x++)
            {
                int i = y * columns + x;
                if (counts[i] == 0 || counts[i - 1] == 0 || counts[i + 1] == 0 ||
                    counts[i - columns] == 0 || counts[i + columns] == 0) continue;

                Vector3 dx = cellColors[i + 1] - cellColors[i - 1];
                Vector3 dy = cellColors[i + columns] - cellColors[i - columns];
                float horizontal = dx.sqrMagnitude;
                float vertical = dy.sqrMagnitude;
                strength[i] = Mathf.Max(horizontal, vertical);
                if (horizontal > vertical * 2.4f) normalStep[i] = 1;
                else if (vertical > horizontal * 2.4f) normalStep[i] = columns;
                else normalStep[i] = columns + (Vector3.Dot(dx, dy) >= 0f ? 1 : -1);
            }

            // Keep the ridge of each transition instead of emitting across its full width.
            const float weakContrast = 26f * 26f;
            const float strongContrast = 58f * 58f;
            var ridge = new bool[counts.Length];
            for (int i = 0; i < ridge.Length; i++)
            {
                if (strength[i] < weakContrast) continue;
                int step = normalStep[i];
                ridge[i] = strength[i] >= strength[i - step] && strength[i] > strength[i + step];
            }

            var lineCells = new List<int>();
            var component = new List<int>();
            for (int i = 0; i < ridge.Length; i++)
            {
                if (!ridge[i]) continue;
                component.Clear();
                component.Add(i);
                ridge[i] = false;
                bool hasStrongEdge = false;
                for (int k = 0; k < component.Count; k++)
                {
                    int current = component[k];
                    hasStrongEdge |= strength[current] >= strongContrast;
                    // Candidate ridges stay at least two cells inside the grid.
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int next = current + dy * columns + dx;
                        if (!ridge[next]) continue;
                        ridge[next] = false;
                        component.Add(next);
                    }
                }
                if (hasStrongEdge && component.Count >= 8) lineCells.AddRange(component);
            }

            Color32 CellColor(int cell)
            {
                Vector3 tint = cellColors[cell];
                return new Color32((byte)tint.x, (byte)tint.y, (byte)tint.z, 255);
            }

            lineCells.Sort();
            int count = Mathf.Min(DetailLimit, lineCells.Count);
            for (int i = 0; i < count; i++)
            {
                int cell = lineCells[i * lineCells.Count / count];
                Vector2 edge = new Vector2(cell % columns, cell / columns);
                points.Add((edge - centre) / extent);
                colors.Add(CellColor(cell));
            }
            var detailMask = new bool[counts.Length];
            foreach (int cell in lineCells) detailMask[cell] = true;
            return FireworkLineArtBaker.BuildStrokeSegments(detailMask, columns, rows, columns, centre, extent,
                (_, cell) => CellColor(cell), padding: 0, cellOffset: 0f);
        }
        static int Luma(Color32 pixel) => (54 * pixel.r + 183 * pixel.g + 19 * pixel.b) >> 8;

        static (Vector2[], Vector2, float) Sample(List<(Vector2 start, Vector2 end)> segments)
        {
            if (segments.Count < 8) return (Array.Empty<Vector2>(), Vector2.zero, 0f);
            segments = OrderContours(segments);
            var min = segments[0].start;
            var max = min;
            var distances = new float[segments.Count + 1];
            for (int i = 0; i < segments.Count; i++)
            {
                var (start, end) = segments[i];
                min = Vector2.Min(min, Vector2.Min(start, end));
                max = Vector2.Max(max, Vector2.Max(start, end));
                distances[i + 1] = distances[i] + Vector2.Distance(start, end);
            }
            Vector2 centre = (min + max) * .5f;
            float extent = Mathf.Max(max.x - min.x, max.y - min.y);
            float total = distances[segments.Count];
            int pointCount = Mathf.Min(SparkLimit, Mathf.CeilToInt(total * 1.4f));
            var points = new Vector2[pointCount];
            int segment = 0;
            for (int i = 0; i < points.Length; i++)
            {
                float distance = (i + .5f) * total / points.Length;
                while (distances[segment + 1] < distance) segment++;
                var (start, end) = segments[segment];
                float along = Mathf.InverseLerp(distances[segment], distances[segment + 1], distance);
                points[i] = (Vector2.Lerp(start, end, along) - centre) / extent;
            }
            return (points, centre, extent);
        }

        static List<(Vector2 start, Vector2 end)> OrderContours(List<(Vector2 start, Vector2 end)> segments)
        {
            // Each crossing belongs to the cells on either side of a grid edge.
            // Walking connected segments lets arclength sampling space dots along each
            // outline, including long vertical edges that share rows with other edges.
            var neighbors = new Dictionary<Vector2, (int first, int second)>();
            void Register(Vector2 point, int segment)
            {
                neighbors[point] = neighbors.TryGetValue(point, out var pair) ? (pair.first, segment) : (segment, -1);
            }
            for (int i = 0; i < segments.Count; i++)
            {
                Register(segments[i].start, i);
                Register(segments[i].end, i);
            }

            var ordered = new List<(Vector2 start, Vector2 end)>(segments.Count);
            var visited = new bool[segments.Count];
            for (int first = 0; first < segments.Count; first++)
            {
                int index = first;
                Vector2 start = segments[first].start;
                while (index >= 0 && !visited[index])
                {
                    visited[index] = true;
                    var step = segments[index];
                    Vector2 end = step.start == start ? step.end : step.start;
                    ordered.Add((start, end));
                    var pair = neighbors[end];
                    index = pair.first == index ? pair.second : pair.first;
                    start = end;
                }
            }
            return ordered;
        }
    }
}
