using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace MyFreshMushroom.Tests
{
    public sealed class SessionSaveTests
    {
        private string directory;
        private string SavePath => Path.Combine(directory, "save.json");
        private static GameManager Session => Object.FindFirstObjectByType<GameManager>();
        private static ForestGridView Forest => Object.FindFirstObjectByType<ForestGridView>(FindObjectsInactive.Include);
        private static FacilityState StartingShelf => Forest.Facilities.Single(view =>
            view.State.InstanceId == "starting-oyster-shelf").State;

        [SetUp]
        public void UseTemporarySlot()
        {
            directory = Path.Combine(Application.temporaryCachePath, "save-test-" + System.Guid.NewGuid().ToString("N"));
            SaveManager.SaveDirectoryOverride = directory;
        }

        [UnityTearDown]
        public IEnumerator CleanTemporarySlot()
        {
            var scene = Session != null ? Session.gameObject.scene : default;
            if (scene.IsValid() && scene.isLoaded)
            {
                var empty = SceneManager.CreateScene("Save Test Cleanup");
                SceneManager.SetActiveScene(empty);
                yield return SceneManager.UnloadSceneAsync(scene);
                // The test runner or the next single-scene load will remove the active scene.
            }
            SaveManager.SaveDirectoryOverride = null;
            GameManager.TutorialEnabledOverride = null;
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

#if UNITY_EDITOR
        private const string FixtureRoot = "Assets/Tests/SaveFixtures";

        private static IEnumerable<string> ReleaseSaves()
        {
            var paths = Directory.Exists(FixtureRoot)
                ? Directory.GetFiles(FixtureRoot, "*.json", SearchOption.AllDirectories)
                : System.Array.Empty<string>();
            // Keep a failing test visible if the fixtures were accidentally omitted.
            if (paths.Length == 0) yield return "";
            foreach (string path in paths.OrderBy(p => p, System.StringComparer.Ordinal))
                yield return path.Substring(FixtureRoot.Length + 1).Replace('\\', '/');
        }

        [UnityTest]
        public IEnumerator ReleaseSaveCompatibility([ValueSource(nameof(ReleaseSaves))] string fixture)
        {
            Assert.That(fixture, Is.Not.Empty, $"No release saves found under {FixtureRoot}");
            Directory.CreateDirectory(directory);
            File.Copy(Path.Combine(FixtureRoot, fixture), SavePath);
            byte[] original = File.ReadAllBytes(SavePath);
            var source = JsonUtility.FromJson<SessionSaveData>(File.ReadAllText(SavePath));
            Assert.That(source, Is.Not.Null);
            Assert.That(source.version, Is.InRange(1, SessionSaveData.CurrentVersion));

            double start = Time.realtimeSinceStartupAsDouble;
            yield return Reload();
            var upgraded = SaveAndCheckProgress(source, start);
            if (source.version < SessionSaveData.CurrentVersion)
            {
                string archive = Path.Combine(directory, "Backups", $"save_v{source.version}.json");
                CollectionAssert.AreEqual(original, File.ReadAllBytes(archive), "Pre-migration backup");
            }

            // Isolate the second load so a broken new save cannot fall back to the original .bak.
            string secondSlot = Path.Combine(directory, "roundtrip");
            Directory.CreateDirectory(secondSlot);
            File.Copy(SavePath, Path.Combine(secondSlot, "save.json"));
            SaveManager.SaveDirectoryOverride = secondSlot;
            start = Time.realtimeSinceStartupAsDouble;
            yield return Reload();
            SaveAndCheckProgress(upgraded, start);
        }

        private static SessionSaveData SaveAndCheckProgress(SessionSaveData expected, double start)
        {
            var game = Session;
            Assert.That(game, Is.Not.Null, "The save did not load into the main scene.");
            Assert.That(game.Saves.WriteBlocked, Is.False);
            Assert.That(game.PendingJourney, Is.Null);
            game.Saves.RequestCheckpoint();
            Assert.That(game.Saves.Flush(), Is.True);
            string path = Path.Combine(SaveManager.SaveDirectoryOverride, "save.json");
            var actual = JsonUtility.FromJson<SessionSaveData>(File.ReadAllText(path));
            Assert.That(actual.version, Is.EqualTo(SessionSaveData.CurrentVersion));
            Assert.That(actual.firstExplorationCollected, Is.EqualTo(expected.firstExplorationCollected));
            CollectionAssert.AreEquivalent(expected.discoveredMushroomIds, actual.discoveredMushroomIds);
            Assert.That(JsonUtility.ToJson(actual.tutorial), Is.EqualTo(JsonUtility.ToJson(expected.tutorial)));
            foreach (var item in expected.inventory)
            {
                var saved = actual.inventory.SingleOrDefault(i => i.mushroomId == item.mushroomId);
                Assert.That(saved, Is.Not.Null, item.mushroomId);
                Assert.That(saved.mushrooms, Is.EqualTo(item.mushrooms), item.mushroomId);
                Assert.That(saved.spawn, Is.EqualTo(item.spawn), item.mushroomId);
            }

            // Growth and cooldowns advance with unscaled frame time while the scene loads.
            double elapsed = Time.realtimeSinceStartupAsDouble - start + 0.01;
            Assert.That(actual.facilities.Length, Is.EqualTo(expected.facilities.Length));
            foreach (var facility in expected.facilities)
            {
                var saved = actual.facilities.SingleOrDefault(f => f.instanceId == facility.instanceId);
                Assert.That(saved, Is.Not.Null, facility.instanceId);
                Assert.That((saved.definitionId, saved.x, saved.y, saved.flipped, saved.cropMushroomId, saved.cycle, saved.watered),
                    Is.EqualTo((facility.definitionId, facility.x, facility.y, facility.flipped, facility.cropMushroomId,
                        facility.cycle, facility.watered)), facility.instanceId);
                Assert.That(saved.elapsedSeconds, Is.InRange(facility.elapsedSeconds, facility.elapsedSeconds + elapsed),
                    facility.instanceId);
            }
            foreach (var area in expected.areas)
            {
                var saved = actual.areas.SingleOrDefault(a => a.areaId == area.areaId);
                Assert.That(saved, Is.Not.Null, area.areaId);
                Assert.That(saved.restorationStages, Is.EqualTo(area.restorationStages), area.areaId);
                Assert.That(saved.remainingCooldownSeconds,
                    Is.InRange(System.Math.Max(0, area.remainingCooldownSeconds - elapsed), area.remainingCooldownSeconds),
                    area.areaId);
                var visits = area.visitedMapIds ?? System.Array.Empty<string>();
                if (expected.version < 5 && expected.journey.active && expected.journey.areaId == area.areaId
                    && expected.journey.mapId != game.ForestAreas[area.areaId].Definition.TutorialExplorationMap?.SaveId)
                    visits = new[] { expected.journey.mapId };
                CollectionAssert.AreEqual(visits, saved.visitedMapIds, area.areaId);
            }

            var journey = expected.journey;
            Assert.That(actual.journey.active, Is.EqualTo(journey.active));
            if (journey.active)
            {
                Assert.That(actual.journey.areaId, Is.EqualTo(journey.areaId));
                Assert.That(actual.journey.mapId, Is.EqualTo(journey.mapId));
                CollectionAssert.AreEquivalent(journey.spawnedTargetIds, actual.journey.spawnedTargetIds);
                CollectionAssert.AreEquivalent(journey.collectedTargetIds, actual.journey.collectedTargetIds);
            }
            return actual;
        }

        [Test]
        public void ExplorationUsesTheSameYieldAndSignalsFirstDiscoveryOncePerSpecies()
        {
            var areaData = UnityEditor.AssetDatabase.LoadAssetAtPath<ForestAreaData>(
                "Assets/Data/ForestArea/SmallForestPath.asset");
            var shiitake = UnityEditor.AssetDatabase.LoadAssetAtPath<MushroomData>(
                "Assets/Data/Mushrooms/ShiitakeMushroom.asset");
            var oyster = UnityEditor.AssetDatabase.LoadAssetAtPath<MushroomData>(
                "Assets/Data/Mushrooms/OysterMushroom.asset");
            var area = new ForestAreaState(areaData);
            var inventory = new InventoryService(new[] { shiitake.Id, oyster.Id });
            var progress = new ProgressState();
            var exploration = new ExplorationService(inventory, progress, areaData, shiitake.Id,
                new[] { shiitake, oyster }, new Dictionary<string, ForestAreaState> { [areaData.Id] = area });
            var discoveries = new List<string>();
            exploration.FirstDiscovered += discoveries.Add;

            Assert.That(exploration.TryEnter(area, new[]
            {
                new ExplorationTarget("first-shiitake", shiitake, 3),
                new ExplorationTarget("second-shiitake", shiitake, 3),
                new ExplorationTarget("oyster", oyster, 2)
            }), Is.True);

            Assert.That(inventory.TryAdd(shiitake.Id, ResourceKind.Mushroom, int.MaxValue), Is.True);
            Assert.That(exploration.TryCollect("first-shiitake"), Is.False);
            Assert.That(discoveries, Is.Empty);
            Assert.That(progress.IsDiscovered(shiitake.Id), Is.False);
            Assert.That(inventory.TrySpend(shiitake.Id, ResourceKind.Mushroom, int.MaxValue), Is.True);

            Assert.That(exploration.TryCollect("first-shiitake"), Is.True);
            Assert.That(inventory.State.GetAmounts(shiitake.Id).Mushrooms, Is.EqualTo(3));
            Assert.That(exploration.TryCollect("second-shiitake"), Is.True);
            Assert.That(inventory.State.GetAmounts(shiitake.Id).Mushrooms, Is.EqualTo(6));
            Assert.That(exploration.TryCollect("oyster"), Is.True);
            CollectionAssert.AreEqual(new[] { shiitake.Id, oyster.Id }, discoveries);
        }

        [Test]
        public void ExplorationSpawnsPerSpeciesAndRestoresSavedPositions()
        {
            var prefabPath = UnityEditor.AssetDatabase.GUIDToAssetPath("2238ec3afbf0449dbe24d5505ce33aca");
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            var map = Object.Instantiate(prefab).GetComponent<ExplorationMap>();
            try
            {
                var settings = new UnityEditor.SerializedObject(map);
                var candidates = settings.FindProperty("collectibles");
                var otherMushroom = UnityEditor.AssetDatabase.LoadAssetAtPath<MushroomData>(
                    "Assets/Data/Mushrooms/ShiitakeMushroom.asset");
                var firstMushroom = UnityEditor.AssetDatabase.LoadAssetAtPath<MushroomData>(
                    "Assets/Data/Mushrooms/OysterMushroom.asset");
                candidates.arraySize = 3;
                for (int i = 0; i < 2; i++)
                    candidates.GetArrayElementAtIndex(i).FindPropertyRelative("mushroom").objectReferenceValue = firstMushroom;
                var otherCandidate = candidates.GetArrayElementAtIndex(2);
                otherCandidate.FindPropertyRelative("id").stringValue = "test-shiitake";
                otherCandidate.FindPropertyRelative("mushroom").objectReferenceValue = otherMushroom;
                otherCandidate.FindPropertyRelative("yield").intValue = 1;
                var counts = settings.FindProperty("spawnCounts");
                counts.arraySize = 1;
                counts.GetArrayElementAtIndex(0).FindPropertyRelative("mushroom").objectReferenceValue = firstMushroom;
                counts.GetArrayElementAtIndex(0).FindPropertyRelative("count").intValue = 1;
                settings.ApplyModifiedPropertiesWithoutUndo();
                var shadows = map.Collectibles.ToDictionary(candidate => candidate.Id, candidate =>
                {
                    return candidate.Sprite.transform.Cast<Transform>()
                        .First(child => child.name.StartsWith("Shadow", System.StringComparison.Ordinal))
                        .GetComponent<SpriteRenderer>();
                });

                Assert.That(map.Prepare(), Is.True);
                var selected = map.Targets.Select(target => target.Id).ToArray();
                Assert.That(selected, Has.Length.EqualTo(2));
                Assert.That(selected, Does.Contain("test-shiitake"));
                var hidden = map.Collectibles.Single(candidate => !selected.Contains(candidate.Id));
                Assert.That(hidden.Sprite.enabled, Is.False);
                Assert.That(shadows[hidden.Id].forceRenderingOff, Is.True);
                var visible = map.SpawnedCollectibles[0];
                Assert.That(shadows[visible.Id].forceRenderingOff, Is.False);
                visible.SetVisible(false);
                Assert.That(visible.Sprite.enabled, Is.False);
                Assert.That(shadows[visible.Id].forceRenderingOff, Is.True);

                settings.Update();
                counts.GetArrayElementAtIndex(0).FindPropertyRelative("count").intValue = 2;
                settings.ApplyModifiedPropertiesWithoutUndo();
                var saved = JsonUtility.FromJson<JourneySaveData>(JsonUtility.ToJson(
                    new JourneySaveData { spawnedTargetIds = selected }));
                Assert.That(map.Prepare(saved), Is.True);
                CollectionAssert.AreEqual(selected, map.Targets.Select(target => target.Id));
                Assert.That(hidden.Sprite.enabled, Is.False);
                Assert.That(shadows[hidden.Id].forceRenderingOff, Is.True);
                Assert.That(shadows[visible.Id].forceRenderingOff, Is.False);

                Assert.That(map.Prepare(new JourneySaveData()), Is.True);
                Assert.That(map.Targets, Has.Count.EqualTo(3));
                Assert.That(hidden.Sprite.enabled, Is.True);
                Assert.That(shadows[hidden.Id].forceRenderingOff, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(map.gameObject);
            }
        }
#endif

        [UnityTest]
        public IEnumerator CheckpointBatchesChangesAndAFailedWritePreservesTheLastSave()
        {
            yield return Reload();
            string id = Session.StartingMushroom.Id;
            string initial = File.ReadAllText(SavePath);
            Assert.That(Session.Inventory.TryAdd(id, ResourceKind.Mushroom, 9), Is.True);
            Assert.That(Session.Inventory.TrySpend(id, ResourceKind.Mushroom, 2), Is.True);
            Assert.That(File.ReadAllText(SavePath), Is.EqualTo(initial));
            yield return new WaitForSecondsRealtime(5.1f);
            var lastSaved = File.ReadAllText(SavePath);
            Assert.That(JsonUtility.FromJson<SessionSaveData>(lastSaved).inventory
                .Single(entry => entry.mushroomId == id).mushrooms, Is.EqualTo(7));

            var blockedPath = SavePath + ".tmp";
            Directory.CreateDirectory(blockedPath);
            Assert.That(Session.Inventory.TryAdd(id, ResourceKind.Mushroom, 3), Is.True);
            Assert.That(Session.Saves.Flush(), Is.False);
            Assert.That(File.ReadAllText(SavePath), Is.EqualTo(lastSaved));
            Assert.That(Session.Inventory.State.GetAmounts(id).Mushrooms, Is.EqualTo(10));
            Directory.Delete(blockedPath);
            Assert.That(Session.Saves.Flush(), Is.True);
        }

        [UnityTest]
        public IEnumerator ReloadResumesWateredCropAndTutorialWithoutOfflineGrowthOrExtraResources()
        {
            yield return Reload();
            Assert.That(Session.Tutorial.Step, Is.EqualTo(TutorialStep.FirstInoculation));
            var mushroom = Session.StartingMushroom;
            Assert.That(Session.Inventory.State.GetAmounts(mushroom.Id).Spawn, Is.EqualTo(3));
            Assert.That(Session.Saves.Flush(), Is.True);
            Assert.That(File.Exists(SavePath), Is.True);

            Assert.That(Session.Cultivation.TryInoculate(StartingShelf), Is.True);
            Session.Tutorial.ContinueMessage();
            Session.Cultivation.Tick(mushroom.GrowthDurationSeconds);
            Assert.That(Session.Cultivation.TryHarvest(StartingShelf), Is.True);
            var recipe = Session.SpawnProduction.Recipes.Single(entry => entry.Mushroom == mushroom);
            Assert.That(Session.SpawnProduction.TryProduce(recipe, 1), Is.True);
            Assert.That(Session.Cultivation.TryInoculate(StartingShelf), Is.True);
            Session.Cultivation.Tick(StartingShelf.Cultivation.SecondsUntilWatering + 1);
            Assert.That(Session.Cultivation.TryWater(StartingShelf), Is.True);

            double elapsed = StartingShelf.Cultivation.ElapsedSeconds;
            var amounts = Session.Inventory.State.GetAmounts(mushroom.Id);
            Assert.That(Session.Saves.Flush(), Is.True);
            var save = JsonUtility.FromJson<SessionSaveData>(File.ReadAllText(SavePath));
            save.savedAtUtc = System.DateTime.UtcNow.AddHours(-3).ToString("O");
            File.WriteAllText(SavePath, JsonUtility.ToJson(save));
            yield return Reload();

            Assert.That(Session.Tutorial.Step, Is.EqualTo(TutorialStep.WateringComplete));
            Assert.That(Session.Tutorial.IsMessageOpen, Is.True);
            Assert.That(StartingShelf.Cultivation.ElapsedSeconds, Is.EqualTo(elapsed).Within(0.001));
            Assert.That(StartingShelf.Cultivation.HasBeenWatered, Is.True);
            Assert.That(Session.Inventory.State.GetAmounts(mushroom.Id).Spawn, Is.EqualTo(amounts.Spawn));
            Assert.That(Session.Inventory.State.GetAmounts(mushroom.Id).Mushrooms, Is.EqualTo(amounts.Mushrooms));
            Session.Tutorial.ContinueMessage();
            Session.Cultivation.Tick(mushroom.GrowthDurationSeconds);
            Assert.That(Session.Cultivation.TryHarvest(StartingShelf), Is.True);
            Assert.That(Session.Cultivation.TryHarvest(StartingShelf), Is.False);
            Assert.That(Session.Tutorial.Step, Is.EqualTo(TutorialStep.AwaitFirstExploration));

            Session.Tutorial.ContinueMessage();
            Object.FindFirstObjectByType<ExplorationManager>().Enter();
            yield return new WaitUntil(() => !SceneFade.IsRunning);
            Assert.That(Session.Exploration.IsExploring, Is.True);
            Session.Tutorial.ContinueMessage();
            var target = Object.FindFirstObjectByType<ExplorationMap>().Targets.First(entry =>
                entry.Mushroom.Id == Session.Exploration.MushroomId);
            Assert.That(Session.Exploration.TryCollect(target.Id), Is.True);
            int firstReward = Session.Inventory.State.GetAmounts(target.Mushroom.Id).Mushrooms;
            Assert.That(Session.Saves.Flush(), Is.True);
            var savedJourney = JsonUtility.FromJson<SessionSaveData>(File.ReadAllText(SavePath)).journey;
            CollectionAssert.AreEquivalent(Object.FindFirstObjectByType<ExplorationMap>().Targets.Select(entry => entry.Id),
                savedJourney.spawnedTargetIds);
            yield return Reload();
            Assert.That(Session.Tutorial.Step, Is.EqualTo(TutorialStep.Completed));
            Assert.That(Session.Progress.FirstExplorationCollected, Is.True);
            Assert.That(Session.Exploration.IsTargetCollected(target.Id), Is.True);
            Session.Tutorial.ContinueMessage();
            Assert.That(Session.Exploration.TryCollect(target.Id), Is.False);
            Assert.That(Session.Inventory.State.GetAmounts(target.Mushroom.Id).Mushrooms, Is.EqualTo(firstReward));
        }

        [UnityTest]
        public IEnumerator TutorialExplorationUsesDedicatedMapForRetryAndResume()
        {
            GameManager.TutorialEnabledOverride = true;
            yield return Reload();
            Session.Progress.CurrentTutorialStep = TutorialStep.AwaitFirstExploration;
            Session.Tutorial.ContinueMessage();

            var manager = Object.FindFirstObjectByType<ExplorationManager>();
            var area = Session.ForestAreas[Session.Exploration.FirstArea.Id];
            manager.Enter();
            yield return new WaitUntil(() => !SceneFade.IsRunning);
            Assert.That(Session.Exploration.ActiveMapId, Is.EqualTo("first-forest"));
            Session.Tutorial.ContinueMessage();
            Assert.That(Session.Tutorial.Step, Is.EqualTo(TutorialStep.FindFirstMushroom));

            Assert.That(Session.Exploration.RequestLeave(), Is.True);
            manager.ConfirmReturn();
            yield return new WaitUntil(() => !SceneFade.IsRunning);
            Session.Exploration.Tick(area.Definition.ExplorationCooldownSeconds);
            Assert.That(manager.EntryArea, Is.SameAs(area));
            Assert.That(manager.EnterButton.interactable, Is.True);
            manager.Enter();
            yield return new WaitUntil(() => !SceneFade.IsRunning);
            Assert.That(Session.Exploration.ActiveMapId, Is.EqualTo("first-forest"));
            Assert.That(Session.Saves.Flush(), Is.True);
            yield return Reload();

            Assert.That(Session.Exploration.ActiveMapId, Is.EqualTo("first-forest"));
            Assert.That(Session.Exploration.ActiveArea.VisitedMapIds, Is.Empty);
            Assert.That(Session.Tutorial.Step, Is.EqualTo(TutorialStep.FindFirstMushroom));
            var target = Object.FindFirstObjectByType<ExplorationMap>().Targets.Single(item =>
                item.Mushroom.Id == Session.Exploration.MushroomId);
            Assert.That(Session.Exploration.TryCollect(target.Id), Is.True);
            Assert.That(Session.Tutorial.Step, Is.EqualTo(TutorialStep.Completed));
            Session.Tutorial.ContinueMessage();

            manager = Object.FindFirstObjectByType<ExplorationManager>();
            area = Session.ForestAreas[Session.Exploration.FirstArea.Id];
            Assert.That(Session.Exploration.RequestLeave(), Is.True);
            manager.ConfirmReturn();
            yield return new WaitUntil(() => !SceneFade.IsRunning);
            Session.Exploration.Tick(area.Definition.ExplorationCooldownSeconds);
            Object.FindFirstObjectByType<WorldInteractionController>().SelectAreaFromPanel(area);
            manager.Enter();
            yield return new WaitUntil(() => !SceneFade.IsRunning);
            var normalIds = area.Definition.ExplorationMapPrefabs.Select(p => p.GetComponent<ExplorationMap>().SaveId);
            Assert.That(normalIds, Does.Contain(Session.Exploration.ActiveMapId));
            string activeId = Session.Exploration.ActiveMapId;
            CollectionAssert.AreEqual(new[] { activeId }, area.VisitedMapIds);
            Assert.That(Session.Saves.Flush(), Is.True);
            yield return Reload();
            Assert.That(Session.Exploration.ActiveMapId, Is.EqualTo(activeId));
            CollectionAssert.AreEqual(new[] { activeId }, Session.Exploration.ActiveArea.VisitedMapIds);

            var legacy = JsonUtility.FromJson<SessionSaveData>(File.ReadAllText(SavePath));
            legacy.version = 4;
            foreach (var entry in legacy.areas) entry.visitedMapIds = null;
            File.WriteAllText(SavePath, JsonUtility.ToJson(legacy));
            byte[] original = File.ReadAllBytes(SavePath);
            yield return Reload();
            Assert.That(Session.Exploration.ActiveMapId, Is.EqualTo(activeId));
            CollectionAssert.AreEqual(new[] { activeId }, Session.Exploration.ActiveArea.VisitedMapIds);
            Assert.That(Session.Saves.Flush(), Is.True);
            CollectionAssert.AreEqual(original, File.ReadAllBytes(Path.Combine(directory, "Backups", "save_v4.json")));
            Assert.That(JsonUtility.FromJson<SessionSaveData>(File.ReadAllText(SavePath)).version,
                Is.EqualTo(SessionSaveData.CurrentVersion));
        }

        [UnityTest]
        public IEnumerator ExplorationCyclesSurviveReloadAndOnlyConsumeSuccessfulEntries()
        {
            GameManager.TutorialEnabledOverride = false;
            yield return Reload();
            string areaId = Session.Exploration.FirstArea.Id;
            var area = Session.ForestAreas[areaId];
            var ids = area.Definition.ExplorationMapPrefabs.Select(p => p.GetComponent<ExplorationMap>().SaveId).ToArray();
            string previous = null;
            for (int cycle = 0; cycle < 2; cycle++)
            {
                var visits = new List<string>();
                for (int i = 0; i < ids.Length; i++)
                {
                    var service = Session.Exploration;
                    Assert.That(service.TryChooseExplorationMap(area, out var map), Is.True);
                    if (ids.Length > 1) Assert.That(map.SaveId, Is.Not.EqualTo(previous));
                    var before = area.VisitedMapIds.ToArray();
                    Assert.That(service.TryEnter(area, null, map.SaveId), Is.False);
                    CollectionAssert.AreEqual(before, area.VisitedMapIds);
                    var target = new ExplorationTarget("test-target", service.FirstMushroom, 1, "");
                    Assert.That(service.TryEnter(area, new[] { target }, map.SaveId), Is.True);
                    visits.Add(map.SaveId);
                    previous = map.SaveId;
                    service.Leave();
                    service.Tick(area.Definition.ExplorationCooldownSeconds);
                    if (cycle == 0 && (i == 0 || i == ids.Length - 1))
                    {
                        Assert.That(Session.Saves.Flush(), Is.True);
                        yield return Reload();
                        area = Session.ForestAreas[areaId];
                    }
                    CollectionAssert.AreEqual(visits, area.VisitedMapIds);
                    Assert.That(Session.ForestAreas["stump-forest"].VisitedMapIds, Is.Empty);
                }
                CollectionAssert.AreEquivalent(ids, visits);
            }
        }

        [UnityTest]
        public IEnumerator ShelfCostAndRefundDependOnSameSpeciesCountAfterReload()
        {
            GameManager.TutorialEnabledOverride = false;
            yield return Reload();
            var mushroom = Session.Exploration.FirstMushroom;
            var definition = Session.BuildableFacilities.Single(data => data.SupportedMushroom == mushroom);
            Assert.That(Forest.Facilities.Count, Is.EqualTo(2));
            Assert.That(Session.CanAffordFacility(definition), Is.False);
            Assert.That(Session.Progress.TryDiscover(mushroom.Id), Is.True);
            Assert.That(Session.TryBuildFacility(definition, StartingShelf.Origin, false, out _), Is.False);
            var cell = FindPlacement(definition, false);
            Assert.That(Session.TryBuildFacility(definition, cell, false, out var free), Is.True);
            Assert.That(Session.TryDemolishFacility(free), Is.True);
            Assert.That(Session.Inventory.State.GetAmounts(mushroom.Id).Mushrooms, Is.Zero);
            Assert.That(Session.Saves.Flush(), Is.True);
            yield return Reload();

            Assert.That(Session.GetConstructionCost(definition), Is.Zero);
            Assert.That(Session.TryBuildFacility(definition, cell, false, out var rebuilt), Is.True);
            Assert.That(Session.GetDemolitionRefund(rebuilt), Is.Zero);
            Assert.That(Session.CanAffordFacility(definition), Is.False);
            cell = FindPlacement(definition, false);
            Assert.That(Session.Inventory.TryAdd(mushroom.Id, ResourceKind.Mushroom, definition.ConstructionCost), Is.True);
            Assert.That(Session.TryBuildFacility(definition, cell, false, out var paid), Is.True);
            Assert.That(Session.Inventory.State.GetAmounts(mushroom.Id).Mushrooms, Is.Zero);
            Assert.That(Session.GetDemolitionRefund(rebuilt), Is.EqualTo(definition.ConstructionCost));
            Assert.That(Session.GetDemolitionRefund(paid), Is.EqualTo(definition.ConstructionCost));
            Assert.That(Session.GetDemolitionRefund(StartingShelf), Is.Zero);
            string id = paid.InstanceId;
            Assert.That(Session.Saves.Flush(), Is.True);
            yield return Reload();

            var restored = Forest.Facilities.Single(view => view.State.InstanceId == id).State;
            Assert.That(Session.TryDemolishFacility(restored), Is.True);
            Assert.That(Session.TryDemolishFacility(restored), Is.False);
            Assert.That(Session.GetConstructionCost(definition), Is.EqualTo(definition.ConstructionCost));
            Assert.That(Session.Inventory.State.GetAmounts(mushroom.Id).Mushrooms, Is.EqualTo(definition.ConstructionCost));
        }

        [UnityTest]
        public IEnumerator ReloadRestoresFacilityRosterAreaUnlockAndTimers()
        {
            GameManager.TutorialEnabledOverride = false;
            yield return Reload();
            var definition = StartingShelf.Definition;
            var mushroomId = definition.SupportedMushroom.Id;
            Assert.That(Session.Inventory.TryAdd(mushroomId, ResourceKind.Mushroom, definition.ConstructionCost), Is.True);
            Vector2Int buildCell = FindPlacement(definition, false);
            Assert.That(Session.TryBuildFacility(definition, buildCell, false, out var built), Is.True);
            Vector2Int moveCell = FindPlacement(definition, true);
            Assert.That(Session.TryMoveFacility(built, moveCell, true), Is.True);
            Assert.That(Session.TryDemolishFacility(StartingShelf), Is.True);
            Assert.That(Session.GetConstructionCost(definition), Is.EqualTo(definition.ConstructionCost));
            Assert.That(Session.Inventory.State.GetAmounts(mushroomId).Mushrooms, Is.EqualTo(definition.ConstructionCost));
            var workbench = Forest.Facilities.Single(view => view.State.Definition.Kind == FacilityKind.SpawnWorkbench).State;
            Vector2Int workbenchCell = FindPlacement(workbench.Definition, true);
            Assert.That(Session.TryMoveFacility(workbench, workbenchCell, true), Is.True);
            string builtId = built.InstanceId;
            string workbenchId = workbench.InstanceId;
            int facilityCount = Forest.Facilities.Count;

            var area = Session.ForestAreas["stump-forest"];
            Assert.That(Session.Restoration.TryGetCosts(area, 0, out var costs), Is.True);
            foreach (var cost in costs)
                Assert.That(Session.Inventory.TryAdd(cost.Key, ResourceKind.Mushroom, cost.Value), Is.True);
            Assert.That(Session.Restoration.TryRestore(area, 0), Is.True);
            var firstArea = Session.ForestAreas[Session.Exploration.FirstArea.Id];
            var map = firstArea.Definition.ExplorationMapPrefabs[0].GetComponent<ExplorationMap>();
            var target = new ExplorationTarget("test-target", Session.Exploration.FirstMushroom, 1, "");
            Assert.That(Session.Exploration.TryEnter(firstArea, new[] { target }, map.SaveId), Is.True);
            Session.Exploration.Leave();
            Session.Exploration.Tick(10);
            double cooldown = firstArea.RemainingCooldownSeconds;
            Assert.That(Session.Saves.Flush(), Is.True);
            yield return Reload();

            Assert.That(Forest.Facilities.Count, Is.EqualTo(facilityCount));
            Assert.That(Forest.Facilities.Any(view => view.State.InstanceId == "starting-oyster-shelf"), Is.False);
            var restored = Forest.Facilities.Single(view => view.State.InstanceId == builtId).State;
            Assert.That(Session.GetConstructionCost(definition), Is.EqualTo(definition.ConstructionCost));
            Assert.That(Session.GetDemolitionRefund(restored), Is.Zero);
            Assert.That(restored.Origin, Is.EqualTo(moveCell));
            Assert.That(restored.IsFlipped, Is.True);
            var restoredWorkbench = Forest.Facilities.Single(view => view.State.InstanceId == workbenchId).State;
            Assert.That(restoredWorkbench.Origin, Is.EqualTo(workbenchCell));
            Assert.That(restoredWorkbench.IsFlipped, Is.True);
            Assert.That(Session.ForestAreas[area.Definition.Id].CompletedRestorationStages, Is.EqualTo(1));
            Assert.That(Session.ForestAreas[area.Definition.Id].IsExplorationUnlocked, Is.True);
            Assert.That(Session.ForestAreas[firstArea.Definition.Id].RemainingCooldownSeconds,
                Is.InRange(cooldown - 1, cooldown));
            Assert.That(Session.TryDemolishFacility(restored), Is.True);
            Assert.That(Session.Inventory.State.GetAmounts(mushroomId).Mushrooms, Is.EqualTo(definition.ConstructionCost));
            Assert.That(Session.GetConstructionCost(definition), Is.Zero);
        }

        [UnityTest]
        public IEnumerator ReloadShowsRestoredGroundWithoutReplayingAnimation()
        {
            GameManager.TutorialEnabledOverride = false;
            yield return Reload();
            var area = Session.ForestAreas["stump-forest"];
            Assert.That(Session.Restoration.TryGetCosts(area, 0, out var costs), Is.True);
            foreach (var cost in costs)
                Assert.That(Session.Inventory.TryAdd(cost.Key, ResourceKind.Mushroom, cost.Value), Is.True);
            Assert.That(Session.Restoration.TryRestore(area, 0), Is.True);
            Assert.That(Forest.IsPresentingRestoration, Is.True);
            Assert.That(Session.Saves.Flush(), Is.True);
            yield return Reload();

            Assert.That(Session.ForestAreas[area.Definition.Id].CompletedRestorationStages, Is.EqualTo(1));
            Assert.That(Forest.IsPresentingRestoration, Is.False);
            var areaRoot = Forest.transform.Find("Ground/" + area.Definition.DisplayName);
            Assert.That(areaRoot.GetComponentInChildren<GroundRestorationEffect>(true), Is.Null);
            var restored = areaRoot.GetComponentInChildren<RestorationObjects>().transform;
            var prefab = area.Definition.RestorationStages[0].RestoredAppearancePrefab.transform;
            Assert.That(restored.Find("Ground").GetComponent<SpriteRenderer>().color.a,
                Is.EqualTo(prefab.Find("Ground").GetComponent<SpriteRenderer>().color.a));
            Assert.That(restored.Find("tree").localScale, Is.EqualTo(prefab.Find("tree").localScale));
        }

        [UnityTest]
        public IEnumerator TitleStartsANewGameWithoutAnExistingSave()
        {
            Assert.That(SceneUtility.GetScenePathByBuildIndex(0), Is.EqualTo("Assets/Scenes/TitleScene.unity"));
            yield return SceneManager.LoadSceneAsync(GameManager.TitleScene);
            yield return null;

            var background = GameObject.Find("Background").GetComponent<Image>();
            Assert.That(background.sprite, Is.Not.Null);
            Assert.That(TitleButton("Continue").interactable, Is.False);
            TitleButton("Settings").onClick.Invoke();
            Assert.That(GameObject.Find("Popup Backdrop"), Is.Not.Null);
            Assert.That(GameObject.Find("Cancel Confirmation"), Is.Null);
            GameObject.Find("Close Popup").GetComponent<Button>().onClick.Invoke();
            Assert.That(GameObject.Find("Popup Backdrop"), Is.Null);
            TitleButton("New Game").onClick.Invoke();

            Assert.That(SceneFade.IsRunning, Is.True);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(GameManager.TitleScene));
            yield return FinishTransitionTo(GameManager.MainScene);
            Assert.That(Session.Tutorial.Step, Is.EqualTo(TutorialStep.FirstInoculation));
            Assert.That(File.Exists(SavePath), Is.True);
        }

        [UnityTest]
        public IEnumerator TitleFlushesAndResetClearsBothPrimaryAndBackup()
        {
            yield return Reload();
            Assert.That(Session.Saves.Flush(), Is.True);
            string id = Session.StartingMushroom.Id;
            Session.Inventory.TryAdd(id, ResourceKind.Mushroom, 21);
            ReturnToTitleFromSettings();
            Assert.That(JsonUtility.FromJson<SessionSaveData>(File.ReadAllText(SavePath))
                .inventory.Single(entry => entry.mushroomId == id).mushrooms, Is.EqualTo(21));
            yield return FinishTransitionTo(GameManager.TitleScene);
            Assert.That(TitleButton("Continue").interactable, Is.True);
            TitleButton("Continue").onClick.Invoke();
            yield return FinishTransitionTo(GameManager.MainScene);
            Assert.That(Session.Inventory.State.GetAmounts(id).Mushrooms, Is.EqualTo(21));

            ReturnToTitleFromSettings();
            yield return FinishTransitionTo(GameManager.TitleScene);
            TitleButton("New Game").onClick.Invoke();
            ClickConfirm();
            yield return FinishTransitionTo(GameManager.MainScene);
            Assert.That(Session.Inventory.State.GetAmounts(id).Mushrooms, Is.Zero);
            Assert.That(Session.Tutorial.Step, Is.EqualTo(TutorialStep.FirstInoculation));
            File.WriteAllText(SavePath, "{ invalid");
            yield return Reload();
            Assert.That(Session.Inventory.State.GetAmounts(id).Mushrooms, Is.Zero);
            Assert.That(Session.Inventory.State.GetAmounts(id).Spawn, Is.EqualTo(3));
            Assert.That(Session.Tutorial.IsMessageOpen, Is.True);
        }

        [UnityTest]
        public IEnumerator FailedContinueReturnsToTitleWithoutSavingInitialState()
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(SavePath, "{ invalid");
            File.WriteAllText(SavePath + ".bak", "{}");
            yield return SceneManager.LoadSceneAsync(GameManager.TitleScene);
            yield return null;
            TitleButton("Continue").onClick.Invoke();
            yield return FinishTransitionTo(GameManager.TitleScene);
            yield return null;
            Assert.That(GameObject.Find("Popup Backdrop"), Is.Not.Null);
            Assert.That(File.ReadAllText(SavePath), Is.EqualTo("{ invalid"));
            Assert.That(File.ReadAllText(SavePath + ".bak"), Is.EqualTo("{}"));
        }

        [Test]
        public void MigrationArchivesDistinctOriginalsWithoutReplacingEarlierCopies()
        {
            Directory.CreateDirectory(directory);
            string archive = Path.Combine(directory, "Backups");
            const string first = "{\"version\":4,\"areas\":[],\"journey\":{}}";
            foreach (var json in new[] { first, first, first + " " })
            {
                File.WriteAllText(SavePath, json);
                var store = new SessionSaveStore(directory);
                var restored = store.Load(data =>
                {
                    Assert.That(data.version, Is.EqualTo(SessionSaveData.CurrentVersion));
                    Assert.That(File.Exists(Path.Combine(archive, "save_v4.json")), Is.True);
                    return new RestoredSession(null, null, null, null, null, null);
                });
                Assert.That(restored, Is.Not.Null);
                Assert.That(store.NeedsRepair, Is.True);
                Assert.That(File.ReadAllText(SavePath), Is.EqualTo(json));
            }
            Assert.That(Directory.GetFiles(archive), Has.Length.EqualTo(2));
            Assert.That(File.ReadAllText(Path.Combine(archive, "save_v4.json")), Is.EqualTo(first));
            Assert.That(File.ReadAllText(Path.Combine(archive, "save_v4_1.json")), Is.EqualTo(first + " "));
        }

        [TestCase("{ invalid", false)]
        [TestCase("{\"version\":999}", false)]
        [TestCase("{\"version\":4,\"areas\":[],\"journey\":{}}", true)]
        public void FailedLoadBlocksWritesAndPreservesBothFiles(string json, bool preventArchive)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(SavePath, json);
            File.WriteAllText(SavePath + ".bak", "{}");
            if (preventArchive) File.WriteAllText(Path.Combine(directory, "Backups"), "blocked");
            var store = new SessionSaveStore(directory);
            Assert.That(store.Load(_ => throw new AssertionException("Unexpected restore")), Is.Null);
            Assert.That(store.WriteBlocked, Is.True);
            Assert.That(store.Write(new SessionSaveData()), Is.False);
            Assert.That(store.Write(new SessionSaveData(), reset: true), Is.False);
            Assert.That(File.ReadAllText(SavePath), Is.EqualTo(json));
            Assert.That(File.ReadAllText(SavePath + ".bak"), Is.EqualTo("{}"));
        }

        [UnityTest]
        public IEnumerator InvalidPrimaryRecoversThePreviousSnapshotAndRepairsThePrimary()
        {
            yield return Reload();
            string id = Session.StartingMushroom.Id;
            Session.Inventory.TryAdd(id, ResourceKind.Mushroom, 8);
            Assert.That(Session.Saves.Flush(), Is.True);
            Session.Inventory.TryAdd(id, ResourceKind.Mushroom, 7);
            Assert.That(Session.Saves.Flush(), Is.True);
            var primary = JsonUtility.FromJson<SessionSaveData>(File.ReadAllText(SavePath));
            primary.facilities[0].x = int.MaxValue;
            File.WriteAllText(SavePath, JsonUtility.ToJson(primary));
            yield return Reload();
            Assert.That(Session.Inventory.State.GetAmounts(id).Mushrooms, Is.EqualTo(8));
            Assert.That(Session.Saves.Flush(), Is.True);
            Assert.That(JsonUtility.FromJson<SessionSaveData>(File.ReadAllText(SavePath))
                .inventory.Single(entry => entry.mushroomId == id).mushrooms, Is.EqualTo(8));
            yield return Reload();
            Assert.That(Session.Inventory.State.GetAmounts(id).Mushrooms, Is.EqualTo(8));
        }

        private static IEnumerator FinishTransitionTo(string sceneName)
        {
            Assert.That(SceneFade.IsRunning, Is.True);
            yield return new WaitUntil(() => !SceneFade.IsRunning);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(sceneName));
        }

        private static IEnumerator Reload()
        {
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;
        }

        private static void ClickConfirm() => GameObject.Find("Confirm Action").GetComponent<Button>().onClick.Invoke();

        private static void ReturnToTitleFromSettings()
        {
            GameObject.Find("Settings Button").GetComponent<Button>().onClick.Invoke();
            var actions = GameObject.Find("Confirmation Actions").GetComponentsInChildren<Button>();
            Assert.That(actions, Has.Length.EqualTo(1));
            Assert.That(actions[0].GetComponentInChildren<TMP_Text>().text, Is.EqualTo("타이틀로 돌아가기"));
            actions[0].onClick.Invoke();
        }

        private static Button TitleButton(string name) => GameObject.Find(name).GetComponent<Button>();

        private static Vector2Int FindPlacement(FacilityData definition, bool flipped)
        {
            for (int x = Forest.Grid.MinCellCoordinate; x < Forest.Grid.MaxCellCoordinateExclusive; x++)
            for (int y = Forest.Grid.MinCellCoordinate; y < Forest.Grid.MaxCellCoordinateExclusive; y++)
            {
                var cell = new Vector2Int(x, y);
                if (Forest.CanPlace(definition, cell, flipped, null)) return cell;
            }
            throw new AssertionException("Expected a free facility placement.");
        }
    }
}
