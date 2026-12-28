using DG.Tweening;
using UnityEngine;

namespace MyFreshMushroom
{
    internal static class HarvestEffect
    {
        private const float PopTime = 0.18f;
        private const float SettleTime = 0.36f;
        private const float AmountTime = SettleTime + 0.24f;
        private const float SporeLifetime = 0.5f;

        internal static Tween Play(SpriteRenderer body, MushroomData mushroom, int quantity, ForestGridView forest)
        {
            if (mushroom == null || body.sprite == null || quantity <= 0) return null;

            // The crop has already been cleared. Animate a visual copy without scaling the click shape.
            var root = new GameObject("Harvest").transform;
            root.SetParent(body.transform, false);
            var bounds = body.GetComponent<PolygonCollider2D>().bounds;
            Vector3 centre = body.transform.InverseTransformPoint(bounds.center);
            Vector3 extent = body.transform.InverseTransformVector(bounds.extents);
            var pivot = new GameObject("Bounce").transform;
            pivot.SetParent(root, false);
            pivot.localPosition = centre - Vector3.up * extent.y;
            var shelf = CreateSprite(pivot, body, body.sprite, 0);
            var crop = CreateSprite(pivot, body, mushroom.GetGrowthStageSprite(GrowthStage.Ready), 1);
            shelf.transform.localPosition = crop.transform.localPosition = -pivot.localPosition;
            shelf.flipX = crop.flipX = body.flipX;
            shelf.color = body.color;
            bool wasHidden = body.forceRenderingOff;
            body.forceRenderingOff = true;

            var random = new System.Random();
            var sequence = DOTween.Sequence().SetUpdate(true);
            sequence.Append(pivot.DOScale(new Vector3(1.06f, 0.87f, 1f), 0.1f).SetEase(Ease.OutQuad))
                .Append(pivot.DOScale(new Vector3(1.06f, 1.1f, 1f), 0.12f).SetEase(Ease.OutCubic))
                .Append(pivot.DOScale(Vector3.one, SettleTime - 0.22f).SetEase(Ease.InOutSine))
                .InsertCallback(PopTime, () =>
                {
                    crop.enabled = false;
                    AudioManager.PlayHarvest();
                    if (forest != null) EmitSpores(root, body, forest.SporeTexture, centre, extent, random);
                })
                .InsertCallback(SettleTime, () =>
                {
                    pivot.gameObject.SetActive(false);
                    body.forceRenderingOff = wasHidden;
                })
                .AppendInterval(PopTime + SporeLifetime - SettleTime)
                .InsertCallback(AmountTime, () =>
                {
                    if (forest != null && mushroom.Icon != null)
                        forest.ShowHarvestAmount(bounds.center + Vector3.up * bounds.extents.y, quantity, mushroom.Icon);
                })
                .OnKill(() =>
                {
                    if (body != null) body.forceRenderingOff = wasHidden;
                    if (root == null) return;
                    root.gameObject.SetActive(false);
                    Object.Destroy(root.gameObject);
                });

            if (mushroom.Icon != null)
            {
                int count = quantity / 2 + quantity % 2;
                int first = random.Next(count);
                for (int i = 0; i < count; i++)
                {
                    // Scatter within separate bands so neighbouring icons still have room.
                    float lane = 2f * (i + 0.18f + 0.64f * (float)random.NextDouble()) / count - 1f;
                    var icon = CreateSprite(root, body, mushroom.Icon, 2 + i);
                    AnimateIcon(sequence, icon, centre, extent, lane, i == first, random);
                }
            }
            return sequence;
        }

        internal static Texture2D CreateSporeTexture()
        {
            const int size = 16;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Harvest Spore", wrapMode = TextureWrapMode.Clamp
            };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float radius = new Vector2(x - 7.5f, y - 7.5f).magnitude;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((7.5f - radius) * 0.65f)));
            }
            texture.Apply(false, true);
            return texture;
        }

        private static void EmitSpores(Transform root, SpriteRenderer body, Texture2D texture,
            Vector3 centre, Vector3 extent, System.Random random)
        {
            float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
            var particles = root.gameObject.AddComponent<ParticleSystem>();
            particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.loop = false;
            main.useUnscaledTime = true;
            main.maxParticles = 10;
            var emission = particles.emission;
            emission.enabled = false;
            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0.25f, 1f, 1f, 0f));
            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = body.sharedMaterial;
            renderer.sortingLayerID = body.sortingLayerID;
            renderer.sortingOrder = body.sortingOrder + 1;
            var properties = new MaterialPropertyBlock();
            properties.SetTexture("_MainTex", texture);
            renderer.SetPropertyBlock(properties);

            particles.Play(false);
            int count = random.Next(6, 11);
            for (int i = 0; i < count; i++)
            {
                float lane = 2f * (i + Range(0.1f, 0.9f)) / count - 1f;
                particles.Emit(new ParticleSystem.EmitParams
                {
                    position = centre + new Vector3(lane * extent.x * 0.72f, extent.y * Range(0.1f, 0.55f), 0f),
                    velocity = new Vector3(lane * Range(0.6f, 1.3f), Range(0.65f, 1.8f), 0f),
                    startColor = Color.Lerp(new Color32(255, 224, 135, 255), new Color32(255, 253, 232, 255), Range(0f, 1f)),
                    startSize = Range(0.075f, 0.14f),
                    startLifetime = Range(0.3f, SporeLifetime)
                }, 1);
            }
        }

        private static SpriteRenderer CreateSprite(Transform parent, SpriteRenderer body, Sprite sprite, int order)
        {
            var renderer = new GameObject(sprite != null ? sprite.name : "Growth", typeof(SpriteRenderer))
                .GetComponent<SpriteRenderer>();
            renderer.transform.SetParent(parent, false);
            renderer.gameObject.layer = body.gameObject.layer;
            renderer.sprite = sprite;
            renderer.sharedMaterial = body.sharedMaterial;
            renderer.sortingLayerID = body.sortingLayerID;
            renderer.sortingOrder = body.sortingOrder + order;
            return renderer;
        }

        private static void AnimateIcon(Sequence sequence, SpriteRenderer icon, Vector3 centre, Vector3 extent,
            float lane, bool first, System.Random random)
        {
            float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

            var target = icon.transform;
            target.localScale = Vector3.zero;
            Vector3 origin = centre + new Vector3(extent.x * lane * 0.72f, extent.y * Range(0.08f, 0.5f), 0f);
            float drift = lane * Range(0.128f, 0.24f);
            float height = (Range(0.64f, 1.36f) + extent.y * 0.42f) * 0.8f;
            Vector3 dimensions = icon.sprite.bounds.size;
            float size = 0.46f * Range(0.88f, 1.12f) / Mathf.Max(0.01f, Mathf.Max(dimensions.x, dimensions.y));
            float delay = first ? 0f : Range(0.025f, 0.135f);
            float duration = Range(0.4f, 0.56f);
            sequence.Insert(PopTime + delay, DOVirtual.Float(0f, 1f, duration, t =>
            {
                const float apex = 0.6f;
                const float fadeStart = 0.76f;
                float rise = t / apex;
                target.localPosition = origin + new Vector3(drift * t, height * rise * (2f - rise), 0f);
                float fade = 1f - Mathf.SmoothStep(0f, 1f, (t - fadeStart) / (1f - fadeStart));
                target.localScale = Vector3.one * (size * Mathf.SmoothStep(0f, 1f, t / 0.2f) * fade);
                icon.color = new Color(1f, 1f, 1f, fade);
            }).SetEase(Ease.Linear));
        }
    }
}
