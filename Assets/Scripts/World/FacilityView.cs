using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

namespace MyFreshMushroom
{
    [RequireComponent(typeof(SpriteRenderer), typeof(PolygonCollider2D), typeof(LineRenderer))]
    public sealed class FacilityView : MonoBehaviour
    {
        [SerializeField] private GameObject waterIndicatorPrefab;
        [SerializeField] private GameObject harvestIndicatorPrefab;
        private SpriteRenderer waterIndicator;
        private SpriteRenderer harvestIndicator;
        private SpriteRenderer activeIndicator;
        private Tween indicatorFloat;
        private Tween indicatorScale;
        private bool indicatorHovered;
        private float indicatorAnchor;
        private const float FloatAmplitude = 0.05f;
        private const float CenterSeconds = 0.15f;
        private CultivationService cultivation;
        private TutorialManager tutorial;
        public FacilityState State { get; private set; }
        public int SortingOrder => GetComponent<SpriteRenderer>().sortingOrder;
        private LineRenderer outline;
        private SpriteRenderer growthOverlay;
        private Tween harvestAnimation;
        private GrowthStage displayedStage;
        private bool selected;
        private bool tutorialTarget;

        public void Initialize(FacilityState state, ForestGrid grid)
        {
            State = state;
            name = state.Definition.DisplayName;
            outline = GetComponent<LineRenderer>();
            outline.sharedMaterial = GetComponent<SpriteRenderer>().sharedMaterial;
            outline.useWorldSpace = false;
            outline.loop = true;
            outline.widthMultiplier = 0.035f;
            outline.startColor = outline.endColor = new Color(1, 0.87f, 0.35f);
            outline.positionCount = 4;
            var overlay = new GameObject("Growth", typeof(SpriteRenderer));
            overlay.transform.SetParent(transform, false);
            growthOverlay = overlay.GetComponent<SpriteRenderer>();
            RefreshPlacement(grid);
            RefreshOutline();
            State.Cultivation.Changed += RefreshGrowth;
            RefreshGrowth();
        }

        internal void BindIndicator(CultivationService service, TutorialManager rules)
        {
            if (State.Definition.Kind != FacilityKind.CultivationShelf || cultivation != null) return;
            cultivation = service;
            cultivation.Watered += OnWatered;
            cultivation.Harvested += OnHarvested;
            tutorial = rules;
            indicatorAnchor = GetComponent<SpriteRenderer>().sprite.bounds.max.y;
            waterIndicator = Instantiate(waterIndicatorPrefab, transform).GetComponent<SpriteRenderer>();
            harvestIndicator = Instantiate(harvestIndicatorPrefab, transform).GetComponent<SpriteRenderer>();
            waterIndicator.gameObject.SetActive(false);
            harvestIndicator.gameObject.SetActive(false);
            State.Cultivation.Changed += RefreshIndicator;
            if (tutorial != null) tutorial.Changed += RefreshIndicator;
            RefreshIndicator();
        }

        private void OnWatered(FacilityState facility)
        {
            if (facility == State && isActiveAndEnabled && TryGetComponent(out WateringEffect effect))
                effect.Play(State.Definition.WateringSurface);
        }

        private void OnHarvested(HarvestResult result)
        {
            if (result.Facility != State || !isActiveAndEnabled) return;
            harvestAnimation?.Kill();
            harvestAnimation = HarvestEffect.Play(GetComponent<SpriteRenderer>(), State.Definition.SupportedMushroom,
                result.Quantity, GetComponentInParent<ForestGridView>());
        }

        private void RefreshIndicator()
        {
            if (!isActiveAndEnabled) return;
            var next = cultivation.CanWater(State) ? waterIndicator
                : cultivation.CanHarvest(State) ? harvestIndicator : null;
            if (next == activeIndicator) return;

            var previous = activeIndicator;
            activeIndicator = next;
            indicatorHovered = false;
            indicatorFloat?.Kill();
            indicatorScale?.Kill();
            var crop = State.Cultivation;
            if (next == null && ((previous == waterIndicator && crop.HasBeenWatered)
                || (previous == harvestIndicator && crop.Stage == GrowthStage.Empty)))
            {
                indicatorScale = DOTween.Sequence().SetUpdate(true)
                    .Append(previous.transform.DOScale(1.12f, 0.08f).SetEase(Ease.OutQuad))
                    .Append(previous.transform.DOScale(0f, 0.16f).SetEase(Ease.InQuad))
                    .OnComplete(() => previous.gameObject.SetActive(false));
                return;
            }

            waterIndicator.gameObject.SetActive(next == waterIndicator);
            harvestIndicator.gameObject.SetActive(next == harvestIndicator);
            if (next == null) return;
            next.transform.localScale = Vector3.one;
            StartIndicatorFloat();
        }

        private void StartIndicatorFloat()
        {
            var target = activeIndicator.transform;
            const float period = 3.5f;
            target.localPosition = Vector3.up * (indicatorAnchor - FloatAmplitude);
            indicatorFloat = target.DOLocalMoveY(indicatorAnchor + FloatAmplitude, period * 0.5f)
                .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true);
            indicatorFloat.Goto(period * 0.25f, true);
        }

        internal bool HasActiveIndicator => activeIndicator != null;

        internal bool ContainsIndicator(Vector2 point)
        {
            if (activeIndicator == null) return false;
            var bounds = activeIndicator.bounds;
            // Keep the initial hit valid while the bubble moves back to its anchor.
            if (indicatorHovered)
            {
                bounds.center += transform.TransformVector(Vector3.up * (indicatorAnchor - activeIndicator.transform.localPosition.y));
                bounds.Expand(Vector3.up * (2f * FloatAmplitude * Mathf.Abs(transform.lossyScale.y)));
            }
            return bounds.Contains(new Vector3(point.x, point.y, bounds.center.z));
        }

        internal void SetIndicatorHovered(bool hovered)
        {
            if (activeIndicator == null || indicatorHovered == hovered) return;
            indicatorHovered = hovered;
            indicatorFloat?.Kill();
            indicatorScale?.Kill();
            var target = activeIndicator.transform;
            bool needsCenter = !Mathf.Approximately(target.localPosition.y, indicatorAnchor);
            if (needsCenter)
            {
                indicatorFloat = target.DOLocalMoveY(indicatorAnchor, CenterSeconds).SetEase(Ease.OutQuad).SetUpdate(true);
                if (!hovered) indicatorFloat.OnComplete(StartIndicatorFloat);
            }
            else if (!hovered) StartIndicatorFloat();
            indicatorScale = target.DOScale(hovered ? 1.03f : 1f, 0.2f)
                .SetEase(Ease.OutQuad).SetUpdate(true);
            if (hovered && needsCenter) indicatorScale.SetDelay(CenterSeconds);
        }

        internal void RefreshPlacement(ForestGrid grid)
        {
            harvestAnimation?.Kill();
            Vector2 origin = State.Origin;
            Vector2 size = State.Footprint;
            Vector2 centre = grid.GridToWorld(origin + size * 0.5f);
            transform.localPosition = centre;

            var body = GetComponent<SpriteRenderer>();
            body.sprite = State.Definition.Sprite;
            body.flipX = State.IsFlipped;
            // Lower ground anchors draw in front; picking uses the same order.
            body.sortingOrder = 1000 - Mathf.RoundToInt(centre.y * 100);
            RefreshClickShape(body.sprite, body.flipX);

            outline.sortingOrder = body.sortingOrder - 1;
            outline.SetPosition(0, grid.GridToWorld(origin) - centre);
            outline.SetPosition(1, grid.GridToWorld(origin + new Vector2(size.x, 0)) - centre);
            outline.SetPosition(2, grid.GridToWorld(origin + size) - centre);
            outline.SetPosition(3, grid.GridToWorld(origin + new Vector2(0, size.y)) - centre);
            growthOverlay.sortingOrder = body.sortingOrder + 1;
            growthOverlay.flipX = State.IsFlipped;
        }

        private void RefreshClickShape(Sprite sprite, bool flipped)
        {
            var collider = GetComponent<PolygonCollider2D>();
            int shapeCount = sprite.GetPhysicsShapeCount();
            var points = new List<Vector2>();
            collider.pathCount = Mathf.Max(1, shapeCount);
            if (shapeCount == 0)
            {
                // Preserve selection for sprites imported without a physics shape.
                Bounds bounds = sprite.bounds;
                points.Add(new Vector2(bounds.min.x, bounds.min.y));
                points.Add(new Vector2(bounds.min.x, bounds.max.y));
                points.Add(new Vector2(bounds.max.x, bounds.max.y));
                points.Add(new Vector2(bounds.max.x, bounds.min.y));
            }

            for (int path = 0; path < collider.pathCount; path++)
            {
                if (shapeCount > 0) sprite.GetPhysicsShape(path, points);
                if (flipped)
                {
                    for (int i = 0; i < points.Count; i++)
                        points[i] = new Vector2(-points[i].x, points[i].y);
                    points.Reverse();
                }
                collider.SetPath(path, points);
            }
        }

        public void SetSelected(bool selected)
        {
            this.selected = selected;
            RefreshOutline();
        }

        public void SetTutorialTarget(bool target)
        {
            tutorialTarget = target;
            RefreshOutline();
        }

        private void RefreshOutline()
        {
            if (outline == null) return;
            outline.enabled = selected || tutorialTarget;
            outline.startColor = outline.endColor = selected ? new Color(1, 0.87f, 0.35f)
                : new Color(0.35f, 0.88f, 0.95f);
        }

        private void RefreshGrowth()
        {
            var crop = State.Cultivation;
            if (displayedStage == crop.Stage && growthOverlay.sprite != null) return;
            displayedStage = crop.Stage;
            growthOverlay.sprite = crop.Mushroom != null ? crop.Mushroom.GetGrowthStageSprite(crop.Stage) : null;
            growthOverlay.enabled = growthOverlay.sprite != null;
        }

        private void OnEnable()
        {
            if (cultivation != null) RefreshIndicator();
        }

        private void OnDisable()
        {
            harvestAnimation?.Kill();
            indicatorFloat?.Kill();
            indicatorScale?.Kill();
            activeIndicator = null;
            if (waterIndicator != null) waterIndicator.gameObject.SetActive(false);
            if (harvestIndicator != null) harvestIndicator.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (tutorial != null) tutorial.Changed -= RefreshIndicator;
            if (cultivation != null) cultivation.Watered -= OnWatered;
            if (cultivation != null) cultivation.Harvested -= OnHarvested;
            if (State == null) return;
            State.Cultivation.Changed -= RefreshGrowth;
            State.Cultivation.Changed -= RefreshIndicator;
        }
    }
}
