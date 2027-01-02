using System;
using System.Collections.Generic;
using System.Linq;

namespace MyFreshMushroom
{
    public sealed class ExplorationService
    {
        private readonly InventoryService inventory;
        private readonly ProgressState progress;
        private readonly IGameplayActionRules actionRules;
        private readonly IReadOnlyDictionary<string, ForestAreaState> areas;
        private bool collecting;
        private readonly Dictionary<string, ExplorationTarget> targets = new Dictionary<string, ExplorationTarget>();
        private readonly HashSet<string> collectedTargets = new HashSet<string>();
        private readonly Dictionary<string, MushroomData> mushrooms = new Dictionary<string, MushroomData>();
        public string MushroomId { get; }
        public MushroomData FirstMushroom => mushrooms[MushroomId];
        public ForestAreaData FirstArea { get; }
        public ForestAreaState ActiveArea { get; private set; }
        internal string ActiveMapId { get; private set; }
        internal IEnumerable<string> SpawnedTargetIds => targets.Keys;
        internal IEnumerable<string> CollectedTargetIds => collectedTargets;
        public bool IsExploring => ActiveArea != null;
        public bool IsCollected => progress.FirstExplorationCollected;
        public int TargetCount => targets.Count;
        public int CollectedCount => collectedTargets.Count;
        public int RemainingCount => TargetCount - CollectedCount;
        public bool IsExitConfirmationOpen { get; private set; }
        public event Action Entered;
        public event Action Changed;
        public event Action CooldownChanged;
        public event Action<string, int> Collected;
        public event Action<string> FirstDiscovered;
        internal event Action<ExplorationTarget, int> TargetCollected;
        internal event Action JourneyChanged;
        internal event Action TimeAdvanced;

        public ExplorationService(InventoryService inventory, ProgressState progress, ForestAreaData firstArea,
            string mushroomId, IEnumerable<MushroomData> catalogue, IReadOnlyDictionary<string, ForestAreaState> areas,
            IGameplayActionRules actionRules = null)
        {
            this.inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            this.progress = progress ?? throw new ArgumentNullException(nameof(progress));
            if (string.IsNullOrWhiteSpace(mushroomId)) throw new ArgumentException("Invalid first exploration mushroom.");
            MushroomId = mushroomId;
            FirstArea = firstArea;
            this.actionRules = actionRules;
            this.areas = areas ?? throw new ArgumentNullException(nameof(areas));
            foreach (var mushroom in catalogue)
                mushrooms.Add(mushroom.Id, mushroom);
        }

        public bool CanEnter(ForestAreaState area) => !collecting && !IsExploring && area != null
            && !string.IsNullOrWhiteSpace(area.Definition.Id)
            && areas.TryGetValue(area.Definition.Id, out var owned) && ReferenceEquals(area, owned)
            && area.IsExplorationUnlocked && area.RemainingCooldownSeconds <= 0
            && float.IsFinite(area.Definition.ExplorationCooldownSeconds) && area.Definition.ExplorationCooldownSeconds >= 0
            && (actionRules == null || actionRules.AllowsEnteringExploration()
                && (IsCollected || area.Definition == FirstArea));

        internal bool TryChooseExplorationMap(ForestAreaState area, out ExplorationMap selected)
        {
            selected = null;
            var definition = area.Definition;
            if (!definition.HasExplorationMaps) return false;
            var prefabs = definition.ExplorationMapPrefabs;
            var visited = area.VisitedMapIds;
            bool cycleComplete = visited.Count == prefabs.Count;
            var candidates = new List<ExplorationMap>(prefabs.Count);
            var ids = new HashSet<string>();
            foreach (var prefab in prefabs)
            {
                if (!prefab.TryGetComponent<ExplorationMap>(out var map) || string.IsNullOrWhiteSpace(map.SaveId)
                    || map.SaveId == definition.TutorialExplorationMap?.SaveId || !ids.Add(map.SaveId)) return false;
                if (cycleComplete)
                {
                    if (prefabs.Count > 1 && map.SaveId == visited[visited.Count - 1]) continue;
                }
                else if (visited.Contains(map.SaveId)) continue;
                candidates.Add(map);
            }
            if (candidates.Count == 0) return false;
            selected = candidates[UnityEngine.Random.Range(0, candidates.Count)];
            return true;
        }

        public bool TryEnter(ForestAreaState area, IReadOnlyList<ExplorationTarget> mapTargets) =>
            TryEnter(area, mapTargets, null);

        internal bool TryEnter(ForestAreaState area, IReadOnlyList<ExplorationTarget> mapTargets, string mapId) =>
            CanEnter(area) && BeginJourney(area, mapTargets, mapId, null);

        internal bool TryResume(ForestAreaState area, IReadOnlyList<ExplorationTarget> mapTargets, JourneySaveData saved) =>
            BeginJourney(area, mapTargets, saved.mapId, saved.collectedTargetIds);

        private bool BeginJourney(ForestAreaState area, IReadOnlyList<ExplorationTarget> mapTargets,
            string mapId, string[] previousTargets)
        {
            if (mapTargets == null || mapTargets.Count == 0) return false;
            var pending = new Dictionary<string, ExplorationTarget>();
            bool hasFirstMushroom = false;
            foreach (var target in mapTargets)
            {
                if (target == null || string.IsNullOrWhiteSpace(target.Id) || target.Mushroom == null
                    || !mushrooms.TryGetValue(target.Mushroom.Id, out var mushroom) || mushroom != target.Mushroom
                    || target.Yield <= 0
                    || !pending.TryAdd(target.Id, target)) return false;
                hasFirstMushroom |= target.Mushroom.Id == MushroomId;
            }
            if (area.Definition == FirstArea && !IsCollected && !hasFirstMushroom) return false;
            if (previousTargets != null)
                foreach (var id in previousTargets)
                    if (!pending.ContainsKey(id)) return false;
            targets.Clear();
            foreach (var pair in pending) targets.Add(pair.Key, pair.Value);
            collectedTargets.Clear();
            if (previousTargets != null) collectedTargets.UnionWith(previousTargets);
            ActiveArea = area;
            ActiveMapId = mapId;
            if (previousTargets == null) area.RecordMapVisit(mapId);
            if (previousTargets == null && area.Definition == FirstArea) Entered?.Invoke();
            Changed?.Invoke();
            JourneyChanged?.Invoke();
            return true;
        }

        public void Leave()
        {
            if (!IsExploring || collecting) return;
            ActiveArea.RemainingCooldownSeconds = ActiveArea.Definition.ExplorationCooldownSeconds;
            ActiveArea = null;
            ActiveMapId = null;
            IsExitConfirmationOpen = false;
            targets.Clear();
            collectedTargets.Clear();
            Changed?.Invoke();
            JourneyChanged?.Invoke();
        }

        public void Tick(double seconds)
        {
            if (collecting || !double.IsFinite(seconds) || seconds <= 0 || actionRules?.IsGameplayPaused == true) return;
            bool displayChanged = false;
            bool advanced = false;
            foreach (var area in areas.Values)
            {
                double previous = area.RemainingCooldownSeconds;
                if (previous <= 0) continue;
                area.RemainingCooldownSeconds = Math.Max(0, previous - seconds);
                advanced = true;
                displayChanged |= Math.Ceiling(previous) != Math.Ceiling(area.RemainingCooldownSeconds);
            }
            if (displayChanged) CooldownChanged?.Invoke();
            if (advanced) TimeAdvanced?.Invoke();
        }

#if UNITY_EDITOR
        internal void ResetCooldownsForEditor()
        {
            bool changed = false;
            foreach (var area in areas.Values)
            {
                if (area.RemainingCooldownSeconds <= 0) continue;
                area.RemainingCooldownSeconds = 0;
                changed = true;
            }
            if (!changed) return;
            CooldownChanged?.Invoke();
            TimeAdvanced?.Invoke();
        }
#endif

        public bool RequestLeave()
        {
            if (!IsExploring || collecting || IsExitConfirmationOpen || actionRules?.IsGameplayPaused == true) return false;
            IsExitConfirmationOpen = true;
            Changed?.Invoke();
            return true;
        }

        public void ContinueExploration()
        {
            if (!IsExitConfirmationOpen) return;
            IsExitConfirmationOpen = false;
            Changed?.Invoke();
        }

        public bool TryConfirmLeave()
        {
            if (!IsExploring || !IsExitConfirmationOpen || collecting || actionRules?.IsGameplayPaused == true) return false;
            Leave();
            return true;
        }

        public bool TryGetRemainingHint(out string hint)
        {
            hint = null;
            if (!IsExitConfirmationOpen || RemainingCount == 0) return false;
            foreach (var target in targets.Values)
            {
                if (IsTargetCollected(target.Id)) continue;
                hint = string.IsNullOrWhiteSpace(target.Hint)
                    ? "풍경 속에 일부 드러난 버섯이 있는지 살펴보세요." : target.Hint;
                return true;
            }
            return false;
        }

        public bool IsTargetCollected(string targetId) => targetId != null && collectedTargets.Contains(targetId);

        public bool TryCollect(string targetId)
        {
            if (collecting || ActiveArea == null || IsExitConfirmationOpen || targetId == null || IsTargetCollected(targetId)
                || !targets.TryGetValue(targetId, out var target)
                || actionRules != null && !actionRules.AllowsCollectingExplorationMushroom()) return false;
            collecting = true;
            try
            {
                var mushroom = target.Mushroom;
                bool firstExploration = ActiveArea.Definition == FirstArea && mushroom.Id == MushroomId && !IsCollected;
                int quantity = target.Yield;
                if (!inventory.TryAddSilently(mushroom.Id, ResourceKind.Mushroom, quantity)) return false;
                collectedTargets.Add(targetId);
                if (firstExploration) progress.FirstExplorationCollected = true;
                bool firstDiscovery = progress.TryDiscover(mushroom.Id);
                inventory.NotifyChanged();
                TargetCollected?.Invoke(target, quantity);
                Collected?.Invoke(mushroom.Id, quantity);
                if (firstDiscovery) FirstDiscovered?.Invoke(mushroom.Id);
                Changed?.Invoke();
                return true;
            }
            finally { collecting = false; }
        }
    }
}
