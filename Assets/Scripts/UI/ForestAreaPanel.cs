using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace MyFreshMushroom
{
    public sealed class ForestAreaPanel : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private Text areaName;
        [SerializeField] private Text status;
        [SerializeField] private Image icon;
        [SerializeField] private Sprite lockedIcon;
        [SerializeField] private Sprite availableIcon;
        [SerializeField] private Sprite cooldownIcon;
        [SerializeField] private Color lockedColor = new Color32(198, 208, 202, 255);
        [SerializeField] private Color availableColor = Color.white;
        [SerializeField] private Color cooldownColor = new Color32(255, 167, 161, 255);
        private Color normalBackgroundColor;
        [Header("Pointer")]
        [SerializeField, Min(1f)] private float hoverScale = 1.05f;
        [SerializeField, Min(0.01f)] private float hoverSeconds = 0.2f;
        [SerializeField, Range(0.1f, 1f)] private float pressScale = 0.95f;
        [SerializeField, Min(0.01f)] private float pressSeconds = 0.07f;
        [SerializeField, Min(0.01f)] private float releaseSeconds = 0.12f;
        [Header("Exploration")]
        [SerializeField, Min(0f)] private float floatPixels = 4f;
        [SerializeField, Min(0.1f)] private float floatPeriod = 3.5f;
        [SerializeField, Min(0f)] private float staggerSeconds = 0.37f;
        [SerializeField, Min(0.01f)] private float centerSeconds = 0.15f;
        [Header("Restoration")]
        [SerializeField, Min(0f)] private float exitPixels = 15f;
        [SerializeField, Min(0.01f)] private float exitSeconds = 0.3f;
        [SerializeField, Range(0.1f, 1f)] private float entryScale = 0.8f;
        [SerializeField, Min(1f)] private float peakScale = 1.05f;
        [SerializeField, Min(0.01f)] private float entrySeconds = 0.3f;
        [SerializeField, Min(0.01f)] private float settleSeconds = 0.2f;

        private CanvasGroup opacity;
        private Tween sizeTween;
        private Tween motion;
        private bool hovered, pressing, floating, presenting;
        private float startDelay;
        internal ForestAreaData Definition { get; private set; }
        internal float Scale { get; private set; } = 1f;
        internal float OffsetPixels { get; private set; }

        internal void Initialize(ForestAreaState area, KoreanUiFont font, WorldInteractionController input, int index)
        {
            Definition = area.Definition;
            if (!TryGetComponent(out opacity)) opacity = gameObject.AddComponent<CanvasGroup>();
            startDelay = index * staggerSeconds % floatPeriod;
            normalBackgroundColor = button.colors.normalColor;
            font.Apply(areaName);
            font.Apply(status);
            areaName.text = area.Definition.DisplayName;
            button.onClick.AddListener(() => input.SelectAreaFromPanel(area));
        }

        internal void UpdateMotion(bool hover, bool available)
        {
            if (presenting || !isActiveAndEnabled) return;
            bool hoverChanged = hovered != hover;
            hovered = hover;
            bool shouldFloat = available && !hover;
            if (floating != shouldFloat)
            {
                floating = shouldFloat;
                motion?.Kill();
                if (floating)
                {
                    if (!Mathf.Approximately(OffsetPixels, 0f))
                        motion = MoveTo(0f, centerSeconds).SetUpdate(true).OnComplete(StartFloat);
                    else if (startDelay > 0f) motion = DOVirtual.DelayedCall(startDelay, StartFloat);
                    else StartFloat();
                    startDelay = 0f;
                }
                else
                {
                    motion = MoveTo(0f, centerSeconds).SetUpdate(true);
                }
            }
            if (!hoverChanged || pressing) return;
            sizeTween?.Kill();
            sizeTween = Resize(hover ? hoverScale : 1f, hoverSeconds).SetUpdate(true);
            if (hover && !Mathf.Approximately(OffsetPixels, 0f)) sizeTween.SetDelay(centerSeconds);
        }

        private void StartFloat()
        {
            // Start the sine at its midpoint, without jumping to the lower extreme.
            motion = DOVirtual.Float(-floatPixels, floatPixels, floatPeriod * 0.5f, y => OffsetPixels = y)
                .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true);
            motion.Goto(floatPeriod * 0.25f, true);
        }

        private Tween Resize(float end, float seconds) =>
            DOTween.To(() => Scale, value => Scale = value, end, seconds).SetEase(Ease.OutQuad);

        private Tween MoveTo(float end, float seconds) =>
            DOTween.To(() => OffsetPixels, y => OffsetPixels = y, end, seconds).SetEase(Ease.OutQuad);

        internal void Click()
        {
            if (presenting || !isActiveAndEnabled) return;
            sizeTween?.Kill();
            pressing = true;
            sizeTween = Resize(pressScale, pressSeconds).SetUpdate(true).OnComplete(() =>
            {
                pressing = false;
                sizeTween = Resize(hovered ? hoverScale : 1f, releaseSeconds).SetUpdate(true);
            });
        }

        internal void Exit(Sequence sequence)
        {
            StopMotion();
            presenting = true;
            sequence.SetLink(gameObject, LinkBehaviour.KillOnDisable);
            sequence.Append(MoveTo(OffsetPixels + exitPixels, exitSeconds))
                .Join(opacity.DOFade(0f, exitSeconds).SetEase(Ease.OutQuad));
        }

        internal void Enter(ForestAreaState area, Sequence sequence)
        {
            Refresh(area);
            OffsetPixels = 0f;
            Scale = entryScale;
            sequence.SetLink(gameObject, LinkBehaviour.KillOnDisable);
            sequence.Append(Resize(peakScale, entrySeconds))
                .Join(opacity.DOFade(1f, entrySeconds).SetEase(Ease.OutQuad))
                .Append(Resize(1f, settleSeconds));
        }

        internal void SyncPresentation(bool active)
        {
            if (presenting == active) return;
            StopMotion();
            presenting = active;
            opacity.alpha = active ? 0f : 1f;
            OffsetPixels = 0f;
            Scale = 1f;
        }

        private void StopMotion()
        {
            sizeTween?.Kill();
            motion?.Kill();
            sizeTween = motion = null;
            hovered = pressing = floating = false;
        }

        private void OnDisable() => ResetMotion();

        internal void ResetMotion()
        {
            StopMotion();
            if (presenting && opacity != null) opacity.alpha = 0f;
            OffsetPixels = 0f;
            Scale = 1f;
        }

        internal void SetSelected(bool selected)
        {
            var colors = button.colors;
            colors.normalColor = selected ? colors.highlightedColor : normalBackgroundColor;
            button.colors = colors;
        }

        internal void Refresh(ForestAreaState area)
        {
            if (!area.IsExplorationUnlocked)
            {
                string label = area.CompletedRestorationStages < area.Definition.RestorationStages.Count
                    ? "복원 필요" : "탐험 잠김";
                SetStatus(label, lockedIcon, lockedColor);
            }
            else if (area.RemainingCooldownSeconds > 0)
            {
                double seconds = Math.Ceiling(area.RemainingCooldownSeconds);
                SetStatus($"재탐험 {Math.Floor(seconds / 60):00}:{seconds % 60:00}", cooldownIcon, cooldownColor);
            }
            else
            {
                SetStatus("탐험 가능", availableIcon, availableColor);
            }
        }

        private void SetStatus(string label, Sprite sprite, Color color)
        {
            status.text = label;
            status.color = color;
            icon.sprite = sprite;
            icon.color = color;
        }
    }
}
