using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MyFreshMushroom
{
    public sealed class ExplorationRewardFeedback : MonoBehaviour
    {
        [SerializeField] private TMP_Text amount;
        [SerializeField] private Image icon;
        [SerializeField] private CanvasGroup group;
        [SerializeField, Min(0.01f)] private float duration = 0.9f;
        [SerializeField, Min(0f)] private float riseDistance = 48f;
        [SerializeField, Range(0f, 0.99f)] private float fadeStart = 0.45f;

        private Canvas canvas;
        private Camera worldCamera;
        private Vector3 worldPosition;
        private Tween animationTween;

        internal void Play(Canvas targetCanvas, Camera camera, Vector3 position, int quantity, Sprite sprite)
        {
            canvas = targetCanvas;
            worldCamera = camera;
            worldPosition = position;
            animationTween?.Kill();
            amount.text = quantity.ToString();
            icon.sprite = sprite;
            group.alpha = 1f;
            UpdatePosition(0f);
            foreach (var binding in GetComponentsInChildren<UIFontBinding>())
            {
                binding.ApplyOutline(new Color32(72, 41, 22, 255), 0.4f);
                binding.GetComponent<TMP_Text>().color = new Color32(255, 249, 212, 255);
            }
            transform.localScale = Vector3.one * 0.8f;
            animationTween = DOTween.Sequence()
                .SetUpdate(UpdateType.Late, true)
                .Append(DOVirtual.Float(0f, riseDistance, duration, UpdatePosition).SetEase(Ease.OutCubic))
                .Insert(0f, transform.DOScale(1.24f, 0.2f).SetEase(Ease.OutBack, 2f))
                .Insert(duration * fadeStart, group.DOFade(0f, duration * (1f - fadeStart))
                    .SetEase((time, length, _, _) => Mathf.SmoothStep(0f, 1f, time / length)))
                .OnComplete(() => Destroy(gameObject));
        }

        private void OnDestroy() => animationTween?.Kill();

        private void UpdatePosition(float rise)
        {
            if (canvas == null || worldCamera == null) return;
            var screenPoint = worldCamera.WorldToScreenPoint(worldPosition);
            var uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform,
                screenPoint, uiCamera, out var localPosition))
                transform.localPosition = localPosition + Vector2.up * rise;
        }
    }
}
