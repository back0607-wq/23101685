using System;
using System.Collections.Generic;
using UnityEngine;

namespace FireworkStudio
{
    public sealed class FireworkImageOutline : ScriptableObject
    {
        [SerializeField, HideInInspector] Vector2[] points = Array.Empty<Vector2>();
        [SerializeField, Range(8f, 32f)] float skySize = 22f;

        public IReadOnlyList<Vector2> Points => points;
        public bool IsBaked => points != null && points.Length > 0;
        public float SkySize => skySize;

#if UNITY_EDITOR
        [SerializeField, HideInInspector] Texture2D sourcePng;
        public Texture2D SourcePng => sourcePng;

        public void SetBakedPoints(Texture2D source, Vector2[] outlinePoints)
        {
            sourcePng = source;
            points = outlinePoints;
        }
#endif
    }
}
