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

        IReadOnlyList<Vector2> points;
        ParticleSystem outline, pops;
        ParticleSystem.Particle[] particles;
        Color[] colors;
        FireworkShowMode mode;
        float size, elapsed;
        int nextPop;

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
            burst.particles = new ParticleSystem.Particle[burst.points.Count];
            if (showMode != FireworkShowMode.TrailsOnly)
                burst.pops = burst.CreateLayer("Image outline crackles", PopCount * 6);
            if (showMode != FireworkShowMode.CrackleOnly)
            {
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

        void Update()
        {
            elapsed += Time.deltaTime;
            if (elapsed >= Duration)
            {
                Destroy(gameObject);
                return;
            }
            DrawOutline();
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
            float dotSize = Mathf.Clamp(size / 68f, .18f, .43f);
            for (int i = 0; i < particles.Length; i++)
            {
                float phase = (i * 71 % 97) / 97f;
                float glint = .81f + .19f * Mathf.Sin(elapsed * 10f + phase * 6.28f);
                var tint = Color.Lerp(colors[Mathf.Min((int)(phase * colors.Length), colors.Length - 1)], Color.white, .43f);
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

        void EmitPop(int index)
        {
            int pointIndex = (index * 9 % PopCount) * points.Count / PopCount;
            Vector3 centre = PointAt(points[pointIndex]);
            Color tint = Color.Lerp(colors[index % colors.Length], Color.white, .33f);
            var spark = new ParticleSystem.EmitParams
            {
                position = centre,
                startColor = tint,
                startLifetime = .19f,
                startSize = .26f,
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
    }
}
