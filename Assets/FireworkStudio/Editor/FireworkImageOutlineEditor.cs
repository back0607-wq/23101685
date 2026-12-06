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
        const int InputLimit = 4096;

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

            EditorGUILayout.LabelField($"{outline.Points.Count} outline points", EditorStyles.miniLabel);
            Rect view = GUILayoutUtility.GetRect(80f, 220f, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(view, new Color(.06f, .08f, .13f));
            float scale = Mathf.Min(view.width, view.height) * .87f;
            foreach (Vector2 point in outline.Points)
            {
                Vector2 position = view.center + new Vector2(point.x, -point.y) * scale;
                EditorGUI.DrawRect(new Rect(position.x - 1f, position.y - 1f, 2f, 2f), new Color(.62f, .93f, 1f));
            }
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

            Vector2[] points = TracePng(path);
            var pattern = CreateInstance<FireworkImageOutline>();
            pattern.SetBakedPoints(png, points);
            AssetDatabase.CreateAsset(pattern, AssetDatabase.GenerateUniqueAssetPath(preferredPath));
            AssetDatabase.SaveAssetIfDirty(pattern);
            return pattern;
        }

        internal static void Rebuild(FireworkImageOutline pattern)
        {
            Texture2D png = pattern.SourcePng;
            Vector2[] points = TracePng(AssetDatabase.GetAssetPath(png));
            Undo.RecordObject(pattern, "Rebuild Firework Outline");
            pattern.SetBakedPoints(png, points);
            EditorUtility.SetDirty(pattern);
            AssetDatabase.SaveAssetIfDirty(pattern);
        }

        static Vector2[] TracePng(string path)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer))
                throw new InvalidOperationException("Select an imported PNG in the Project window.");
            importer.GetSourceTextureWidthAndHeight(out int width, out int height);
            if (Mathf.Max(width, height) > InputLimit)
                throw new InvalidOperationException($"Use a PNG up to {InputLimit} pixels per side.");

            var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(source, File.ReadAllBytes(path)))
                    throw new InvalidOperationException("Unity could not decode this PNG.");
                Vector2[] points = Trace(source.GetPixels32(), source.width, source.height);
                if (points.Length == 0)
                    throw new InvalidOperationException("No outline found. Use a transparent background or high-contrast line art.");

                return points;
            }
            finally
            {
                DestroyImmediate(source);
            }
        }

        static Vector2[] Trace(Color32[] pixels, int width, int height)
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
            bool lightBackground = borderTotal >= 128 * borderCount;
            float scale = Mathf.Min(1f, GridLimit / (float)Mathf.Max(width, height));
            int columns = Mathf.Max(1, Mathf.RoundToInt(width * scale));
            int rows = Mathf.Max(1, Mathf.RoundToInt(height * scale));
            var mask = new bool[columns * rows];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                Color32 pixel = pixels[y * width + x];
                bool ink = useAlpha ? pixel.a >= 128 : (Luma(pixel) < 128) == lightBackground;
                if (ink) mask[(y * rows / height) * columns + x * columns / width] = true;
            }

            bool Filled(int x, int y) => x >= 0 && x < columns && y >= 0 && y < rows && mask[y * columns + x];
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
            return Sample(segments);
        }

        static int Luma(Color32 pixel) => (54 * pixel.r + 183 * pixel.g + 19 * pixel.b) >> 8;

        static Vector2[] Sample(List<(Vector2 start, Vector2 end)> segments)
        {
            if (segments.Count < 8) return Array.Empty<Vector2>();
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
            return points;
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
