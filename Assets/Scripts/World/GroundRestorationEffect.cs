using System;
using DG.Tweening;
using UnityEngine;

namespace MyFreshMushroom
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class GroundRestorationEffect : MonoBehaviour
    {
        private static readonly int ProgressId = Shader.PropertyToID("_RestorationProgress");
        private static readonly int FootprintId = Shader.PropertyToID("_RestorationFootprint");
        private static readonly int EdgeId = Shader.PropertyToID("_RestorationEdge");

        [SerializeField, Min(0f)] private float duration = 2.5f;
        [SerializeField, Min(0.1f), Tooltip("Playback rate for the ground and all object animations, including delays.")]
        private float playbackSpeed = 1f;
        [SerializeField, Tooltip("Restoration origin within the sprite bounds. (0, 0) is bottom left.")]
        private Vector2 centre = new Vector2(0.5f, 0.5f);
        [SerializeField, Min(0.01f), Tooltip("Approximate number of noise cells across the restoration radius.")]
        private float noiseScale = 5f;
        [SerializeField, Range(0f, 0.5f)] private float noiseStrength = 0.28f;
        [SerializeField, Range(0.001f, 0.2f)] private float edgeSoftness = 0.035f;
        [SerializeField, Range(0f, 1f), Tooltip("Preview the dissolve in Edit Mode.")]
        private float previewProgress;
        [SerializeField] private RestorationGroup branches = new RestorationGroup(-0.2f, 0.9f, 0.1f, Ease.InQuad);
        [SerializeField, Tooltip("Objects already present in the incoming appearance.")]
        private GameObject[] sharedObjects = Array.Empty<GameObject>();

        private SpriteRenderer ground;
        private MaterialPropertyBlock properties;
        private Sequence tween;
        private float progress;
        private bool restored;

        private void OnEnable()
        {
            ground = GetComponent<SpriteRenderer>();
            if (Application.IsPlaying(gameObject))
                ApplySettings(restored ? 1f : 0f);
            else
                ApplySettings(previewProgress);
        }

        private void OnDisable()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall -= RefreshPreview;
#endif
            tween?.Kill(true);
        }

#if UNITY_EDITOR
        internal void UsePreviewClock()
        {
            tween.SetUpdate(UpdateType.Manual, true);
        }

        internal void AdvancePreview(float deltaTime, float speed)
        {
            // Native Inspector menus can block the player loop for several seconds.
            float step = Mathf.Min(deltaTime, 0.05f) * speed;
            tween?.ManualUpdate(step, step);
        }

        private void OnValidate()
        {
            // OnValidate can run during asset loading. Touch the renderer on the editor's next update.
            UnityEditor.EditorApplication.delayCall -= RefreshPreview;
            UnityEditor.EditorApplication.delayCall += RefreshPreview;
        }

        private void RefreshPreview()
        {
            if (this != null && isActiveAndEnabled && !Application.IsPlaying(gameObject))
            {
                ApplySettings(previewProgress);
                UnityEditor.SceneView.RepaintAll();
            }
        }
#endif

        internal bool TryPlay(RestorationObjects incoming, Action finished)
        {
            if (!isActiveAndEnabled || tween != null || restored || duration <= 0f || ground == null || !ground.enabled
                || ground.sprite == null || ground.sharedMaterial == null
                || !ground.sharedMaterial.HasProperty(ProgressId))
                return false;

            ApplySettings(0f);
            tween = DOTween.Sequence()
                .SetUpdate(true)
                .SetAutoKill(true)
                .OnKill(() =>
                {
                    tween = null;
                    ApplyRestoredState();
                    finished();
                });
            tween.Insert(0f, DOTween.To(() => progress, SetProgress, 1f, duration).SetEase(Ease.Linear));
            branches.Insert(tween, ArrivalTime, RestorationMotion.Remove);
            if (incoming != null)
            {
                foreach (var shared in sharedObjects)
                    if (shared != null) shared.SetActive(false);
                // The restored ground stays visible beneath the dissolving overlay (render queue 3001).
                incoming.InsertInto(tween, ArrivalTime);
            }
            tween.timeScale = Mathf.Max(0.1f, playbackSpeed);
            tween.Play();
            return true;
        }

        private float ArrivalTime(Vector3 position)
        {
            // Invert the shader's linear threshold at mean noise, in world XY like RestorationOffset.
            var footprint = properties.GetVector(FootprintId);
            var edge = properties.GetVector(EdgeId);
            float distance = Vector2.Distance(position, new Vector2(footprint.x, footprint.y)) * footprint.z;
            return duration * Mathf.InverseLerp(-edge.y, 1f + edge.x + edge.y, distance);
        }

        internal void FinishImmediately()
        {
            if (tween != null) tween.Kill(true);
            else ApplyRestoredState();
        }

        private void ApplyRestoredState()
        {
            if (restored) return;
            restored = true;
            if (ground == null) ground = GetComponent<SpriteRenderer>();
            if (ground == null) return;
            if (properties != null) SetProgress(1f);
            ground.enabled = false;
        }

        private void ApplySettings(float value)
        {
            if (ground == null || ground.sprite == null) return;
            var bounds = ground.localBounds;
            var localCentre = new Vector3(Mathf.Lerp(bounds.min.x, bounds.max.x, centre.x),
                Mathf.Lerp(bounds.min.y, bounds.max.y, centre.y), bounds.center.z);
            Vector2 worldCentre = transform.TransformPoint(localCentre);
            float radiusSquared = 0f;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            {
                var localCorner = bounds.center + new Vector3(x * bounds.extents.x, y * bounds.extents.y);
                Vector2 worldCorner = transform.TransformPoint(localCorner);
                radiusSquared = Mathf.Max(radiusSquared, (worldCorner - worldCentre).sqrMagnitude);
            }

            properties ??= new MaterialPropertyBlock();
            ground.GetPropertyBlock(properties);
            properties.SetVector(FootprintId, new Vector4(worldCentre.x, worldCentre.y,
                1f / Mathf.Max(0.0001f, Mathf.Sqrt(radiusSquared)), Mathf.Max(0.01f, noiseScale)));
            properties.SetVector(EdgeId, new Vector4(Mathf.Clamp(noiseStrength, 0f, 0.5f),
                Mathf.Clamp(edgeSoftness, 0.001f, 0.2f)));
            SetProgress(value);
        }

        private void SetProgress(float value)
        {
            if (ground == null) return;
            progress = Mathf.Clamp01(value);
            properties.SetFloat(ProgressId, progress);
            ground.SetPropertyBlock(properties);
        }
    }
}
