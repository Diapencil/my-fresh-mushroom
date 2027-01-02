using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("MyFreshMushroom.PlayModeTests")]

namespace MyFreshMushroom
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SaveManager))]
    public sealed class GameManager : MonoBehaviour
    {
        internal const string TitleScene = "TitleScene";
        internal const string MainScene = "MainScene";

        [SerializeField] private MushroomData startingMushroom;
        [SerializeField, Min(0)] private int startingMushroomCount;
        [SerializeField, Min(0)] private int startingSpawnCount = 3;
        [SerializeField] private ForestGridView forest;
        [SerializeField] private SpawnRecipeDatabase spawnRecipeDatabase;
        [SerializeField] private bool enableTutorial = true;
        [SerializeField] private string tutorialShelfId = "starting-oyster-shelf";
        [SerializeField] private MushroomData firstExplorationMushroom;
        [SerializeField] private ForestAreaData firstExplorationArea;
        [SerializeField] private ForestAreaData[] forestAreas = System.Array.Empty<ForestAreaData>();
        [SerializeField] private MushroomData[] additionalMushrooms = System.Array.Empty<MushroomData>();
        [SerializeField] private FacilityData[] buildableFacilities = System.Array.Empty<FacilityData>();
        private bool atTitle;
        private static bool startNewGame;
        private static string saveFailureMessage;

        internal static bool? TutorialEnabledOverride { get; set; }
        private bool IsTutorialEnabled => TutorialEnabledOverride ?? enableTutorial;
        internal SaveManager Saves { get; private set; }
        internal bool IsAtTitle => atTitle;
        internal bool IsSettingsOpen { get; set; }
        internal JourneySaveData PendingJourney { get; private set; }
        internal event System.Action FacilityLayoutChanged;

        public MushroomData StartingMushroom => startingMushroom;
        public InventoryService Inventory { get; private set; }
        public ProgressState Progress { get; private set; }
        public CultivationService Cultivation { get; private set; }
        public SpawnProductionService SpawnProduction { get; private set; }
        public TutorialManager Tutorial { get; private set; }
        public ExplorationService Exploration { get; private set; }
        public ForestRestorationService Restoration { get; private set; }
        public IReadOnlyList<MushroomData> Mushrooms { get; private set; }
        public IReadOnlyDictionary<string, ForestAreaState> ForestAreas { get; private set; }
        public bool IsInitialized => Inventory != null;
        public bool IsGameplayPaused => Tutorial != null && Tutorial.IsGameplayPaused;
        public IReadOnlyList<FacilityData> BuildableFacilities => buildableFacilities;
        public bool CanManageFacilities => IsInitialized && !Saves.IsResetting && !IsSettingsOpen
            && !IsGameplayPaused && !Exploration.IsExploring && !forest.IsPresentingRestoration
            && (Tutorial == null || Tutorial.Step == TutorialStep.Completed);

        private void Awake()
        {
            Initialize();
        }

        private void Start()
        {
            if (atTitle && saveFailureMessage != null) SceneManager.LoadScene(TitleScene);
        }

        private void Update()
        {
            // Menus and future exploration screens share this running-session clock.
            if (!IsInitialized || Saves.IsResetting || atTitle || IsGameplayPaused) return;
            Exploration.Tick(Time.unscaledDeltaTime);
            Cultivation.Tick(Time.unscaledDeltaTime);
        }

        // Views may initialize first, so initialization must not depend on Awake order.
        public bool Initialize()
        {
            if (IsInitialized)
                return true;

            if (spawnRecipeDatabase == null)
            {
                Debug.LogError("GameManager requires a spawn recipe database.", this);
                return false;
            }
            var spawnRecipes = spawnRecipeDatabase.Recipes;

            if (forest == null || startingMushroom == null || firstExplorationMushroom == null
                || string.IsNullOrWhiteSpace(firstExplorationMushroom.Id)
                || firstExplorationMushroom.Id == startingMushroom.Id || string.IsNullOrWhiteSpace(startingMushroom.Id)
                || string.IsNullOrWhiteSpace(startingMushroom.DisplayName)
                || startingMushroomCount < 0 || startingSpawnCount < 0)
            {
                Debug.LogError("GameManager requires forest, valid starting/exploration mushrooms and valid quantities.", this);
                return false;
            }

            var mushroomIds = new HashSet<string> { startingMushroom.Id };
            var mushrooms = new List<MushroomData> { startingMushroom };
            foreach (var recipe in spawnRecipes)
                if (recipe != null && recipe.IsValid && mushroomIds.Add(recipe.Mushroom.Id)) mushrooms.Add(recipe.Mushroom);
            if (mushroomIds.Add(firstExplorationMushroom.Id)) mushrooms.Add(firstExplorationMushroom);
            foreach (var mushroom in additionalMushrooms ?? System.Array.Empty<MushroomData>())
                if (mushroom != null && !string.IsNullOrWhiteSpace(mushroom.Id) && mushroomIds.Add(mushroom.Id))
                    mushrooms.Add(mushroom);

            var areaStates = new Dictionary<string, ForestAreaState>();
            foreach (var area in forestAreas ?? System.Array.Empty<ForestAreaData>())
            {
                if (area == null || string.IsNullOrWhiteSpace(area.Id) || areaStates.ContainsKey(area.Id))
                {
                    Debug.LogError("GameManager requires valid forest areas with unique IDs.", this);
                    return false;
                }
                areaStates.Add(area.Id, new ForestAreaState(area));
            }

            var initialFacilities = forest.CreateInitialFacilities();
            Saves = GetComponent<SaveManager>();
            var catalogue = mushrooms.ToDictionary(mushroom => mushroom.Id);
            var definitions = new Dictionary<string, FacilityData>();
            foreach (var definition in initialFacilities.Select(facility => facility.Definition)
                .Concat(buildableFacilities ?? System.Array.Empty<FacilityData>()))
            {
                if (definition == null || string.IsNullOrWhiteSpace(definition.Id)) continue;
                if (definitions.TryGetValue(definition.Id, out var previous) && previous != definition)
                {
                    Debug.LogError($"Facility definitions must have unique IDs: {definition.Id}", this);
                    return false;
                }
                definitions[definition.Id] = definition;
            }
            Saves.PrepareStore();
            var restored = startNewGame ? null : Saves.Load(data => data.TryRestore(catalogue, definitions, areaStates.Values, forest,
                startingMushroom.Id, firstExplorationMushroom.Id, tutorialShelfId, IsTutorialEnabled, out var state)
                ? state : null);
            var inventory = restored?.Inventory ?? CreateStartingInventory(mushroomIds);
            var progress = restored?.Progress ?? CreateStartingProgress();
            var facilities = restored?.Facilities ?? initialFacilities;
            areaStates = restored?.Areas ?? areaStates;
            PendingJourney = restored?.Journey;
            if (IsTutorialEnabled)
            {
                FacilityState shelf = null;
                FacilityState workbench = null;
                SpawnRecipeData tutorialRecipe = null;
                foreach (var facility in facilities)
                {
                    if (facility.InstanceId == tutorialShelfId && facility.Definition.Kind == FacilityKind.CultivationShelf
                        && facility.Definition.SupportedMushroom == startingMushroom) shelf = facility;
                    if (facility.Definition.Kind == FacilityKind.SpawnWorkbench) workbench = facility;
                }
                foreach (var recipe in spawnRecipes)
                    if (recipe != null && recipe.Mushroom == startingMushroom) tutorialRecipe = recipe;
                if (progress.CurrentTutorialStep < TutorialStep.AwaitFirstExploration && shelf == null
                    || workbench == null || tutorialRecipe == null)
                {
                    Debug.LogError("Tutorial requires its starting shelf, spawn workbench and starting mushroom recipe.", this);
                    return false;
                }
                Tutorial = new TutorialManager(progress, shelf, workbench, tutorialRecipe);
                if (restored != null) Tutorial.Restore(restored.Tutorial);
            }
            forest.Initialize(facilities);
            Cultivation = new CultivationService(inventory, forest.Selection.Registered, Tutorial);
            foreach (var view in forest.Facilities) view.BindIndicator(Cultivation, Tutorial);
            SpawnProduction = new SpawnProductionService(inventory, progress, spawnRecipes, Tutorial);
            Tutorial?.Bind(Cultivation, SpawnProduction);
            Exploration = new ExplorationService(inventory, progress, firstExplorationArea,
                firstExplorationMushroom.Id, mushrooms, areaStates, Tutorial);
            Tutorial?.BindExploration(Exploration);
            Mushrooms = mushrooms.AsReadOnly();
            ForestAreas = new ReadOnlyDictionary<string, ForestAreaState>(areaStates);
            Restoration = new ForestRestorationService(inventory, ForestAreas, Tutorial);
            Progress = progress;
            Inventory = inventory;
            bool startedNewGame = startNewGame;
            startNewGame = false;
            if (Saves.WriteBlocked)
            {
                saveFailureMessage = "저장 데이터를 안전하게 불러올 수 없어 기존 파일을 유지했습니다.\n게임 버전과 저장 공간을 확인한 뒤 다시 시도해 주세요.";
                atTitle = true;
            }
            else if (startedNewGame && !Saves.WriteStartingSnapshot(CaptureStartingSnapshot))
            {
                saveFailureMessage = "초기 데이터를 저장하지 못했습니다. 다시 시도해 주세요.";
                atTitle = true;
            }
            else
                Saves.TrackSession(this, forest, restored != null || startedNewGame);
            return true;
        }

        private InventoryService CreateStartingInventory(IEnumerable<string> mushroomIds)
        {
            var inventory = new InventoryService(mushroomIds);
            inventory.TryAdd(startingMushroom.Id, ResourceKind.Mushroom, startingMushroomCount);
            inventory.TryAdd(startingMushroom.Id, ResourceKind.Spawn, startingSpawnCount);
            return inventory;
        }

        private ProgressState CreateStartingProgress()
        {
            var progress = new ProgressState();
            progress.TryDiscover(startingMushroom.Id);
            return progress;
        }

        internal void FinishJourneyRestore(bool resumed)
        {
            if (PendingJourney == null) return;
            if (!resumed)
            {
                Saves.BlockWrites();
                atTitle = true;
                saveFailureMessage = "진행 중인 탐험을 복원하지 못했습니다. 기존 저장 파일은 유지했습니다.";
                SceneManager.LoadScene(TitleScene);
                return;
            }
            PendingJourney = null;
        }

        internal bool TryReturnToTitle()
        {
            if (atTitle || SceneFade.IsRunning || !Saves.Flush()) return false;
            atTitle = true;
            SceneFade.Load(TitleScene);
            return true;
        }

        internal static void StartNewGame()
        {
            startNewGame = true;
            SceneFade.Load(MainScene);
        }

        internal static string TakeSaveFailureMessage()
        {
            string message = saveFailureMessage;
            saveFailureMessage = null;
            return message;
        }

        internal bool TryRestart()
        {
            if (!IsInitialized || gameObject.scene.buildIndex < 0 || !Saves.TryReset(CaptureStartingSnapshot))
                return false;
            SceneManager.LoadScene(gameObject.scene.buildIndex);
            return true;
        }

        private SessionSaveData CaptureStartingSnapshot() =>
            SessionSaveData.Capture(CreateStartingInventory(Mushrooms.Select(mushroom => mushroom.Id)),
                CreateStartingProgress(), forest.CreateInitialFacilities(), Mushrooms,
                ForestAreas.Values.Select(area => new ForestAreaState(area.Definition)),
                new TutorialSaveData { messageOpen = IsTutorialEnabled });

        public bool IsFacilityUnlocked(FacilityData definition)
        {
            return IsInitialized && definition != null && definition.Kind == FacilityKind.CultivationShelf
                && definition.Sprite != null && definition.SupportedMushroom != null && definition.ConstructionCost > 0
                && System.Array.IndexOf(buildableFacilities, definition) >= 0
                && Progress.IsDiscovered(definition.SupportedMushroom.Id);
        }

        public int GetConstructionCost(FacilityData definition) =>
            HasShelfFor(definition.SupportedMushroom) ? definition.ConstructionCost : 0;

        public int GetDemolitionRefund(FacilityState facility) =>
            HasShelfFor(facility.Definition.SupportedMushroom, facility) ? facility.Definition.ConstructionCost : 0;

        private bool HasShelfFor(MushroomData mushroom, FacilityState excluding = null)
        {
            foreach (var facility in forest.Selection.Registered)
            {
                if (facility != excluding && facility.Definition.Kind == FacilityKind.CultivationShelf
                    && facility.Definition.SupportedMushroom == mushroom)
                    return true;
            }
            return false;
        }

        public bool CanAffordFacility(FacilityData definition)
        {
            if (!IsFacilityUnlocked(definition)) return false;
            int cost = GetConstructionCost(definition);
            return cost == 0 || Inventory.CanAfford(definition.SupportedMushroom.Id, ResourceKind.Mushroom, cost);
        }

        public bool CanMoveFacility(FacilityState facility)
        {
            return CanManageFacilities && facility != null && forest.Selection.Registered.Contains(facility);
        }

        public bool CanDemolishFacility(FacilityState facility) =>
            CanMoveFacility(facility) && facility.Definition.Kind == FacilityKind.CultivationShelf;

        public bool CanPlaceFacility(FacilityData definition, Vector2Int origin, bool flipped, FacilityState moving = null)
        {
            return CanManageFacilities
                && (moving == null ? CanAffordFacility(definition) : CanMoveFacility(moving) && moving.Definition == definition)
                && forest.CanPlace(definition, origin, flipped, moving);
        }

        public bool TryBuildFacility(FacilityData definition, Vector2Int origin, bool flipped, out FacilityState facility)
        {
            facility = null;
            if (!CanPlaceFacility(definition, origin, flipped) || Cultivation.IsProcessingAction) return false;

            int cost = GetConstructionCost(definition);
            string mushroomId = definition.SupportedMushroom.Id;
            var state = new FacilityState(System.Guid.NewGuid().ToString("N"), definition, origin, flipped);
            forest.AddFacility(state);
            // Publish the inventory change only once the new facility is registered.
            if (cost > 0 && !Inventory.TrySpendSilently(mushroomId, ResourceKind.Mushroom, cost))
            {
                forest.RemoveFacility(state);
                return false;
            }
            facility = state;
            if (cost > 0) Inventory.NotifyChanged();
            else FacilityLayoutChanged?.Invoke();
            return true;
        }

        public bool TryMoveFacility(FacilityState facility, Vector2Int origin, bool flipped)
        {
            if (facility == null || !CanPlaceFacility(facility.Definition, origin, flipped, facility)
                || Cultivation.IsProcessingAction) return false;
            forest.MoveFacility(facility, origin, flipped);
            FacilityLayoutChanged?.Invoke();
            return true;
        }

        public bool TryDemolishFacility(FacilityState facility)
        {
            if (!CanDemolishFacility(facility) || Cultivation.IsProcessingAction) return false;
            int refund = GetDemolitionRefund(facility);
            if (refund > 0 && !Inventory.TryAddSilently(facility.Definition.SupportedMushroom.Id,
                ResourceKind.Mushroom, refund)) return false;
            forest.RemoveFacility(facility);
            if (refund > 0) Inventory.NotifyChanged();
            FacilityLayoutChanged?.Invoke();
            return true;
        }

        private void OnDestroy() => Tutorial?.Dispose();
    }
}
