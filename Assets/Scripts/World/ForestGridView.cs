using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

namespace MyFreshMushroom
{
    public sealed class ForestGridView : MonoBehaviour
    {
        [Serializable]
        private sealed class InitialFacility
        {
            public string instanceId;
            public FacilityData definition;
            public Vector2Int origin;
        }

        [Serializable]
        private sealed class AreaPlacement
        {
            public ForestAreaData definition;
            public Vector2 centre;
            public Vector2 size;
            public Vector2 panelOffset;
            public GameObject initialAppearancePrefab;
            [NonSerialized] public Transform appearanceRoot;
            [NonSerialized] public GameObject appliedPrefab;
            [NonSerialized] public GameObject appearance;
        }

        [SerializeField, Range(1, 128)] private int size = 16;
        [SerializeField] private Vector2 tileSize = new Vector2(1, 0.5f);
        [SerializeField] private Sprite groundSprite;
        [SerializeField] private Sprite groundTileOutline;
        [SerializeField] private Color groundTileOutlineColor = new Color32(64, 64, 64, 255);
        [SerializeField] private bool showGroundTiles;
        [SerializeField] private FacilityView facilityPrefab;
        [SerializeField] private Canvas rewardCanvas;
        [SerializeField] private ExplorationRewardFeedback harvestFeedbackPrefab;
        [SerializeField] private InitialFacility[] initialFacilities;
        [SerializeField] private Vector2Int[] unavailableCells = Array.Empty<Vector2Int>();
        [SerializeField] private AreaPlacement[] areas = Array.Empty<AreaPlacement>();
        [SerializeField] private GameManager session;
        [SerializeField] private ForestCamera forestCamera;
        [SerializeField, Min(0f)] private float restoredViewSeconds = 1f;

        private readonly List<FacilityView> facilities = new List<FacilityView>();
        public IReadOnlyList<FacilityView> Facilities => facilities.AsReadOnly();
        private HashSet<Vector2Int> blockedCells;
        private GameObject groundTiles;
        private GameObject placementPreview;
        private SpriteRenderer previewBody;
        private SpriteRenderer previewGrowth;
        private readonly List<SpriteRenderer> previewTiles = new List<SpriteRenderer>();
        public ForestGrid Grid { get; private set; }
        public FacilitySelection Selection { get; private set; }
        public int TileCount { get; private set; }
        public Bounds MapBounds { get; private set; }
        public bool IsPresentingRestoration => pendingArea != null;
        public event Action RestorationPresentationChanged;
        internal event Action<ForestAreaState, Sequence> RestorationPanelExiting;
        internal event Action<ForestAreaState, Sequence> RestorationPanelEntering;
        internal ForestAreaState PresentingArea => pendingArea;
        private Tween panelTransition;

        private ForestAreaState pendingArea;
        private GroundRestorationEffect pendingGround;
        private ForestRestorationService restoration;

        private void Awake() => Initialize();

        private void OnEnable()
        {
            if (session == null || !session.Initialize()) return;
            restoration = session.Restoration;
            restoration.Restored += PresentRestoration;
            foreach (var area in session.ForestAreas.Values) ApplyAppearance(area);
        }

        private void OnDisable()
        {
#if UNITY_EDITOR
            EndPreview();
#endif
            if (restoration != null) restoration.Restored -= PresentRestoration;
            restoration = null;
            if (pendingArea == null) return;
            FinishRestoration();
            if (forestCamera != null) forestCamera.FinishFocus();
        }

        public void Initialize()
        {
            if (Selection != null) return;
            // Camera and HUD initialization can ask for the grid before this component's Awake.
            if (session != null) session.Initialize();
            else Initialize(CreateInitialFacilities());
        }

        internal List<FacilityState> CreateInitialFacilities()
        {
            if (groundSprite == null || facilityPrefab == null || initialFacilities == null)
                throw new InvalidOperationException("Forest requires a ground sprite, facility prefab and initial placements.");

            var states = new List<FacilityState>();
            foreach (var entry in initialFacilities)
            {
                if (entry == null) throw new InvalidOperationException("Initial facility data is missing.");
                states.Add(new FacilityState(entry.instanceId, entry.definition, entry.origin));
            }
            if (!IsValidLayout(states)) throw new InvalidOperationException("Initial facility layout is invalid.");
            return states;
        }

        internal bool IsValidLayout(List<FacilityState> states)
        {
            var grid = new ForestGrid(size, tileSize);
            var ids = new HashSet<string>();
            var occupied = new HashSet<Vector2Int>(unavailableCells);
            foreach (var state in states)
            {
                var definition = state.Definition;
                var footprint = state.Footprint;
                if (definition.Sprite == null
                    || definition.Kind == FacilityKind.CultivationShelf && definition.SupportedMushroom == null
                    || !ids.Add(state.InstanceId) || !grid.ContainsFootprint(state.Origin, footprint))
                    return false;
                for (int x = 0; x < footprint.x; x++)
                for (int y = 0; y < footprint.y; y++)
                    if (!occupied.Add(state.Origin + new Vector2Int(x, y))) return false;
            }
            return true;
        }

        internal void Initialize(List<FacilityState> states)
        {
            if (Selection != null) return;
            var grid = new ForestGrid(size, tileSize);
            blockedCells = new HashSet<Vector2Int>(unavailableCells);
            Grid = grid;
            float centreCoordinate = grid.MinCellCoordinate + size * 0.5f;
            MapBounds = new Bounds(transform.TransformPoint(grid.GridToWorld(Vector2.one * centreCoordinate)), tileSize * size);
            var ground = new GameObject("Ground").transform;
            ground.SetParent(transform, false);
            TileCount = grid.Size * grid.Size;
            if (showGroundTiles) SetGroundTilesVisible(true);
            foreach (var area in areas)
            {
                if (area.definition == null || area.size.x <= 0 || area.size.y <= 0) continue;
                area.appearanceRoot = new GameObject(area.definition.DisplayName).transform;
                area.appearanceRoot.SetParent(ground, false);
                area.appearanceRoot.localPosition = area.centre;
                var bounds = MapBounds;
                Vector2 halfSize = area.size * 0.5f;
                for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                    bounds.Encapsulate(area.appearanceRoot.TransformPoint(new Vector2(x * halfSize.x, y * halfSize.y)));
                MapBounds = bounds;
            }
            foreach (var state in states)
            {
                var view = Instantiate(facilityPrefab, transform);
                view.Initialize(state, grid);
                facilities.Add(view);
            }
            Selection = new FacilitySelection(states);
            Selection.Changed += RefreshSelection;
        }

        internal void SetGroundTilesVisible(bool visible)
        {
            showGroundTiles = visible;
            if (showGroundTiles && groundTiles == null && groundTileOutline != null)
            {
                groundTiles = new GameObject("Ground Tiles");
                groundTiles.transform.SetParent(transform, false);
                Vector3 scale = new Vector3(tileSize.x / groundTileOutline.bounds.size.x,
                    tileSize.y / groundTileOutline.bounds.size.y, 1);
                for (int x = Grid.MinCellCoordinate; x < Grid.MaxCellCoordinateExclusive; x++)
                for (int y = Grid.MinCellCoordinate; y < Grid.MaxCellCoordinateExclusive; y++)
                {
                    var tile = new GameObject($"Tile {x},{y}", typeof(SpriteRenderer));
                    tile.transform.SetParent(groundTiles.transform, false);
                    tile.transform.localPosition = Grid.CellCenterToWorld(new Vector2Int(x, y));
                    tile.transform.localScale = scale;
                    var renderer = tile.GetComponent<SpriteRenderer>();
                    renderer.sprite = groundTileOutline;
                    renderer.color = groundTileOutlineColor;
                    renderer.sortingOrder = -10000;
                }
            }

            if (groundTiles != null) groundTiles.SetActive(showGroundTiles);
        }

        internal bool CanPlace(FacilityData definition, Vector2Int origin, bool flipped, FacilityState moving)
        {
            Vector2Int footprint = definition.GetFootprint(flipped);
            if (!Grid.ContainsFootprint(origin, footprint)) return false;

            for (int x = 0; x < footprint.x; x++)
            for (int y = 0; y < footprint.y; y++)
            {
                var cell = origin + new Vector2Int(x, y);
                if (blockedCells.Contains(cell)) return false;
                foreach (var view in facilities)
                    if (view.State != moving && view.State.ContainsCell(cell)) return false;
            }
            return true;
        }

        private Texture2D sporeTexture;
        internal Texture2D SporeTexture => sporeTexture != null ? sporeTexture :
            (sporeTexture = HarvestEffect.CreateSporeTexture());

        private void OnDestroy()
        {
            if (sporeTexture != null) Destroy(sporeTexture);
        }

        internal void ShowHarvestAmount(Vector3 position, int quantity, Sprite icon)
        {
            if (rewardCanvas == null || harvestFeedbackPrefab == null || forestCamera == null) return;
            var feedback = Instantiate(harvestFeedbackPrefab, rewardCanvas.transform);
            feedback.transform.SetAsFirstSibling();
            feedback.Play(rewardCanvas, forestCamera.GetComponent<Camera>(), position, quantity, icon);
        }

        internal void AddFacility(FacilityState state)
        {
            var view = Instantiate(facilityPrefab, transform);
            view.Initialize(state, Grid);
            facilities.Add(view);
            Selection.Registered.Add(state);
            if (session != null) view.BindIndicator(session.Cultivation, session.Tutorial);
        }

        internal void MoveFacility(FacilityState state, Vector2Int origin, bool flipped)
        {
            var view = facilities.Find(facility => facility.State == state);
            state.MoveTo(origin, flipped);
            view.RefreshPlacement(Grid);
        }

        internal void SetFacilityVisible(FacilityState state, bool visible)
        {
            var view = facilities.Find(facility => facility.State == state);
            if (view != null) view.gameObject.SetActive(visible);
        }

        internal void RemoveFacility(FacilityState state)
        {
            var view = facilities.Find(facility => facility.State == state);
            facilities.Remove(view);
            Selection.Registered.Remove(state);
            view.gameObject.SetActive(false);
            Destroy(view.gameObject);
            if (Selection.Selected == state) Selection.Select(null);
        }

        internal void ShowPlacementPreview(FacilityData definition, Vector2Int origin, bool flipped, bool valid,
            Sprite growthSprite)
        {
            if (placementPreview == null)
            {
                placementPreview = new GameObject("Facility Placement Preview");
                placementPreview.transform.SetParent(transform, false);
                previewBody = placementPreview.AddComponent<SpriteRenderer>();
                previewBody.sortingOrder = 20001;
                previewBody.color = new Color(1, 1, 1, 0.55f);
                var growth = new GameObject("Growth", typeof(SpriteRenderer));
                growth.transform.SetParent(placementPreview.transform, false);
                previewGrowth = growth.GetComponent<SpriteRenderer>();
                previewGrowth.sortingOrder = previewBody.sortingOrder + 1;
                previewGrowth.color = previewBody.color;
            }
            placementPreview.SetActive(true);
            Vector2Int footprint = definition.GetFootprint(flipped);
            previewBody.sprite = definition.Sprite;
            previewBody.flipX = flipped;
            previewGrowth.sprite = growthSprite;
            previewGrowth.flipX = flipped;
            previewGrowth.enabled = growthSprite != null;
            placementPreview.transform.localPosition = Grid.GridToWorld((Vector2)origin + (Vector2)footprint * 0.5f);

            Color tint = valid ? new Color(0.28f, 0.95f, 0.35f, 0.7f) : new Color(1, 0.25f, 0.22f, 0.7f);
            int index = 0;
            for (int x = 0; x < footprint.x; x++)
            for (int y = 0; y < footprint.y; y++)
            {
                if (index == previewTiles.Count)
                {
                    var tile = new GameObject("Preview Tile", typeof(SpriteRenderer));
                    tile.transform.SetParent(placementPreview.transform, false);
                    tile.transform.localScale = new Vector3(tileSize.x / groundSprite.bounds.size.x,
                        tileSize.y / groundSprite.bounds.size.y, 1) * 0.97f;
                    var renderer = tile.GetComponent<SpriteRenderer>();
                    renderer.sprite = groundSprite;
                    renderer.sortingOrder = 20000;
                    previewTiles.Add(renderer);
                }
                var previewTile = previewTiles[index++];
                previewTile.transform.localPosition = (Vector3)Grid.CellCenterToWorld(origin + new Vector2Int(x, y))
                    - placementPreview.transform.localPosition;
                previewTile.color = tint;
                previewTile.enabled = true;
            }
            for (; index < previewTiles.Count; index++) previewTiles[index].enabled = false;
        }

        internal void HidePlacementPreview()
        {
            if (placementPreview != null) placementPreview.SetActive(false);
        }

        private void PresentRestoration(ForestAreaState area)
        {
#if UNITY_EDITOR
            EndPreview();
#endif
            var placement = FindPlacement(area.Definition);
            if (placement == null) return;
            if (pendingArea != null)
            {
                FinishRestoration();
                if (forestCamera != null) forestCamera.FinishFocus();
            }
            pendingArea = area;
            RestorationPresentationChanged?.Invoke();
            PlayPanelTransition(RestorationPanelExiting, FocusRestoration);
        }

        private void PlayPanelTransition(Action<ForestAreaState, Sequence> build, TweenCallback next)
        {
            var sequence = DOTween.Sequence().SetUpdate(true);
            build?.Invoke(pendingArea, sequence);
            if (sequence.Duration() <= 0f)
            {
                sequence.Kill();
                next();
                return;
            }
            // A disabled panel can kill its linked tween. Continue without leaving the camera locked.
            panelTransition = sequence.OnKill(() =>
            {
                if (pendingArea == null || panelTransition != sequence) return;
                panelTransition = null;
                next();
            });
        }

        private void FocusRestoration()
        {
            var placement = FindPlacement(pendingArea.Definition);
            if (forestCamera == null || !forestCamera.TryFocus(placement.appearanceRoot.position, PlayGroundRestoration))
                PlayGroundRestoration();
        }

        private void PlayGroundRestoration()
        {
            if (pendingArea == null) return;
            var placement = FindPlacement(pendingArea.Definition);
            if (placement?.appearance != null && placement.appliedPrefab != GetAppearancePrefab(pendingArea, placement))
            {
                pendingGround = AnimateAppearance(placement, GetAppearancePrefab(pendingArea, placement), ShowRestoredForest);
                if (pendingGround != null)
                {
                    AudioManager.PlayRestore();
                    return;
                }
            }
            ShowRestoredForest();
        }

        private void ShowRestoredForest()
        {
            if (pendingArea == null) return;
            pendingGround = null;
            ApplyAppearance(pendingArea);
            panelTransition = DOVirtual.DelayedCall(restoredViewSeconds, () =>
                PlayPanelTransition(RestorationPanelEntering, FinishRestoration));
        }

        private GroundRestorationEffect AnimateAppearance(AreaPlacement placement, GameObject prefab, Action finished)
        {
            var outgoing = placement.appearance;
            var effect = outgoing.GetComponentInChildren<GroundRestorationEffect>();
            if (effect == null) return null;

            var incoming = prefab != null && prefab.TryGetComponent<RestorationObjects>(out _)
                ? Instantiate(prefab, placement.appearanceRoot) : null;
            if (!effect.TryPlay(incoming != null ? incoming.GetComponent<RestorationObjects>() : null, () =>
                {
                    if (incoming != null && outgoing != null)
                    {
                        outgoing.SetActive(false);
                        Destroy(outgoing);
                    }
                    finished();
                }))
            {
                if (incoming != null) Destroy(incoming);
                return null;
            }

            if (incoming != null)
            {
                placement.appearance = incoming;
                placement.appliedPrefab = prefab;
            }
            return effect;
        }

        private void FinishRestoration()
        {
            var area = pendingArea;
            if (area == null) return;
            pendingArea = null;
            panelTransition?.Kill();
            panelTransition = null;
            var groundEffect = pendingGround;
            pendingGround = null;
            if (groundEffect != null) groundEffect.FinishImmediately();
            // OnDisable also runs during scene teardown, after HUD objects may have been destroyed.
            if (!isActiveAndEnabled) return;
            ApplyAppearance(area);
            RestorationPresentationChanged?.Invoke();
        }

        private void ApplyAppearance(ForestAreaState area)
        {
            var placement = FindPlacement(area.Definition);
            if (placement == null) return;
            var prefab = GetAppearancePrefab(area, placement);
            if (placement.appliedPrefab == prefab) return;
            ReplaceAppearance(placement, prefab);
        }

        private void ReplaceAppearance(AreaPlacement placement, GameObject prefab)
        {
            if (placement.appearance != null)
            {
                placement.appearance.SetActive(false);
                Destroy(placement.appearance);
            }
            placement.appearance = prefab != null ? Instantiate(prefab, placement.appearanceRoot) : null;
            placement.appliedPrefab = prefab;
        }

#if UNITY_EDITOR
        [Header("Restoration Preview (Play Mode)")]
        [SerializeField, Tooltip("Leave empty to preview the first area with a restoration effect.")]
        private ForestAreaData previewForest;
        [SerializeField, Range(0.1f, 1f)] private float previewSpeed = 1f;
        private AreaPlacement previewArea;
        private GroundRestorationEffect previewEffect;
        private GameObject originalPrefab;

        [ContextMenu("Restoration Preview/Reset")]
        private void ResetPreview() => Preview(false, false);

        [ContextMenu("Restoration Preview/Play")]
        private void PlayPreview()
        {
            if (previewEffect == null || (previewForest != null && previewArea.definition != previewForest))
                Preview(true, false);
        }

        [ContextMenu("Restoration Preview/Complete")]
        private void CompletePreview() => Preview(false, true);

        [ContextMenu("Restoration Preview/Replay")]
        private void ReplayPreview() => Preview(true, false);

        private void Preview(bool animate, bool complete)
        {
            if (!Application.IsPlaying(gameObject) || !isActiveAndEnabled || pendingArea != null) return;
            foreach (var area in areas)
            {
                if (area.definition == null || (previewForest != null && area.definition != previewForest)
                    || area.appearanceRoot == null || area.initialAppearancePrefab == null
                    || area.initialAppearancePrefab.GetComponentInChildren<GroundRestorationEffect>() == null
                    || area.definition.RestorationStages.Count == 0) continue;
                var restored = area.definition.RestorationStages[0]?.RestoredAppearancePrefab;
                if (restored == null || !restored.TryGetComponent<RestorationObjects>(out _)) continue;
                if (previewArea != null && previewArea != area) EndPreview();
                if (previewArea == null) originalPrefab = area.appliedPrefab;
                previewArea = area;
                if (AudioManager.Instance != null) AudioManager.Instance.StopRestorePreview();
                if (previewEffect != null) previewEffect.FinishImmediately();
                ReplaceAppearance(area, complete ? restored : area.initialAppearancePrefab);
                if (animate)
                {
                    previewEffect = AnimateAppearance(area, restored, () => previewEffect = null);
                    if (previewEffect != null)
                    {
                        if (AudioManager.Instance != null) AudioManager.Instance.PlayRestorePreview();
                        StartCoroutine(RunPreview(previewEffect));
                    }
                }
                return;
            }
            Debug.LogWarning("No matching forest with a configured restoration preview.", this);
        }

        private System.Collections.IEnumerator RunPreview(GroundRestorationEffect effect)
        {
            effect.UsePreviewClock();
            yield return null;
            while (effect != null && effect == previewEffect)
            {
                effect.AdvancePreview(Time.unscaledDeltaTime, previewSpeed);
                yield return null;
            }
        }

        [ContextMenu("Restoration Preview/Return to Game State")]
        private void EndPreview()
        {
            if (previewArea == null) return;
            if (AudioManager.Instance != null) AudioManager.Instance.StopRestorePreview();
            if (previewEffect != null) previewEffect.FinishImmediately();
            if (previewArea.appearanceRoot != null) ReplaceAppearance(previewArea, originalPrefab);
            previewArea = null;
        }
#endif

        private static GameObject GetAppearancePrefab(ForestAreaState area, AreaPlacement placement)
        {
            for (int i = area.CompletedRestorationStages - 1; i >= 0; i--)
            {
                var restored = area.Definition.RestorationStages[i]?.RestoredAppearancePrefab;
                if (restored != null) return restored;
            }
            return placement.initialAppearancePrefab;
        }

        private AreaPlacement FindPlacement(ForestAreaData definition)
        {
            foreach (var area in areas)
                if (area.definition == definition && area.appearanceRoot != null) return area;
            return null;
        }

        internal bool TryGetPanelAnchor(ForestAreaData definition, out Vector2 localAnchor)
        {
            var placement = FindPlacement(definition);
            localAnchor = placement != null ? placement.centre + placement.panelOffset : default;
            return placement != null;
        }

        internal FacilityView FindFacilityView(FacilityState state)
        {
            foreach (var view in facilities)
                if (view.State == state) return view;
            return null;
        }

        internal FacilityView FindIndicatorAt(Vector2 point)
        {
            FacilityView candidate = null;
            foreach (var view in facilities)
            {
                if (!view.ContainsIndicator(point)) continue;
                if (candidate == null || view.SortingOrder > candidate.SortingOrder)
                    candidate = view;
            }
            return candidate;
        }

        public ForestAreaData FindAreaAt(Vector2 worldPosition)
        {
            Vector2 local = transform.InverseTransformPoint(worldPosition);
            foreach (var area in areas)
            {
                if (area.definition == null || area.size.x <= 0 || area.size.y <= 0) continue;
                Vector2 offset = local - area.centre;
                if (Mathf.Abs(offset.x) / area.size.x + Mathf.Abs(offset.y) / area.size.y <= 0.5f)
                    return area.definition;
            }
            return null;
        }

        private void RefreshSelection(FacilityState selected)
        {
            foreach (var view in facilities)
                view.SetSelected(ReferenceEquals(view.State, selected));
        }
    }
}
