using System.Collections.Generic;
using UnityEngine;

namespace FireworkStudio
{
    internal sealed class ImageOutlineBurst : MonoBehaviour
    {
        const float FadeStart = 1.71f;
        const float Duration = 2.76f;
        const int PopCount = 14;
        const int StreamerCount = 34;
        const float DotSize = .415f;

        struct OutlineSpark
        {
            public Vector3 Destination;
            public Vector3 Curve;
            public float Duration;
            public float Phase;
        }

        IReadOnlyList<Vector2> points;
        ParticleSystem outline, pops, streamers, glints, illustrationEmbers;
        ParticleSystem.Particle[] particles;
        OutlineSpark[] flights;
        Vector3 down;
        Material outlineMaterial, starMaterial, ribbonMaterial;
        Mesh strokeMesh;
        MeshRenderer strokeRenderer;
        Material strokeMaterial;
        MaterialPropertyBlock strokeProperties;
        static readonly int TintProperty = Shader.PropertyToID("_Tint");
        LineRenderer[] ribbons;
        Color[] colors, outlineColors;
        FireworkShowMode mode;
        float size, elapsed;
        int nextPop;
        int nextEmberWave;
        bool illustrationLines;
        bool openingEmitted;

        public static void Spawn(Vector3 position, Quaternion orientation, FireworkImageOutline pattern,
            FireworkPalette palette, bool customColor, Color color, FireworkShowMode showMode)
        {
            var go = new GameObject("Firework - Image Outline");
            go.transform.SetPositionAndRotation(position, orientation);
            var burst = go.AddComponent<ImageOutlineBurst>();
            burst.points = pattern.Points;
            burst.size = pattern.SkySize;
            burst.mode = showMode;
            burst.illustrationLines = pattern.IllustrationLines;
            burst.down = go.transform.InverseTransformDirection(Vector3.down);
            bool useSourceColors = !customColor && pattern.HasSourceColors;
            burst.colors = customColor ? new[] { color } : useSourceColors
                ? new[] { new Color(.04f, .62f, 1f), new Color(.96f, .13f, .57f), new Color(1f, .58f, .19f) }
                : FireworkPaletteUtil.GetColors(palette);
            int sparkCount = burst.points.Count;
            burst.outline = burst.CreateLayer("Image outline points", sparkCount);
            burst.outlineMaterial = new Material(SharedVisuals.TrailMaterial);
            if (burst.outlineMaterial.HasProperty("_Intensity")) burst.outlineMaterial.SetFloat("_Intensity", useSourceColors ? 4.9f : 7f);
            if (useSourceColors && burst.outlineMaterial.HasProperty("_SoftCore")) burst.outlineMaterial.SetFloat("_SoftCore", .42f);
            burst.outline.GetComponent<ParticleSystemRenderer>().sharedMaterial = burst.outlineMaterial;
            burst.particles = new ParticleSystem.Particle[sparkCount];
            burst.flights = new OutlineSpark[sparkCount];
            burst.outlineColors = new Color[sparkCount];
            for (int i = 0; i < burst.points.Count; i++)
            {
                Vector2 point = burst.points[i];
                float phase = Mathf.Repeat(i * .61803399f + .19f, 1f);
                float direction = Mathf.Repeat(i * .75487767f + .37f, 1f) * (Mathf.PI * 2f);
                burst.flights[i] = new OutlineSpark
                {
                    Destination = (Vector3)(point * burst.size),
                    Curve = new Vector3(Mathf.Cos(direction), Mathf.Sin(direction), Mathf.Sin(direction * 2f))
                        * (burst.size * Mathf.Lerp(.075f, .19f, phase)),
                    Duration = Mathf.Lerp(.29f, .67f, phase) + point.magnitude * .09f,
                    Phase = phase
                };
                byte maskAlpha = pattern.HasSourceColors ? pattern.OutlineColors[i].a : (byte)255;
                float opacity = maskAlpha == 0 ? 1f : maskAlpha / 255f;
                if (useSourceColors)
                {
                    Color tint = LiftForSky(pattern.OutlineColors[i]);
                    tint = burst.illustrationLines ? Color.Lerp(tint, new Color(1f, .87f, .69f), .08f) : tint;
                    tint.a = opacity;
                    burst.outlineColors[i] = tint;
                    continue;
                }
                float colorBand = (Mathf.Atan2(point.y, point.x) + Mathf.PI) / (2f * Mathf.PI) * burst.colors.Length;
                int band = Mathf.FloorToInt(colorBand) % burst.colors.Length;
                Color blended = Color.Lerp(burst.colors[band], burst.colors[(band + 1) % burst.colors.Length], colorBand % 1f);
                burst.outlineColors[i] = Color.Lerp(blended, Color.white, .27f);
                burst.outlineColors[i].a = opacity;
            }
            if (pattern.Strokes.Count > 0) burst.CreateStrokes(pattern, useSourceColors);
            burst.starMaterial = new Material(SharedVisuals.TrailMaterial);
            if (burst.starMaterial.HasProperty("_Intensity")) burst.starMaterial.SetFloat("_Intensity", 7.25f);
            if (burst.starMaterial.HasProperty("_StarAmount")) burst.starMaterial.SetFloat("_StarAmount", .72f);
            burst.glints = burst.CreateLayer("Image star glints", 88);
            burst.glints.GetComponent<ParticleSystemRenderer>().sharedMaterial = burst.starMaterial;
            ConfigureSparkFade(burst.glints, .08f);
            if (burst.illustrationLines)
            {
                burst.illustrationEmbers = burst.CreateLayer("Illustration embers", 216);
                ConfigureSparkFade(burst.illustrationEmbers, .48f);
                burst.illustrationEmbers.GetComponent<ParticleSystemRenderer>().sharedMaterial = burst.outlineMaterial;
            }
            if (showMode != FireworkShowMode.TrailsOnly)
            {
                burst.pops = burst.CreateLayer("Image outline crackles", PopCount * 6);
                ConfigureSparkFade(burst.pops, .16f);
            }
            if (showMode != FireworkShowMode.CrackleOnly)
            {
                burst.streamers = burst.CreateLayer("Image opening streamers", StreamerCount);
                ConfigureSparkFade(burst.streamers, 1.25f);
                var trails = burst.streamers.trails;
                trails.enabled = true;
                trails.lifetime = .48f;
                trails.minVertexDistance = .05f;
                trails.widthOverTrail = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, .65f, 1f, 0f));
                var renderer = burst.streamers.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = burst.starMaterial;
                burst.ribbonMaterial = new Material(SharedVisuals.TrailMaterial);
                if (burst.ribbonMaterial.HasProperty("_Intensity")) burst.ribbonMaterial.SetFloat("_Intensity", 3.1f);
                if (burst.ribbonMaterial.HasProperty("_Ribbon")) burst.ribbonMaterial.SetFloat("_Ribbon", 1f);
                renderer.trailMaterial = burst.ribbonMaterial;
                if (!burst.illustrationLines) burst.AddRibbons();
                burst.EmitGlint(Vector3.zero, burst.colors[0], Mathf.Clamp(burst.size * .18f, 1.45f, 3.6f), .24f);
                FireworkAudio.MainBurst(position, FireworkPattern.Flower);
                FireworkWaterReflection.ReflectBurst(position, burst.colors[0]);
                burst.EmitOpeningStreamers();
            }
            burst.DrawOutline();
        }

        static Color LiftForSky(Color source)
        {
            float peak = Mathf.Max(source.r, Mathf.Max(source.g, source.b));
            // Preserve the RGB ratios while making the dark shades legible against the night sky.
            return peak > .025f ? source * (Mathf.Pow(peak, .67f) / peak) : new Color(.06f, .06f, .06f);
        }

        void CreateStrokes(FireworkImageOutline pattern, bool useSourceColors)
        {
            var layer = new GameObject("Image connected strokes");
            layer.transform.SetParent(transform, false);
            strokeRenderer = layer.AddComponent<MeshRenderer>();
            strokeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            strokeRenderer.receiveShadows = false;
            strokeRenderer.enabled = false;
            strokeMaterial = new Material(SharedVisuals.TrailMaterial);
            strokeMaterial.SetFloat("_Ribbon", 1f);
            strokeMaterial.SetFloat("_Intensity", useSourceColors ? 1.65f : 1.8f);
            strokeRenderer.sharedMaterial = strokeMaterial;
            strokeProperties = new MaterialPropertyBlock();

            float halfWidth = Mathf.Clamp(size * .0049f, .065f, .17f);
            int count = pattern.Strokes.Count;
            var vertices = new Vector3[count * 4];
            var colors = new Color32[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[count * 6];
            Color StrokeColor(Vector2 point, Color32 source)
            {
                Color tint;
                if (useSourceColors)
                    tint = LiftForSky(source);
                else
                {
                    float band = (Mathf.Atan2(point.y, point.x) + Mathf.PI) / (2f * Mathf.PI) * this.colors.Length;
                    int index = Mathf.FloorToInt(band) % this.colors.Length;
                    tint = Color.Lerp(this.colors[index], this.colors[(index + 1) % this.colors.Length], band % 1f);
                }
                tint.a = source.a / 255f;
                return tint;
            }

            for (int i = 0; i < count; i++)
            {
                var segment = pattern.Strokes[i];
                Vector2 along = (segment.End - segment.Start).normalized;
                Vector2 across = new Vector2(-along.y, along.x) * halfWidth;
                Vector2 cap = along * (halfWidth * .40f);
                Vector2 start = segment.Start * size - cap;
                Vector2 end = segment.End * size + cap;
                int v = i * 4, t = i * 6;
                vertices[v] = start - across;
                vertices[v + 1] = start + across;
                vertices[v + 2] = end - across;
                vertices[v + 3] = end + across;
                colors[v] = colors[v + 1] = StrokeColor(segment.Start, segment.StartColor);
                colors[v + 2] = colors[v + 3] = StrokeColor(segment.End, segment.EndColor);
                uv[v] = Vector2.zero;
                uv[v + 1] = Vector2.up;
                uv[v + 2] = Vector2.right;
                uv[v + 3] = Vector2.one;
                triangles[t] = v;
                triangles[t + 1] = v + 1;
                triangles[t + 2] = v + 2;
                triangles[t + 3] = v + 2;
                triangles[t + 4] = v + 1;
                triangles[t + 5] = v + 3;
            }

            strokeMesh = new Mesh { name = "Firework outline strokes" };
            strokeMesh.vertices = vertices;
            strokeMesh.colors32 = colors;
            strokeMesh.uv = uv;
            strokeMesh.triangles = triangles;
            layer.AddComponent<MeshFilter>().sharedMesh = strokeMesh;
        }

        ParticleSystem CreateLayer(string label, int capacity)
        {
            var layer = new GameObject(label);
            layer.transform.SetParent(transform, false);
            var system = layer.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = capacity;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            var renderer = layer.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = SharedVisuals.TrailMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            system.Play();
            return system;
        }

        static void ConfigureSparkFade(ParticleSystem system, float gravity)
        {
            var main = system.main;
            main.gravityModifier = gravity;
            var color = system.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.72f, .28f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
        }

        void Update()
        {
            elapsed += Time.deltaTime;
            if (elapsed >= Duration)
            {
                Destroy(gameObject);
                return;
            }
            DrawOutline();
            if (ribbons != null) DrawRibbons();
            if (streamers != null && !illustrationLines && !openingEmitted && elapsed >= .16f)
            {
                openingEmitted = true;
                EmitStarHalo();
            }
            if (illustrationEmbers != null && nextEmberWave < 3 && elapsed >= .65f + .32f * nextEmberWave)
                EmitIllustrationEmbers(nextEmberWave++);
            if (mode == FireworkShowMode.TrailsOnly)
            {
                while (nextPop < PopCount && elapsed >= .53f + .045f * nextPop)
                {
                    int index = AccentPoint(nextPop);
                    EmitGlint(PointAt(flights[index]), outlineColors[index], .65f, .30f);
                    nextPop++;
                }
            }
            if (pops == null) return;

            float firstPop = mode == FireworkShowMode.CrackleOnly ? .15f : 1.42f;
            while (nextPop < PopCount && elapsed >= firstPop + .053f * nextPop)
            {
                EmitPop(nextPop);
                nextPop++;
            }
        }

        Vector3 PointAt(OutlineSpark spark)
        {
            float flight = Mathf.Clamp01(elapsed / spark.Duration);
            float remaining = 1f - flight;
            float distance = 1f - remaining * remaining * remaining;
            float curve = 6.75f * flight * remaining * remaining;
            float fall = Mathf.Max(0f, elapsed - FadeStart + spark.Phase * .23f);
            return spark.Destination * distance + spark.Curve * curve
                + down * (fall * fall * Mathf.Lerp(1.1f, 2.3f, spark.Phase));
        }

        void DrawOutline()
        {
            float crackleScale = mode == FireworkShowMode.CrackleOnly ? .69f : 1f;
            float pointMix = 1f;
            if (strokeRenderer != null)
            {
                // Let the sparks open first, then reveal the full-size connected strokes.
                float arrival = Mathf.SmoothStep(0f, 1f, (elapsed - .47f) / .34f);
                float fade = 1f - Mathf.SmoothStep(0f, 1f, (elapsed - 1.48f) / .85f);
                float opacity = arrival * fade * crackleScale;
                strokeRenderer.enabled = opacity > .008f;
                strokeProperties.SetColor(TintProperty, new Color(1f, 1f, 1f, opacity));
                strokeRenderer.SetPropertyBlock(strokeProperties);
                float fall = Mathf.Max(0f, elapsed - FadeStart);
                strokeRenderer.transform.localPosition = down * (fall * fall * 1.65f);
                pointMix -= arrival * .91f;
            }
            for (int i = 0; i < particles.Length; i++)
            {
                OutlineSpark spark = flights[i];
                float phase = spark.Phase;
                float fadeStart = illustrationLines ? FadeStart - phase * .55f : FadeStart;
                float fadeEnd = Duration;
                if (illustrationLines)
                {
                    // Translucent details burn out before the main strokes.
                    float accent = 1f - Mathf.InverseLerp(.26f, .82f, outlineColors[i].a);
                    fadeStart = Mathf.Lerp(fadeStart, .91f, accent);
                    fadeEnd = Mathf.Lerp(fadeEnd, 1.32f, accent);
                }
                float fade = 1f - Mathf.SmoothStep(0f, 1f, (elapsed - fadeStart) / (fadeEnd - fadeStart));
                float reveal = Mathf.SmoothStep(0f, 1f, (elapsed / spark.Duration - .65f) / .39f);
                float glint = .83f + .17f * Mathf.Sin(elapsed * 12f + phase * 6.28f);
                var tint = outlineColors[i];
                tint.a *= reveal * fade * glint * .88f * crackleScale * pointMix;
                particles[i].position = PointAt(spark);
                particles[i].startColor = tint;
                float detailScale = Mathf.Lerp(.75f, 1f, outlineColors[i].a);
                particles[i].startSize = DotSize * detailScale * (illustrationLines ? Mathf.Lerp(.68f, 1.13f, phase) : Mathf.Lerp(.87f, 1.13f, phase));
                particles[i].startLifetime = Duration;
                particles[i].remainingLifetime = Duration - elapsed;
                particles[i].randomSeed = (uint)(i + 1);
            }
            outline.SetParticles(particles, particles.Length);
        }

        void AddRibbons()
        {
            ribbons = new LineRenderer[2];
            for (int i = 0; i < ribbons.Length; i++)
            {
                var layer = new GameObject("Image sweeping ribbon");
                layer.transform.SetParent(transform, false);
                var line = layer.AddComponent<LineRenderer>();
                line.sharedMaterial = ribbonMaterial;
                line.useWorldSpace = false;
                line.positionCount = 36;
                line.widthCurve = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(.56f, .43f), new Keyframe(1f, 1f));
                line.widthMultiplier = size * .029f;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.enabled = false;
                ribbons[i] = line;
            }
        }

        void DrawRibbons()
        {
            for (int i = 0; i < ribbons.Length; i++)
            {
                var line = ribbons[i];
                float progress = (elapsed - .13f - i * .085f) / 1.18f;
                line.enabled = progress > 0f && progress < 1f;
                if (!line.enabled) continue;

                float opacity = Mathf.SmoothStep(0f, 1f, progress * 7f) * (1f - Mathf.SmoothStep(0f, 1f, (progress - .50f) * 2f));
                Color tint = colors[i % colors.Length];
                line.startColor = new Color(tint.r, tint.g, tint.b, opacity * .18f);
                line.endColor = new Color(tint.r, tint.g, tint.b, opacity);
                float head = Mathf.Lerp(4.3f, -.5f, progress) + Mathf.PI * i;
                float radius = size * Mathf.Lerp(.27f, .76f, Mathf.SmoothStep(0f, 1f, progress * 1.35f));
                var tilt = Quaternion.Euler(0f, 0f, i == 0 ? 36f : -38f);
                for (int k = 0; k < line.positionCount; k++)
                {
                    float t = k / (float)(line.positionCount - 1);
                    float angle = head + Mathf.Lerp(2.35f, 0f, t);
                    float spread = radius * Mathf.Lerp(.72f, 1f, t);
                    line.SetPosition(k, tilt * new Vector3(Mathf.Cos(angle) * spread,
                        Mathf.Sin(angle) * spread * .62f, Mathf.Sin(angle) * spread * .42f));
                }
            }
        }

        void EmitOpeningStreamers()
        {
            int count = illustrationLines ? 18 : StreamerCount;
            for (int i = 0; i < count; i++)
            {
                float angle = i * 2.3999632f;
                float variation = (i * 7 % 17) / 16f;
                Vector3 direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle) * 1.18f + .25f, (variation - .5f) * .56f);
                var tint = illustrationLines ? outlineColors[i * points.Count / count] : Color.Lerp(colors[i % colors.Length], Color.white, .07f);
                var spark = new ParticleSystem.EmitParams
                {
                    position = direction * size * .038f,
                    velocity = direction * (size * (illustrationLines ? Mathf.Lerp(.33f, .66f, variation) : Mathf.Lerp(.63f, .97f, variation))),
                    startColor = tint,
                    startLifetime = Mathf.Lerp(.50f, .89f, variation),
                    startSize = illustrationLines ? .22f : Mathf.Clamp(size / 48f, .20f, .55f),
                    applyShapeToPosition = false
                };
                streamers.Emit(spark, 1);
            }
        }

        void EmitIllustrationEmbers(int wave)
        {
            const int count = 72;
            for (int i = 0; i < count; i++)
            {
                int index = (wave * 41 + i * (points.Count / count + 1)) % points.Count;
                Vector2 point = points[index];
                float phase = (i * 13 + wave * 7) % 31 / 30f;
                var spark = new ParticleSystem.EmitParams
                {
                    position = PointAt(flights[index]),
                    velocity = (Vector3)point * Mathf.Lerp(2.5f, 7f, phase) + Vector3.forward * (2f * phase - 1f),
                    startColor = outlineColors[index],
                    startLifetime = Mathf.Lerp(.42f, 1.22f, phase),
                    startSize = Mathf.Lerp(.11f, .31f, phase),
                    applyShapeToPosition = false
                };
                illustrationEmbers.Emit(spark, 1);
            }
        }

        void EmitStarHalo()
        {
            const int starCount = 39;
            for (int i = 0; i < starCount; i++)
            {
                float angle = i * Mathf.PI * 2f / starCount;
                var orbital = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle) * .29f, Mathf.Sin(angle) * .49f);
                orbital = Quaternion.Euler(0f, 0f, 23f) * orbital;
                var spark = new ParticleSystem.EmitParams
                {
                    position = orbital * (size * .13f),
                    velocity = orbital * (size * .58f),
                    startColor = colors[(i / 4) % colors.Length],
                    startLifetime = i % 5 == 0 ? 1.03f : .69f,
                    startSize = size * (i % 5 == 0 ? .079f : .030f),
                    rotation = i % 5 == 0 ? 11f : i * 21f,
                    applyShapeToPosition = false
                };
                glints.Emit(spark, 1);
            }
        }

        int AccentPoint(int index) => (index * 9 % PopCount) * points.Count / PopCount;

        void EmitGlint(Vector3 centre, Color tint, float width, float lifetime)
        {
            var spark = new ParticleSystem.EmitParams
            {
                position = centre,
                startColor = Color.Lerp(tint, Color.white, .36f),
                startLifetime = lifetime,
                startSize = width,
                applyShapeToPosition = false
            };
            glints.Emit(spark, 1);
        }

        void EmitPop(int index)
        {
            int pointIndex = AccentPoint(index);
            Vector3 centre = PointAt(flights[pointIndex]);
            Color tint = Color.Lerp(outlineColors[pointIndex], Color.white, .29f);
            EmitGlint(centre, tint, Mathf.Clamp(size / 23f, .50f, 1.05f), .30f);
            var spark = new ParticleSystem.EmitParams
            {
                position = centre,
                startColor = tint,
                startLifetime = .34f,
                startSize = .30f,
                applyShapeToPosition = false
            };
            for (int i = 0; i < 6; i++)
            {
                float angle = index * .46f + i * Mathf.PI / 3f;
                spark.velocity = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * 2.3f;
                pops.Emit(spark, 1);
            }
            Vector3 world = transform.TransformPoint(centre);
            FireworkAudio.Crackle(world, .55f);
            FireworkWaterReflection.ReflectCrackle(world, tint);
        }

        void OnDestroy()
        {
            if (strokeMesh != null) Destroy(strokeMesh);
            if (strokeMaterial != null) Destroy(strokeMaterial);
            if (outlineMaterial != null) Destroy(outlineMaterial);
            if (starMaterial != null) Destroy(starMaterial);
            if (ribbonMaterial != null) Destroy(ribbonMaterial);
        }
    }
}
