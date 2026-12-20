using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

namespace MyFreshMushroom
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(RectTransform), typeof(CanvasGroup))]
    public sealed class ForestAreaPanelLayer : MonoBehaviour
    {
        [SerializeField] private ForestGridView forest;
        [SerializeField] private GameManager session;
        [SerializeField] private WorldInteractionController worldInput;
        [SerializeField] private Camera worldCamera;
        [SerializeField] private ForestAreaPanel panelPrefab;
        [SerializeField, Min(0.01f)] private float referenceOrthographicSize = 8f;
        [SerializeField, Min(0.01f)] private float baseScale = 1f;
        [SerializeField, Min(0.01f)] private float minimumScale = 0.72f;
        [SerializeField, Min(0.01f)] private float maximumScale = 1.24f;

        private readonly List<(ForestAreaState Area, ForestAreaPanel Panel, RectTransform Rect, Vector2 Anchor)> panels
            = new List<(ForestAreaState, ForestAreaPanel, RectTransform, Vector2)>();
        private readonly KoreanUiFont font = new KoreanUiFont();
        private RectTransform layerRect;
        private CanvasGroup group;
        private ExplorationService exploration;

        private void OnEnable()
        {
            if (forest == null || session == null || worldInput == null || worldCamera == null || panelPrefab == null)
            {
                Debug.LogError("Forest area panels require a forest, session, world input, camera and panel prefab.", this);
                return;
            }
            if (!session.Initialize()) return;
            layerRect = (RectTransform)transform;
            group = GetComponent<CanvasGroup>();
            if (panels.Count == 0)
            {
                foreach (var area in session.ForestAreas.Values)
                {
                    if (!forest.TryGetPanelAnchor(area.Definition, out var anchor)) continue;
                    var panel = Instantiate(panelPrefab, layerRect);
                    panel.Initialize(area, font, worldInput, panels.Count);
                    panels.Add((area, panel, (RectTransform)panel.transform, anchor));
                }
            }
            exploration = session.Exploration;
            exploration.Changed += Refresh;
            exploration.CooldownChanged += Refresh;
            forest.RestorationPresentationChanged += Refresh;
            forest.RestorationPanelExiting += ExitPanel;
            forest.RestorationPanelEntering += EnterPanel;
            worldInput.AreaClicked += ClickPanel;
            worldInput.AreaSelectionChanged += RefreshSelection;
            foreach (var item in panels) item.Panel.SyncPresentation(item.Area == forest.PresentingArea);
            Refresh();
            RefreshSelection();
            PositionPanels();
        }

        private void OnDisable()
        {
            if (exploration == null) return;
            exploration.Changed -= Refresh;
            exploration.CooldownChanged -= Refresh;
            forest.RestorationPresentationChanged -= Refresh;
            forest.RestorationPanelExiting -= ExitPanel;
            forest.RestorationPanelEntering -= EnterPanel;
            worldInput.AreaClicked -= ClickPanel;
            worldInput.AreaSelectionChanged -= RefreshSelection;
            foreach (var item in panels)
                if (item.Panel != null) item.Panel.ResetMotion();
            exploration = null;
        }

        private void OnDestroy() => font.Dispose();

        private void ClickPanel(ForestAreaState area)
        {
            foreach (var item in panels)
                if (item.Area == area) item.Panel.Click();
        }

        private void ExitPanel(ForestAreaState area, Sequence sequence)
        {
            foreach (var item in panels)
                if (item.Area == area) item.Panel.Exit(sequence);
        }

        private void EnterPanel(ForestAreaState area, Sequence sequence)
        {
            foreach (var item in panels)
                if (item.Area == area) item.Panel.Enter(area, sequence);
        }

        private void RefreshSelection()
        {
            var selectedArea = worldInput.SelectedArea;
            foreach (var item in panels) item.Panel.SetSelected(item.Area == selectedArea);
        }

        private void Refresh()
        {
            bool show = !exploration.IsExploring;
            group.alpha = show ? 1f : 0f;
            group.blocksRaycasts = show && worldInput.CanSelectForestArea;
            group.interactable = group.blocksRaycasts;
            foreach (var item in panels)
            {
                if (!show)
                {
                    item.Panel.ResetMotion();
                    continue;
                }
                if (item.Area == forest.PresentingArea) continue;
                item.Panel.SyncPresentation(false);
                item.Panel.Refresh(item.Area);
            }
        }

        private void LateUpdate()
        {
            if (exploration == null || exploration.IsExploring) return;
            bool interactable = worldInput.CanSelectForestArea;
            if (group.interactable != interactable)
            {
                group.interactable = interactable;
                group.blocksRaycasts = interactable;
            }
            PositionPanels();
        }

        private void PositionPanels()
        {
            var hovered = worldInput.GetHoveredArea();
            float scale = Mathf.Clamp(baseScale * referenceOrthographicSize / worldCamera.orthographicSize,
                minimumScale, Mathf.Max(minimumScale, maximumScale));
            foreach (var item in panels)
            {
                Vector3 point = worldCamera.WorldToScreenPoint(forest.transform.TransformPoint(item.Anchor));
                item.Panel.UpdateMotion(hovered == item.Area.Definition,
                    !exploration.IsExploring && item.Area.IsExplorationUnlocked && item.Area.RemainingCooldownSeconds <= 0);
                // Compose screen pixels before Canvas scaling. The overlay clips each graphic
                // at the screen edge, even when the bottom pivot is outside the viewport.
                point.y += item.Panel.OffsetPixels;
                bool projected = RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    layerRect, point, null, out var localPoint);
                bool visible = projected && point.z > 0;
                if (item.Panel.gameObject.activeSelf != visible) item.Panel.gameObject.SetActive(visible);
                if (!visible) continue;
                if (item.Rect.anchoredPosition != localPoint) item.Rect.anchoredPosition = localPoint;
                float animatedScale = scale * item.Panel.Scale;
                if (item.Rect.localScale.x != animatedScale) item.Rect.localScale = Vector3.one * animatedScale;
            }
        }
    }
}
