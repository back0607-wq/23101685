using System;
using System.Collections.Generic;
using UnityEngine;

namespace FireworkStudio
{
    public sealed class FireworkImageOutline : ScriptableObject
    {
        [Serializable]
        public struct StrokeSegment
        {
            public Vector2 Start, End;
            public Color32 StartColor, EndColor;

            public StrokeSegment(Vector2 start, Vector2 end, Color32 startColor, Color32 endColor)
            {
                Start = start;
                End = end;
                StartColor = startColor;
                EndColor = endColor;
            }
        }

        [SerializeField, HideInInspector] Vector2[] points = Array.Empty<Vector2>();
        [SerializeField, HideInInspector] Color32[] outlineColors = Array.Empty<Color32>();
        [SerializeField, HideInInspector] StrokeSegment[] strokes = Array.Empty<StrokeSegment>();
        [SerializeField, HideInInspector] bool illustrationLines;
        [SerializeField, Range(8f, 32f)] float skySize = 29f;

        public IReadOnlyList<Vector2> Points => points;
        public IReadOnlyList<Color32> OutlineColors => outlineColors;
        public IReadOnlyList<StrokeSegment> Strokes => strokes;
        public bool IsBaked => points != null && points.Length > 0;
        public bool HasSourceColors => IsBaked && outlineColors?.Length == points.Length;
        public float SkySize => skySize;
        public bool IllustrationLines => illustrationLines;

#if UNITY_EDITOR
        [SerializeField, HideInInspector] Texture2D sourcePng;
        [SerializeField, Tooltip("Optional line-art PNG aligned to the original color image. Use Bake Line Art after assigning it.")]
        Texture2D lineArtPng;
        public Texture2D SourcePng => sourcePng;
        public Texture2D LineArtPng => lineArtPng;

        public void SetBakedPoints(Texture2D source, Vector2[] outlinePoints, Color32[] sourceColors = null,
            bool useIllustrationLines = false, StrokeSegment[] outlineStrokes = null)
        {
            sourcePng = source;
            points = outlinePoints;
            outlineColors = sourceColors ?? Array.Empty<Color32>();
            strokes = outlineStrokes ?? Array.Empty<StrokeSegment>();
            illustrationLines = useIllustrationLines;
        }
#endif
    }
}
