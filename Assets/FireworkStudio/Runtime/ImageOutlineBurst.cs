using System.Collections.Generic;
using UnityEngine;

namespace FireworkStudio
{
    internal sealed class ImageOutlineBurst : MonoBehaviour
    {
        const float RevealTime = .63f;
        const float FadeStart = 1.35f;
        const float Duration = 2.35f;
        const int PopCount = 14;
        const int StreamerCount = 26;

        IReadOnlyList<Vector2> points;
        ParticleSystem outline, pops, streamers, glints;
        ParticleSystem.Particle[] particles;
        Material outlineMaterial, starMaterial;
        Color[] colors, outlineColors;
        FireworkShowMode mode;
        float size, elapsed;
        int nextPop;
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
            burst.colors = customColor ? new[] { color } : FireworkPaletteUtil.GetColors(palette);
            burst.outline = burst.CreateLayer("Image outline points", burst.points.Count);
            burst.outlineMaterial = new Material(SharedVisuals.TrailMaterial);
            if (burst.outlineMaterial.HasProperty("_Intensity")) burst.outlineMaterial.SetFloat("_Intensity", 7f);
            burst.outline.GetComponent<ParticleSystemRenderer>().sharedMaterial = burst.outlineMaterial;
            burst.particles = new ParticleSystem.Particle[burst.points.Count];
            burst.outlineColors = new Color[burst.points.Count];
            for (int i = 0; i < burst.points.Count; i++)
            {
                Vector2 point = burst.points[i];
                float colorBand = (Mathf.Atan2(point.y, point.x) + Mathf.PI) / (2f * Mathf.PI) * burst.colors.Length;
                int band = Mathf.FloorToInt(colorBand) % burst.colors.Length;
                Color blended = Color.Lerp(burst.colors[band], burst.colors[(band + 1) % burst.colors.Length], colorBand % 1f);
                burst.outlineColors[i] = Color.Lerp(blended, Color.white, .27f);
            }
            burst.starMaterial = new Material(SharedVisuals.TrailMaterial);
            if (burst.starMaterial.HasProperty("_Intensity")) burst.starMaterial.SetFloat("_Intensity", 7.25f);
            if (burst.starMaterial.HasProperty("_StarAmount")) burst.starMaterial.SetFloat("_StarAmount", .72f);
            burst.glints = burst.CreateLayer("Image star glints", 40);
            burst.glints.GetComponent<ParticleSystemRenderer>().sharedMaterial = burst.starMaterial;
            ConfigureSparkFade(burst.glints, .08f);
            if (showMode != FireworkShowMode.TrailsOnly)
            {
                burst.pops = burst.CreateLayer("Image outline crackles", PopCount * 6);
                ConfigureSparkFade(burst.pops, .16f);
            }
            if (showMode != FireworkShowMode.CrackleOnly)
            {
                burst.streamers = burst.CreateLayer("Image opening streamers", StreamerCount);
                ConfigureSparkFade(burst.streamers, .36f);
                var trails = burst.streamers.trails;
                trails.enabled = true;
                trails.lifetime = .22f;
                trails.minVertexDistance = .05f;
                trails.widthOverTrail = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, .65f, 1f, 0f));
                burst.streamers.GetComponent<ParticleSystemRenderer>().trailMaterial = SharedVisuals.TrailMaterial;
                burst.EmitGlint(Vector3.zero, burst.colors[0], Mathf.Clamp(burst.size * .18f, 1.45f, 3.6f), .24f);
                FireworkAudio.MainBurst(position, FireworkPattern.Flower);
                FireworkWaterReflection.ReflectBurst(position, burst.colors[0]);
            }
            burst.DrawOutline();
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
            if (streamers != null && !openingEmitted && elapsed >= .16f)
            {
                openingEmitted = true;
                EmitOpeningStreamers();
            }
            if (mode == FireworkShowMode.TrailsOnly)
            {
                while (nextPop < PopCount && elapsed >= .53f + .045f * nextPop)
                {
                    EmitGlint(PointAt(points[AccentPoint(nextPop)]), colors[nextPop % colors.Length], .65f, .30f);
                    nextPop++;
                }
            }
            if (pops == null) return;

            float firstPop = mode == FireworkShowMode.CrackleOnly ? .15f : 1.12f;
            while (nextPop < PopCount && elapsed >= firstPop + .053f * nextPop)
            {
                EmitPop(nextPop);
                nextPop++;
            }
        }

        Vector3 PointAt(Vector2 point)
        {
            float spread = Mathf.SmoothStep(.04f, 1f, elapsed / RevealTime);
            float fall = Mathf.Max(0f, elapsed - FadeStart);
            return new Vector3(point.x * size * spread, point.y * size * spread - 1.65f * fall * fall);
        }

        void DrawOutline()
        {
            float reveal = Mathf.SmoothStep(0f, 1f, elapsed / .29f);
            float fade = 1f - Mathf.SmoothStep(0f, 1f, (elapsed - FadeStart) / (Duration - FadeStart));
            float dotSize = Mathf.Clamp(size / 53f, .21f, .52f);
            for (int i = 0; i < particles.Length; i++)
            {
                float phase = (i * 71 % 97) / 97f;
                float glint = .84f + .16f * Mathf.Sin(elapsed * 12f + phase * 6.28f);
                var tint = outlineColors[i];
                tint.a = reveal * fade * glint * (mode == FireworkShowMode.CrackleOnly ? .69f : 1f);
                particles[i].position = PointAt(points[i]);
                particles[i].startColor = tint;
                particles[i].startSize = dotSize * Mathf.Lerp(.86f, 1.14f, phase);
                particles[i].startLifetime = Duration;
                particles[i].remainingLifetime = Duration - elapsed;
                particles[i].randomSeed = (uint)(i + 1);
            }
            outline.SetParticles(particles, particles.Length);
        }

        void EmitOpeningStreamers()
        {
            for (int i = 0; i < StreamerCount; i++)
            {
                Vector2 point = points[i * points.Count / StreamerCount];
                Vector2 direction = point.normalized;
                Vector2 tangent = new Vector2(-direction.y, direction.x);
                var tint = Color.Lerp(colors[i % colors.Length], Color.white, .19f);
                tint.a = .67f;
                var spark = new ParticleSystem.EmitParams
                {
                    position = PointAt(point) * .65f,
                    velocity = (Vector3)((direction + tangent * .19f) * (size * Mathf.Lerp(.40f, .62f, point.magnitude))),
                    startColor = tint,
                    startLifetime = .62f,
                    startSize = Mathf.Clamp(size / 90f, .16f, .32f),
                    applyShapeToPosition = false
                };
                streamers.Emit(spark, 1);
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
            Vector3 centre = PointAt(points[AccentPoint(index)]);
            Color tint = Color.Lerp(colors[index % colors.Length], Color.white, .33f);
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
            if (outlineMaterial != null) Destroy(outlineMaterial);
            if (starMaterial != null) Destroy(starMaterial);
        }
    }
}
