using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace MyFreshMushroom
{
    public sealed class WorldInteractionController : MonoBehaviour
    {
        [SerializeField] private ForestGridView forest;
        [SerializeField] private Camera worldCamera;
        [SerializeField] private ForestCamera forestCamera;
        [SerializeField] private EventSystem eventSystem;
        [SerializeField] private GameManager session;
        private bool ready;
        private bool pressed;
        private bool dragged;
        private FacilityView hoveredIndicator;
        private Vector2 pressPosition;
        private Vector2 previousPosition;
        private readonly List<RaycastResult> uiHits = new List<RaycastResult>();
        private readonly List<Collider2D> facilityHits = new List<Collider2D>();
        private FacilityData placementDefinition;
        private FacilityState movingFacility;
        private bool placementFlipped;
        private Vector2Int previewCell;
        private Vector2? pointerBeforePickup;
        public ForestAreaState SelectedArea { get; private set; }
        public event Action AreaSelectionChanged;
        internal event Action<ForestAreaState> AreaClicked;
        private PointerEventData pointerData;
        public bool IsPlacingFacility => placementDefinition != null;
        public event Action PlacementChanged;
        internal bool CanSelectForestArea => ready && isActiveAndEnabled && forest.isActiveAndEnabled
            && !IsPlacingFacility && !session.IsSettingsOpen && !session.IsGameplayPaused
            && !session.Exploration.IsExploring && !forest.IsPresentingRestoration;

        private void OnEnable()
        {
            if (forest == null || worldCamera == null || forestCamera == null || eventSystem == null || session == null)
            {
                Debug.LogError("WorldInteractionController requires forest, camera, EventSystem and GameManager references.", this);
                return;
            }
            forest.Initialize();
            if (!session.Initialize()) return;
            ready = true;
            forest.Selection.Changed += OnFacilitySelected;
            if (session.Tutorial != null) session.Tutorial.Changed += OnTutorialChanged;
        }

        private void OnDisable()
        {
            if (!ready) return;
            SetHoveredIndicator(null);
            forest.Selection.Changed -= OnFacilitySelected;
            if (session.Tutorial != null) session.Tutorial.Changed -= OnTutorialChanged;
            ready = pressed = dragged = false;
            // UI subscribers may already be destroyed during scene teardown.
            ClearPlacement();
            SelectedArea = null;
        }

        internal void SuspendForExploration()
        {
            CancelPlacement();
            SelectArea(null);
            enabled = false;
        }

        private void Update()
        {
            var mouse = Mouse.current;
            if (!ready) return;
            if (IsPlacingFacility && (!session.CanManageFacilities || Keyboard.current?.escapeKey.wasPressedThisFrame == true))
            {
                CancelPlacement();
                return;
            }
            if (SceneFade.IsRunning || session.IsSettingsOpen)
            {
                pressed = dragged = false;
                return;
            }
            if (mouse == null || forest.IsPresentingRestoration)
            {
                pressed = dragged = false;
                if (movingFacility == null) forest.HidePlacementPreview();
                return;
            }
            if (IsPlacingFacility && Keyboard.current?.rKey.wasPressedThisFrame == true) FlipPlacement();
            Vector2 pointer = mouse.position.ReadValue();
            bool canMoveCamera = !session.IsGameplayPaused;
            if (mouse.leftButton.wasPressedThisFrame)
            {
                pressed = CanPointAtWorld(pointer);
                dragged = false;
                pressPosition = previousPosition = pointer;
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0 && canMoveCamera && CanPointAtWorld(pointer)) forestCamera.Zoom(pointer, scroll);

            if (pressed)
            {
                if (!dragged && (pointer - pressPosition).sqrMagnitude > 25)
                {
                    dragged = true;
                    previousPosition = pressPosition;
                }
                if (dragged && canMoveCamera) forestCamera.Pan(previousPosition, pointer);
                previousPosition = pointer;
                if (mouse.leftButton.wasReleasedThisFrame)
                {
                    if (!dragged) TrySelectAtScreenPosition(pointer);
                    pressed = dragged = false;
                }
            }
            if (!IsPlacingFacility) return;
            // The OS moves the cursor before the Input System reports its new position.
            if (pointerBeforePickup.HasValue && pointer == pointerBeforePickup.Value) return;
            pointerBeforePickup = null;
            if (!dragged && CanPointAtWorld(pointer) && TryGetWorldPoint(pointer, out var worldPosition)
                && TryGetPlacementCell(worldPosition, out var cell))
                RefreshPlacementPreview(cell);
            else if (movingFacility == null) forest.HidePlacementPreview();
        }

        public void BeginConstruction(FacilityData definition)
        {
            if (!ready || IsPlacingFacility || !session.CanManageFacilities || !session.CanAffordFacility(definition)) return;
            BeginPlacement(definition, null);
        }

        public void BeginFacilityMove(FacilityState facility)
        {
            if (!ready || IsPlacingFacility || !session.CanMoveFacility(facility)) return;
            BeginPlacement(facility.Definition, facility);
            forest.SetFacilityVisible(facility, false);
            RefreshPlacementPreview(facility.Origin);

            var mouse = Mouse.current;
            pointerBeforePickup = mouse?.position.ReadValue();
            if (mouse == null || !Application.isFocused || Application.isBatchMode) return;

            Vector3 centre = forest.transform.TransformPoint(
                forest.Grid.GridToWorld((Vector2)facility.Origin + (Vector2)facility.Footprint * 0.5f));
            Vector2 screenPoint = worldCamera.WorldToScreenPoint(centre);
            if (!CanPointAtWorld(screenPoint))
            {
                forestCamera.Pan(screenPoint, worldCamera.pixelRect.center);
                screenPoint = worldCamera.WorldToScreenPoint(centre);
            }
            if (CanPointAtWorld(screenPoint)) mouse.WarpCursorPosition(screenPoint);
        }

        private void BeginPlacement(FacilityData definition, FacilityState facility)
        {
            pressed = dragged = false;
            placementDefinition = definition;
            movingFacility = facility;
            placementFlipped = facility != null && facility.IsFlipped;
            forest.SetGroundTilesVisible(true);
            PlacementChanged?.Invoke();
        }

        public void FlipPlacement()
        {
            if (!IsPlacingFacility) return;
            placementFlipped = !placementFlipped;
            if (movingFacility != null) RefreshPlacementPreview(previewCell);
        }

        private void RefreshPlacementPreview(Vector2Int cell)
        {
            previewCell = cell;
            var crop = movingFacility?.Cultivation;
            var growthSprite = crop?.Mushroom != null ? crop.Mushroom.GetGrowthStageSprite(crop.Stage) : null;
            bool valid = session.CanPlaceFacility(placementDefinition, cell, placementFlipped, movingFacility);
            forest.ShowPlacementPreview(placementDefinition, cell, placementFlipped, valid, growthSprite);
        }

        public void CancelPlacement()
        {
            if (ClearPlacement()) PlacementChanged?.Invoke();
        }

        private bool ClearPlacement()
        {
            if (!IsPlacingFacility) return false;
            if (movingFacility != null)
                forest.SetFacilityVisible(movingFacility, true);
            forest.SetGroundTilesVisible(false);
            placementDefinition = null;
            movingFacility = null;
            pointerBeforePickup = null;
            pressed = dragged = false;
            forest.HidePlacementPreview();
            return true;
        }

        private bool TryGetPlacementCell(Vector2 worldPosition, out Vector2Int cell)
        {
            Vector2Int footprint = placementDefinition.GetFootprint(placementFlipped);
            int margin = Mathf.Max(1, Mathf.Max(footprint.x, footprint.y));
            Vector2 localPosition = forest.transform.InverseTransformPoint(worldPosition);
            if (movingFacility != null)
            {
                // Keep the cursor over the same part of the facility as when it was picked up.
                localPosition -= forest.Grid.GridToWorld(((Vector2)movingFacility.Footprint - Vector2.one) * 0.5f);
            }
            return forest.Grid.TryWorldToCell(localPosition, out cell, margin);
        }

        private bool TryCompletePlacement(Vector2 worldPosition)
        {
            if (!TryGetPlacementCell(worldPosition, out var cell)) return false;
            var facility = movingFacility;
            bool placed = facility != null
                ? session.TryMoveFacility(facility, cell, placementFlipped)
                : session.TryBuildFacility(placementDefinition, cell, placementFlipped, out facility);
            if (!placed) return false;
            CancelPlacement();
            forest.Selection.Select(facility);
            return true;
        }

        private bool TryGetWorldPoint(Vector2 position, out Vector2 worldPosition)
        {
            var plane = new Plane(Vector3.forward, forest.transform.position);
            Ray ray = worldCamera.ScreenPointToRay(position);
            worldPosition = default;
            if (!plane.Raycast(ray, out float distance)) return false;
            worldPosition = ray.GetPoint(distance);
            return true;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) pressed = dragged = false;
        }

        private void OnTutorialChanged()
        {
            if (session.Tutorial.IsMessageOpen && session.Tutorial.GuidanceTarget != null)
                forestCamera.ShowWholeMap();
        }

        private void OnFacilitySelected(FacilityState facility)
        {
            if (facility != null) SelectArea(null);
        }

        private void SelectArea(ForestAreaState area)
        {
            if (ReferenceEquals(SelectedArea, area)) return;
            SelectedArea = area;
            AreaSelectionChanged?.Invoke();
        }

        internal void SelectAreaFromPanel(ForestAreaState area)
        {
            if (!CanSelectForestArea) return;
            SelectWorldTarget(null, area);
        }

        private void SelectWorldTarget(FacilityState facility, ForestAreaState area)
        {
            if (facility != null && (session.Cultivation.TryWater(facility)
                || session.Cultivation.TryHarvest(facility))) return;

            if (area != null) AreaClicked?.Invoke(area);
            forest.Selection.Select(facility);
            SelectArea(area);
        }

        public bool TrySelectAtScreenPosition(Vector2 position)
        {
            if (!ready || !isActiveAndEnabled || session.IsSettingsOpen
                || forest.IsPresentingRestoration || !CanPointAtWorld(position)) return false;

            if (!TryGetWorldPoint(position, out var worldPosition)) return false;
            if (IsPlacingFacility) return TryCompletePlacement(worldPosition);
            var candidate = FindFacilityAt(worldPosition);
            if (candidate == null && session.Tutorial?.IsMessageOpen == true) return false;
            ForestAreaState selectedArea = null;
            if (candidate == null)
            {
                var definition = forest.FindAreaAt(worldPosition);
                if (definition != null) session.ForestAreas.TryGetValue(definition.Id, out selectedArea);
            }
            SelectWorldTarget(candidate?.State, selectedArea);
            return true;
        }

        private FacilityView FindFacilityAt(Vector2 worldPosition)
        {
            if (session.Tutorial?.IsMessageOpen == true) return FindTutorialFacilityAt(worldPosition);
            var indicator = forest.FindIndicatorAt(worldPosition);
            if (indicator != null) return indicator;

            var filter = new ContactFilter2D { useTriggers = Physics2D.queriesHitTriggers };
            filter.SetLayerMask(Physics2D.DefaultRaycastLayers);
            Physics2D.OverlapPoint(worldPosition, filter, facilityHits);
            FacilityView candidate = null;
            foreach (var hit in facilityHits)
            {
                if (!hit.TryGetComponent(out FacilityView view) || view.State == null || view.transform.parent != forest.transform)
                    continue;
                if (candidate == null || view.SortingOrder > candidate.SortingOrder)
                    candidate = view;
            }
            return candidate;
        }

        private FacilityView FindTutorialFacilityAt(Vector2 worldPosition)
        {
            var tutorial = session.Tutorial;
            var target = tutorial.GuidanceTarget;
            if (target == null || tutorial.CanContinueMessage) return null;

            var view = forest.FindFacilityView(target);
            if (view == null || !view.isActiveAndEnabled) return null;
            // Match the spotlight even inside openings in the shelf's physics outline.
            var bounds = view.GetComponent<SpriteRenderer>().bounds;
            return view.ContainsIndicator(worldPosition) || bounds.Contains(
                new Vector3(worldPosition.x, worldPosition.y, bounds.center.z)) ? view : null;
        }

        private void SetHoveredIndicator(FacilityView view)
        {
            if (hoveredIndicator != null && hoveredIndicator != view) hoveredIndicator.SetIndicatorHovered(false);
            hoveredIndicator = view;
            if (view != null) view.SetIndicatorHovered(true);
        }

        internal ForestAreaData UpdateWorldHover()
        {
            FacilityView indicator = null;
            ForestAreaData area = null;
            if (ready && isActiveAndEnabled && forest.isActiveAndEnabled && !IsPlacingFacility
                && !session.IsSettingsOpen && !forest.IsPresentingRestoration && Mouse.current != null && !dragged)
            {
                Vector2 position = Mouse.current.position.ReadValue();
                if (!CanPointAtWorld(position))
                {
                    if (CanSelectForestArea && uiHits.Count > 0)
                        area = uiHits[0].gameObject.GetComponentInParent<ForestAreaPanel>()?.Definition;
                }
                else if (TryGetWorldPoint(position, out var point))
                {
                    var facility = FindFacilityAt(point);
                    if (facility != null && facility.HasActiveIndicator) indicator = facility;
                    if (indicator == null && CanSelectForestArea) area = forest.FindAreaAt(point);
                }
            }
            SetHoveredIndicator(indicator);
            return area;
        }

        private bool CanPointAtWorld(Vector2 position)
        {
            uiHits.Clear();
            if (!float.IsFinite(position.x) || !float.IsFinite(position.y) || !worldCamera.pixelRect.Contains(position))
                return false;
            // Raycast at this pointer position, even before the UI module updates its cache.
            pointerData ??= new PointerEventData(eventSystem);
            pointerData.Reset();
            pointerData.position = position;
            eventSystem.RaycastAll(pointerData, uiHits);
            return uiHits.Count == 0;
        }
    }
}
