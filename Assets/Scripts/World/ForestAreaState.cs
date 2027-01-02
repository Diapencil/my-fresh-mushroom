using System;
using System.Collections.Generic;

namespace MyFreshMushroom
{
    public sealed class ForestAreaState
    {
        public ForestAreaData Definition { get; }
        public int CompletedRestorationStages { get; internal set; }
        public double RemainingCooldownSeconds { get; internal set; }
        private readonly List<string> visitedMapIds = new List<string>();
        internal IReadOnlyList<string> VisitedMapIds => visitedMapIds;

        internal void RecordMapVisit(string mapId)
        {
            if (string.IsNullOrWhiteSpace(mapId) || Definition.TutorialExplorationMap?.SaveId == mapId) return;
            // Keep the completed cycle until the next successful entry, including across saves.
            if (visitedMapIds.Count == Definition.ExplorationMapPrefabs.Count) visitedMapIds.Clear();
            visitedMapIds.Add(mapId);
        }

        internal void RestoreMapVisits(string[] ids)
        {
            visitedMapIds.Clear();
            foreach (var id in ids ?? Array.Empty<string>())
            {
                var map = Definition.FindExplorationMap(id);
                if (map != null && map != Definition.TutorialExplorationMap && !visitedMapIds.Contains(id))
                    visitedMapIds.Add(id);
            }
        }

        public bool IsExplorationUnlocked
        {
            get
            {
                if (Definition.StartsOpenForExploration) return true;
                for (int i = 0; i < CompletedRestorationStages; i++)
                    if (Definition.RestorationStages[i].OpensExploration) return true;
                return false;
            }
        }

        internal ForestAreaState(ForestAreaData definition)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
        }
    }
}
