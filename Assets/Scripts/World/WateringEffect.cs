using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace MyFreshMushroom
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer), typeof(PolygonCollider2D))]
    public sealed class WateringEffect : MonoBehaviour
    {
        [SerializeField] private Sprite raindrop;
        [SerializeField, InspectorName("Column Count"), Range(2, 48)] private int dropCount = 19;
        [SerializeField, Range(2, 5), Tooltip("각 줄마다 이 값에서 ±1개 범위로 물방울 수를 정합니다.")]
        private int dropsPerColumn = 3;
        [SerializeField, Min(0f)] private float sweepDuration = 0.5f;
        [SerializeField, Range(0.02f, 0.2f), Tooltip("전체 살수 폭 대비 물방울 사이의 최대 가로 간격입니다.")]
        private float maxGapRatio = 0.06f;
        [SerializeField, Min(0.01f)] private float fallDuration = 0.28f;
        [SerializeField, Min(0.01f)] private float splashDuration = 0.18f;
        [SerializeField, Min(0.01f)] private float dropSize = 0.16f;
        [SerializeField, Min(0.01f)] private float fallHeight = 0.85f;

        private ParticleSystem particles;
        private ParticleSystemRenderer particleRenderer;

        internal void Play(Vector2[] surface)
        {
            if (!isActiveAndEnabled || raindrop == null) return;
            var body = GetComponent<SpriteRenderer>();
            if (body.sprite == null) return;
            StopAllCoroutines();
            if (particles == null) CreateParticles(body);
            particleRenderer.sortingLayerID = body.sortingLayerID;
            particleRenderer.sortingOrder = body.sortingOrder + 2;
            StartCoroutine(Animate(GetTargets(body, surface)));
        }

        private void CreateParticles(SpriteRenderer body)
        {
            var child = new GameObject("Watering");
            child.transform.SetParent(transform, false);
            particles = child.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.playOnAwake = false;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var emission = particles.emission;
            emission.enabled = false;
            particleRenderer = child.GetComponent<ParticleSystemRenderer>();
            particleRenderer.sharedMaterial = body.sharedMaterial;
            var properties = new MaterialPropertyBlock();
            properties.SetTexture("_MainTex", raindrop.texture);
            particleRenderer.SetPropertyBlock(properties);
        }

        private struct FallingDrop
        {
            public Vector2 target;
            public float startTime;
            public float duration;
            public float distance;
            public float size;
        }

        private readonly System.Random random = new System.Random();

        private float Next(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

        private List<FallingDrop> GetTargets(SpriteRenderer body, Vector2[] surface)
        {
            var edges = new List<(Vector2 a, Vector2 b)>();
            float left = float.PositiveInfinity, right = float.NegativeInfinity;
            void AddEdge(Vector2 a, Vector2 b)
            {
                if (a.x == b.x) return;
                if (a.x > b.x) (a, b) = (b, a);
                left = Mathf.Min(left, a.x);
                right = Mathf.Max(right, b.x);
                edges.Add((a, b));
            }

            var bounds = body.sprite.bounds;
            bool customSurface = surface != null && surface.Length >= 2;
            if (customSurface)
            {
                Vector2 ToLocal(Vector2 point)
                {
                    Vector2 p = (Vector2)bounds.min + Vector2.Scale(bounds.size, point);
                    if (body.flipX) p.x = -p.x;
                    return p;
                }
                for (int i = 1; i < surface.Length; i++)
                    AddEdge(ToLocal(surface[i - 1]), ToLocal(surface[i]));
            }
            else
            {
                var polygon = GetComponent<PolygonCollider2D>();
                var path = new List<Vector2>();
                for (int i = 0; i < polygon.pathCount; i++)
                {
                    polygon.GetPath(i, path);
                    if (path.Count < 2) continue;
                    Vector2 offset = polygon.offset;
                    for (int j = 0; j < path.Count; j++)
                        AddEdge(path[j] + offset, path[(j + 1) % path.Count] + offset);
                }
            }

            var drops = new List<FallingDrop>(dropCount * (dropsPerColumn + 1));
            if (edges.Count == 0) return drops;
            var hits = new List<float>();
            float spread = Mathf.Min(0.04f, 0.45f / (dropCount - 1));
            foreach (float progress in CreateColumnPositions())
            {
                float centre = 0.05f + 0.9f * progress;
                int columnDrops = dropsPerColumn + random.Next(-1, 2);
                for (int row = 0; row < columnDrops; row++)
                {
                    float x = Mathf.Lerp(left, right, centre + Next(-spread, spread));
                    float depth = (row + Next(0.12f, 0.88f)) / columnDrops;
                    AddDrop(x, depth);
                }
            }

            // Adjacent groups can overlap. Use the final positions for the entire sweep.
            drops.Sort((a, b) => a.target.x.CompareTo(b.target.x));
            if (drops.Count < 2) return drops;

            float maxGap = (drops[drops.Count - 1].target.x - drops[0].target.x) * maxGapRatio;
            int originalCount = drops.Count;
            for (int i = 1; i < originalCount; i++)
            {
                float from = drops[i - 1].target.x;
                float gap = drops[i].target.x - from;
                if (gap <= maxGap) continue;

                int segments = Mathf.CeilToInt(gap / maxGap);
                float step = gap / segments;
                // Two neighbours can move apart, so each gets half the spare width.
                float jitter = Mathf.Min(step * 0.2f, (maxGap - step) * 0.5f);
                for (int j = 1; j < segments; j++)
                    AddDrop(from + step * j + Next(-jitter, jitter), Next(0.04f, 0.96f));
            }
            if (drops.Count > originalCount)
                drops.Sort((a, b) => a.target.x.CompareTo(b.target.x));

            for (int i = 0; i < drops.Count; i++)
            {
                var drop = drops[i];
                drop.startTime = sweepDuration * Mathf.InverseLerp(
                    drops[0].target.x, drops[drops.Count - 1].target.x, drop.target.x);
                drops[i] = drop;
            }
            return drops;

            void AddDrop(float x, float depth)
            {
                hits.Clear();
                foreach (var (a, b) in edges)
                {
                    // Half-open edges count a shared vertex only once.
                    if (x < a.x || x >= b.x) continue;
                    hits.Add(Mathf.Lerp(a.y, b.y, (x - a.x) / (b.x - a.x)));
                }
                if (hits.Count == 0) return;
                hits.Sort();
                float top = hits[hits.Count - 1];
                float thickness = 0f;
                if (!customSurface)
                {
                    if (hits.Count % 2 != 0) return;
                    for (int j = 1; j < hits.Count; j += 2)
                        thickness += hits[j] - hits[j - 1];
                    if (thickness <= 0f) return;
                }

                float y = customSurface ? top : SampleHeight(hits, thickness * depth);
                float distance = fallHeight * Next(0.65f, 1.35f) + top - y;
                drops.Add(new FallingDrop
                {
                    target = new Vector2(x, y),
                    duration = fallDuration * Mathf.Sqrt(distance / fallHeight),
                    distance = distance,
                    size = dropSize * Next(0.72f, 1.02f)
                });
            }
        }

        private float[] CreateColumnPositions()
        {
            // Reserve a small gap, then scatter the remaining width freely across the sweep.
            const float reserved = 0.25f;
            var positions = new float[dropCount];
            positions[dropCount - 1] = 1f;
            for (int i = 1; i < dropCount - 1; i++)
                positions[i] = (float)random.NextDouble();
            System.Array.Sort(positions);
            for (int i = 1; i < dropCount - 1; i++)
                positions[i] = positions[i] * (1f - reserved) + reserved * i / (dropCount - 1);
            return positions;
        }

        // Walk the filled spans from the top, skipping holes between them.
        private static float SampleHeight(List<float> hits, float depth)
        {
            for (int j = hits.Count - 1; j > 0; j -= 2)
            {
                float span = hits[j] - hits[j - 1];
                if (depth < span) return hits[j] - depth;
                depth -= span;
            }
            return hits[0];
        }

        private IEnumerator Animate(List<FallingDrop> drops)
        {
            if (drops.Count == 0)
            {
                particles.Clear();
                yield break;
            }
            var buffer = new ParticleSystem.Particle[drops.Count * 2];
            float end = 0f;
            foreach (var drop in drops)
                end = Mathf.Max(end, drop.startTime + drop.duration + splashDuration);
            particles.Play();
            particles.Pause();
            for (float time = 0f; time < end; time += Time.deltaTime)
            {
                int count = 0;
                foreach (var drop in drops)
                {
                    float age = time - drop.startTime;
                    if (age < 0f) break;
                    float size = drop.size;
                    if (age < drop.duration)
                    {
                        float t = age / drop.duration;
                        float height = drop.distance * (1f - t * t);
                        Vector2 offset = Vector2.up * (height + size * 0.43f);
                        buffer[count++] = Drop(drop.target + offset, size, 0f, Mathf.Min(1f, age * 25f));
                    }
                    else if (age < drop.duration + splashDuration)
                    {
                        float t = (age - drop.duration) / splashDuration;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            Vector2 arc = new Vector2(side * 1.3f * t, (4f + side * 0.6f) * t * (1f - t));
                            buffer[count++] = Drop(drop.target + size * arc, size * 0.55f, side * (145f - 110f * t), 1f - t);
                        }
                    }
                }
                particles.SetParticles(buffer, count);
                yield return null;
            }
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private static ParticleSystem.Particle Drop(Vector2 position, float size, float angle, float alpha)
        {
            return new ParticleSystem.Particle
            {
                position = position,
                startSize = size,
                rotation = angle,
                startColor = new Color(1f, 1f, 1f, alpha),
                startLifetime = 1f,
                remainingLifetime = 1f
            };
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            if (particles != null) particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
