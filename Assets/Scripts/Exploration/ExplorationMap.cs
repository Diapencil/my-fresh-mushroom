using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace MyFreshMushroom
{
    public sealed class ExplorationMap : MonoBehaviour
    {
        [Serializable]
        public sealed class Collectible
        {
            [SerializeField] private string id;
            [SerializeField] private MushroomData mushroom;
            [SerializeField] private SpriteRenderer sprite;
            [SerializeField, FormerlySerializedAs("repeatExplorationYield"), Min(1)] private int yield = 1;
            [SerializeField, TextArea] private string hint;
            private SpriteRenderer shadowRenderer;

            public string Id => id;
            public SpriteRenderer Sprite => sprite;
            internal MushroomData Mushroom => mushroom;

            internal ExplorationTarget CreateTarget() =>
                new ExplorationTarget(id, mushroom, yield, hint);

            internal void BindShadow()
            {
                shadowRenderer = null;
                foreach (Transform child in sprite.transform)
                {
                    if (child.name.StartsWith("Shadow", StringComparison.Ordinal)
                        && child.TryGetComponent<SpriteRenderer>(out shadowRenderer))
                        break;
                }
            }

            internal void SetVisible(bool visible)
            {
                sprite.enabled = visible;
                if (shadowRenderer != null) shadowRenderer.forceRenderingOff = !visible;
            }
        }

        [Serializable]
        private sealed class SpawnCount
        {
            [SerializeField] private MushroomData mushroom;
            [SerializeField, Min(1)] private int count = 1;

            internal MushroomData Mushroom => mushroom;
            internal int Count => count;
        }

        [SerializeField] private string saveId;
        [SerializeField] private SpriteRenderer background;
        [SerializeField] private Vector2 cameraSize = new Vector2(10, 5);
        [SerializeField] private Collectible[] collectibles = Array.Empty<Collectible>();
        [SerializeField, Tooltip("Species without a spawn count use every configured position.")]
        private SpawnCount[] spawnCounts = Array.Empty<SpawnCount>();
        private readonly List<Collectible> spawnedCollectibles = new List<Collectible>();
        private readonly List<ExplorationTarget> targets = new List<ExplorationTarget>();

        public IReadOnlyList<Collectible> Collectibles => collectibles;
        internal IReadOnlyList<Collectible> SpawnedCollectibles => spawnedCollectibles;
        public IReadOnlyList<ExplorationTarget> Targets => targets;
        public Bounds CameraBounds => background != null && background.sprite != null
            ? background.bounds : new Bounds(transform.position, cameraSize);
        internal string SaveId => saveId;

        internal bool HasTargetId(string targetId)
        {
            if (collectibles == null) return false;
            foreach (var item in collectibles)
                if (item != null && item.Id == targetId) return true;
            return false;
        }

        internal bool Prepare(JourneySaveData journey = null)
        {
            if (!isActiveAndEnabled) return false;
            var size = CameraBounds.size;
            if (!float.IsFinite(size.x) || !float.IsFinite(size.y) || size.x <= 0 || size.y <= 0)
                return false;

            if (collectibles == null || collectibles.Length == 0) return false;
            var ids = new HashSet<string>();
            var renderers = new HashSet<SpriteRenderer>();
            foreach (var item in collectibles)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Id) || !ids.Add(item.Id) || item.Mushroom == null
                    || item.Sprite == null || item.Sprite.sprite == null
                    || !item.Sprite.gameObject.activeInHierarchy
                    || item.Sprite.transform == transform || !item.Sprite.transform.IsChildOf(transform)
                    || !renderers.Add(item.Sprite)) return false;
            }

            HashSet<string> spawnedIds;
            if (journey != null)
            {
                // Saves without a spawn list came from maps where every position was populated.
                var savedIds = journey.spawnedTargetIds;
                spawnedIds = savedIds == null || savedIds.Length == 0 ? ids : new HashSet<string>(savedIds);
                if (!spawnedIds.IsSubsetOf(ids)) return false;
            }
            else if (!TryChooseSpawnPositions(out spawnedIds)) return false;

            spawnedCollectibles.Clear();
            targets.Clear();
            foreach (var item in collectibles)
            {
                item.BindShadow();
                bool spawned = spawnedIds.Contains(item.Id);
                item.SetVisible(spawned);
                if (!spawned) continue;
                spawnedCollectibles.Add(item);
                targets.Add(item.CreateTarget());
            }
            return true;
        }

        internal int GetSpawnCount(MushroomData mushroom)
        {
            int positions = 0;
            foreach (var item in collectibles)
                if (item?.Mushroom == mushroom) positions++;

            foreach (var entry in spawnCounts ?? Array.Empty<SpawnCount>())
                if (entry?.Mushroom == mushroom) return Mathf.Min(positions, entry.Count);
            return positions;
        }

        private bool TryChooseSpawnPositions(out HashSet<string> spawnedIds)
        {
            spawnedIds = new HashSet<string>();
            var limits = new Dictionary<MushroomData, int>();
            foreach (var entry in spawnCounts ?? Array.Empty<SpawnCount>())
                if (entry == null || entry.Mushroom == null || entry.Count <= 0
                    || !limits.TryAdd(entry.Mushroom, entry.Count)) return false;

            var candidates = new Dictionary<MushroomData, List<Collectible>>();
            foreach (var item in collectibles)
            {
                if (!candidates.TryGetValue(item.Mushroom, out var positions))
                {
                    positions = new List<Collectible>();
                    candidates.Add(item.Mushroom, positions);
                }
                positions.Add(item);
            }

            foreach (var pair in candidates)
            {
                var positions = pair.Value;
                int count = limits.TryGetValue(pair.Key, out int limit) ? Mathf.Min(limit, positions.Count) : positions.Count;
                for (int index = 0; index < count; index++)
                {
                    int chosen = count == positions.Count ? index : UnityEngine.Random.Range(index, positions.Count);
                    var item = positions[chosen];
                    positions[chosen] = positions[index];
                    spawnedIds.Add(item.Id);
                }
            }
            return true;
        }
    }
}
