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
        [SerializeField, Tooltip("Restoration origin within the sprite bounds. (0, 0) is bottom left.")]
        private Vector2 centre = new Vector2(0.5f, 0.5f);
        [SerializeField, Min(0.01f), Tooltip("Approximate number of noise cells across the restoration radius.")]
        private float noiseScale = 5f;
        [SerializeField, Range(0f, 0.5f)] private float noiseStrength = 0.28f;
        [SerializeField, Range(0.001f, 0.2f)] private float edgeSoftness = 0.035f;
        [SerializeField, Range(0f, 1f), Tooltip("Preview the dissolve in Edit Mode.")]
        private float previewProgress;

        private SpriteRenderer ground;
        private MaterialPropertyBlock properties;
        private Tween tween;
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
            tween?.Kill();
        }

#if UNITY_EDITOR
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

        internal bool TryPlay(Action finished)
        {
            if (!isActiveAndEnabled || tween != null || restored || duration <= 0f || ground == null || !ground.enabled
                || ground.sprite == null || ground.sharedMaterial == null
                || !ground.sharedMaterial.HasProperty(ProgressId))
                return false;

            ApplySettings(0f);
            tween = DOTween.To(() => progress, SetProgress, 1f, duration)
                .SetEase(Ease.Linear)
                .SetUpdate(true)
                .SetAutoKill(true)
                .OnKill(() =>
                {
                    tween = null;
                    ApplyRestoredState();
                    finished();
                });
            tween.Play();
            return true;
        }

        internal void FinishImmediately()
        {
            if (tween != null) tween.Kill();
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
            progress = Mathf.Clamp01(value);
            properties.SetFloat(ProgressId, progress);
            ground.SetPropertyBlock(properties);
        }
    }
}
