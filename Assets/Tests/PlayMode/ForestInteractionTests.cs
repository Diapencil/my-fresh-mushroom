using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace MyFreshMushroom.Tests
{
    public sealed class ForestInteractionTests
    {
        [SetUp]
        public void UseUnrestrictedTestSession()
        {
            SaveManager.SaveDirectoryOverride = "";
            GameManager.TutorialEnabledOverride = false;
        }

        [TearDown]
        public void RestoreSessionSettings()
        {
            SaveManager.SaveDirectoryOverride = null;
            GameManager.TutorialEnabledOverride = null;
        }

        [UnityTest]
        public IEnumerator ActionRowRisesAgainForDifferentFacilitiesWithTheSameButtons()
        {
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;
            var forest = Object.FindFirstObjectByType<ForestGridView>();
            var row = (RectTransform)Object.FindFirstObjectByType<FacilityPanel>().transform;
            var shelf = forest.Facilities.Single(view => view.State.InstanceId == "starting-oyster-shelf").State;
            var session = Object.FindFirstObjectByType<GameManager>();
            var definition = session.BuildableFacilities.Single(data => data.SupportedMushroom == session.Exploration.FirstMushroom);
            session.Progress.TryDiscover(definition.SupportedMushroom.Id);
            var cell = FindFreeCell(forest, definition);
            Assert.That(session.TryBuildFacility(definition, cell, false, out var log), Is.True);

            forest.Selection.Select(shelf);
            Canvas.ForceUpdateCanvases();
            Assert.That(row.anchoredPosition.y, Is.LessThanOrEqualTo(-row.rect.height));
            var buttons = row.GetComponentsInChildren<Button>();
            yield return new WaitForSecondsRealtime(0.4f);
            var restingPosition = row.anchoredPosition;
            Assert.That(restingPosition.y, Is.GreaterThan(0f));

            forest.Selection.Select(log);
            Canvas.ForceUpdateCanvases();
            CollectionAssert.AreEqual(buttons, row.GetComponentsInChildren<Button>());
            Assert.That(row.anchoredPosition.y, Is.LessThanOrEqualTo(-row.rect.height));
            forest.Selection.Select(shelf);
            Canvas.ForceUpdateCanvases();
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.That(row.anchoredPosition, Is.EqualTo(restingPosition));
        }

        private static Vector2Int FindFreeCell(ForestGridView forest, FacilityData definition, FacilityState moving = null)
        {
            var grid = forest.Grid;
            var coordinates = Enumerable.Range(grid.MinCellCoordinate, grid.Size);
            var cells = from x in coordinates
                        from y in coordinates
                        let cell = new Vector2Int(x, y)
                        where (moving == null || cell != moving.Origin)
                            && forest.CanPlace(definition, cell, moving?.IsFlipped ?? false, moving)
                        orderby cell.sqrMagnitude
                        select cell;
            return cells.First();
        }

        private static void ClickFacility(WorldInteractionController input, FacilityView view)
        {
            Physics2D.SyncTransforms();
            Canvas.ForceUpdateCanvases();
            var center = view.GetComponent<PolygonCollider2D>().bounds.center;
            Assert.That(input.TrySelectAtScreenPosition(Camera.main.WorldToScreenPoint(center)), Is.True);
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator CultivationIndicatorTracksAvailableActions()
        {
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;
            var input = Object.FindFirstObjectByType<WorldInteractionController>();
            var service = Object.FindFirstObjectByType<GameManager>().Cultivation;
            var forest = Object.FindFirstObjectByType<ForestGridView>();
            var view = forest.Facilities.Single(item => item.State.InstanceId == "starting-oyster-shelf");
            var bench = forest.Facilities.Single(item => item.State.InstanceId == "starting-workbench").State;
            var panel = Object.FindFirstObjectByType<FacilityPanel>();
            forest.Selection.Select(bench);
            var originalButtons = panel.GetComponentsInChildren<Button>();
            var water = view.transform.Find("WaterIndicator(Clone)").gameObject;
            var harvest = view.transform.Find("HarvestIndicator(Clone)").gameObject;
            Assert.That(water.transform.Find("Icon").GetComponent<SpriteRenderer>().sprite.name, Is.EqualTo("WaterDrops"));
            Assert.That(harvest.transform.Find("Icon").GetComponent<SpriteRenderer>().sprite.name, Is.EqualTo("HarvestMushroom"));
            var shelf = view.State;
            Assert.That(water.activeSelf || harvest.activeSelf, Is.False);
            Assert.That(service.TryInoculate(shelf), Is.True);
            Assert.That(water.activeSelf || harvest.activeSelf, Is.False);
            service.Tick(shelf.Cultivation.SecondsUntilWatering);
            Assert.That(water.activeSelf, Is.True);
            Assert.That(harvest.activeSelf, Is.False);
            var waterCenter = water.GetComponent<SpriteRenderer>().bounds.center;
            Assert.That(input.TrySelectAtScreenPosition(Camera.main.WorldToScreenPoint(waterCenter)), Is.True);
            Assert.That(shelf.Cultivation.HasBeenWatered, Is.True);
            Assert.That(water.activeSelf, Is.True);
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.That(water.activeSelf || harvest.activeSelf, Is.False);
            Assert.That(forest.Selection.Selected, Is.SameAs(bench));
            CollectionAssert.AreEqual(originalButtons, panel.GetComponentsInChildren<Button>());
            ClickFacility(input, view);
            Assert.That(forest.Selection.Selected, Is.SameAs(shelf));
            var growingButtons = panel.GetComponentsInChildren<Button>();
            service.Tick(shelf.Cultivation.RemainingSeconds);
            Assert.That(water.activeSelf, Is.False);
            Assert.That(harvest.activeSelf, Is.True);
            var harvestCenter = harvest.GetComponent<SpriteRenderer>().bounds.center;
            Assert.That(input.TrySelectAtScreenPosition(Camera.main.WorldToScreenPoint(harvestCenter)), Is.True);
            Assert.That(shelf.Cultivation.Stage, Is.EqualTo(GrowthStage.Empty));
            Assert.That(harvest.activeSelf, Is.True);
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.That(water.activeSelf || harvest.activeSelf, Is.False);
            CollectionAssert.AreEqual(growingButtons, panel.GetComponentsInChildren<Button>());
            Assert.That(panel.InoculateButtonTransform.gameObject.activeSelf, Is.False);
            ClickFacility(input, view);
            Assert.That(panel.InoculateButtonTransform.gameObject.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator RestorationPreviewCanRestartAndFinishWithoutChangingProgress()
        {
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;
            var session = Object.FindFirstObjectByType<GameManager>();
            var area = session.ForestAreas["stump-forest"];
            var forest = Object.FindFirstObjectByType<ForestGridView>();
            var root = forest.transform.Find("Ground/" + area.Definition.DisplayName);
            var prefab = area.Definition.RestorationStages[0].RestoredAppearancePrefab.transform;
            forest.SendMessage("PlayPreview");
            var restored = root.GetComponentInChildren<RestorationObjects>().transform;
            Assert.That(restored.Find("leaf_1").localScale, Is.EqualTo(Vector3.zero));
            foreach (string path in new[] { "grass_1", "grass_2" })
            {
                Assert.That(restored.Find(path).localScale, Is.EqualTo(Vector3.zero), path);
                Assert.That(restored.Find(path).GetComponent<SpriteRenderer>().color.a,
                    Is.EqualTo(prefab.Find(path).GetComponent<SpriteRenderer>().color.a), path);
            }
            Assert.That(restored.Find("leaf_1/leaves_1").localScale, Is.EqualTo(prefab.Find("leaf_1/leaves_1").localScale));
            Assert.That(restored.Find("stump_0/moss_stump_0").GetComponent<SpriteRenderer>().color.a, Is.Zero);
            var effect = root.GetComponentInChildren<GroundRestorationEffect>();
            var ground = effect.GetComponent<SpriteRenderer>();
            var underlay = restored.Find("Ground").GetComponent<SpriteRenderer>();
            Assert.That(underlay.enabled, Is.True);
            Assert.That(underlay.color.a, Is.EqualTo(prefab.Find("Ground").GetComponent<SpriteRenderer>().color.a));
            Assert.That(underlay.sharedMaterial.renderQueue, Is.LessThan(ground.sharedMaterial.renderQueue));
            var properties = new MaterialPropertyBlock();
            int progressId = Shader.PropertyToID("_RestorationProgress");
            effect.AdvancePreview(5f, 1f);
            ground.GetPropertyBlock(properties);
            float firstStep = properties.GetFloat(progressId);
            Assert.That(firstStep, Is.InRange(0.001f, 0.03f));
            yield return new WaitForSecondsRealtime(0.35f);
            ground.GetPropertyBlock(properties);
            Assert.That(properties.GetFloat(progressId), Is.GreaterThan(firstStep).And.LessThan(0.5f));
            Assert.That(underlay.color.a, Is.EqualTo(prefab.Find("Ground").GetComponent<SpriteRenderer>().color.a));
            forest.SendMessage("ReplayPreview");
            Assert.That(root.GetComponentsInChildren<RestorationObjects>().Length, Is.EqualTo(1));
            float deadline = Time.realtimeSinceStartup + 8f;
            while (root.GetComponentInChildren<GroundRestorationEffect>() != null && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(root.GetComponentInChildren<GroundRestorationEffect>(), Is.Null);
            Assert.That(root.GetComponentInChildren<RestorationObjects>().transform.Find("leaf_1").localScale,
                Is.EqualTo(prefab.Find("leaf_1").localScale));
            forest.SendMessage("ReplayPreview");
            forest.SendMessage("CompletePreview");
            Assert.That(root.GetComponentInChildren<GroundRestorationEffect>(), Is.Null);
            Assert.That(root.GetComponentInChildren<RestorationObjects>().transform.Find("leaf_0").localScale,
                Is.EqualTo(prefab.Find("leaf_0").localScale));
            forest.SendMessage("ResetPreview");
            Assert.That(root.GetComponentInChildren<GroundRestorationEffect>(), Is.Not.Null);
            Assert.That(root.GetComponentInChildren<RestorationObjects>(), Is.Null);
            Assert.That(area.CompletedRestorationStages, Is.Zero);
            Assert.That(forest.IsPresentingRestoration, Is.False);
            forest.SendMessage("EndPreview");
        }
#endif

        [UnityTest]
        public IEnumerator ForestAreaPanelResumesFromCenterAfterHoverAndCancelsInterruptedClicks()
        {
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;
            var layer = Object.FindFirstObjectByType<ForestAreaPanelLayer>();
            var panel = layer.GetComponentsInChildren<ForestAreaPanel>().First();
            // Supply pointer states directly so the physical mouse cannot affect timing.
            layer.enabled = false;
            panel.UpdateMotion(true, true);
            yield return new WaitForSecondsRealtime(0.5f);
            float hoveredScale = panel.Scale;
            Assert.That(hoveredScale, Is.GreaterThan(1f));
            Assert.That(panel.OffsetPixels, Is.Zero.Within(0.001f));
            panel.Click();
            panel.Click();
            yield return new WaitForSecondsRealtime(0.35f);
            Assert.That(panel.Scale, Is.EqualTo(hoveredScale).Within(0.001f));
            panel.Click();
            panel.UpdateMotion(false, true);
            yield return new WaitForSecondsRealtime(0.85f);
            Assert.That(panel.Scale, Is.EqualTo(1f).Within(0.001f));
            Assert.That(panel.OffsetPixels, Is.GreaterThan(0f));
            panel.UpdateMotion(true, true);
            yield return null;
            panel.UpdateMotion(false, false);
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.That(panel.OffsetPixels, Is.Zero.Within(0.001f));
            Assert.That(panel.Scale, Is.EqualTo(1f).Within(0.001f));
            panel.Click();
            panel.gameObject.SetActive(false);
            Assert.That(panel.Scale, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator ForestAreaPanelSelectsTheAreaAndTracksRestorationAndCooldown()
        {
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;

            var session = Object.FindFirstObjectByType<GameManager>();
            var forest = Object.FindFirstObjectByType<ForestGridView>();
            var worldInput = Object.FindFirstObjectByType<WorldInteractionController>();
            var layer = Object.FindFirstObjectByType<ForestAreaPanelLayer>();
            var area = session.ForestAreas["stump-forest"];
            Assert.That(layer.GetComponentsInChildren<ForestAreaPanel>(true).Length, Is.EqualTo(2));
            var areaRoot = forest.transform.Find("Ground/" + area.Definition.DisplayName);
            Assert.That(areaRoot.Find("Area Ground"), Is.Null);
            var panel = layer.GetComponentsInChildren<ForestAreaPanel>(true)
                .Single(item => item.transform.Find("Card/Area Name").GetComponent<TMP_Text>().text == area.Definition.DisplayName);
            var label = panel.transform.Find("Card/Status").GetComponent<TMP_Text>();
            var icon = panel.transform.Find("Card/Status Icon").GetComponent<Image>();
            Assert.That(label.text, Is.EqualTo("복원 필요"));
            Assert.That(icon.sprite.name, Is.EqualTo("Lock"));

            var camera = Camera.main;
            camera.orthographicSize = 8f;
            camera.transform.position = new Vector3(areaRoot.position.x, areaRoot.position.y + 8.2f, camera.transform.position.z);
            yield return null;
            Assert.That(camera.WorldToScreenPoint(areaRoot.position).y, Is.LessThan(0f));
            Assert.That(panel.gameObject.activeInHierarchy, Is.True);
            Assert.That(RectTransformUtility.WorldToScreenPoint(null, label.transform.position).y, Is.GreaterThan(0f));
            camera.transform.position = new Vector3(areaRoot.position.x, areaRoot.position.y, camera.transform.position.z);
            camera.orthographicSize = 2f;
            yield return new WaitForSecondsRealtime(0.5f);
            // The layer multiplies camera zoom by the independent pointer animation.
            Assert.That(panel.transform.localScale.x / panel.Scale, Is.EqualTo(1.24f).Within(0.001f));
            camera.orthographicSize = 16f;
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.That(panel.transform.localScale.x / panel.Scale, Is.EqualTo(0.72f).Within(0.001f));
            camera.orthographicSize = 8f;
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.That(panel.transform.localScale.x / panel.Scale, Is.EqualTo(1f).Within(0.001f));

            Canvas.ForceUpdateCanvases();
            var button = panel.GetComponentInChildren<Button>();
            var normalColor = button.colors.normalColor;
            Assert.That(worldInput.TrySelectAtScreenPosition(camera.WorldToScreenPoint(areaRoot.position)), Is.True);
            Assert.That(worldInput.SelectedArea, Is.SameAs(area));
            Assert.That(button.colors.normalColor, Is.EqualTo(button.colors.highlightedColor));
            forest.Selection.Select(forest.Facilities[0].State);
            Assert.That(button.colors.normalColor, Is.EqualTo(normalColor));

            var card = (RectTransform)button.transform;
            var click = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(null, card.TransformPoint(card.rect.center)),
                button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(click, hits);
            Assert.That(hits[0].gameObject, Is.SameAs(button.gameObject));
            Assert.That(ExecuteEvents.Execute(hits[0].gameObject, click, ExecuteEvents.pointerClickHandler), Is.True);
            Assert.That(worldInput.SelectedArea, Is.SameAs(area));
            Assert.That(forest.Selection.Selected, Is.Null);
            Assert.That(button.colors.normalColor, Is.EqualTo(button.colors.highlightedColor));

            Assert.That(session.Restoration.TryGetCosts(area, 0, out var costs), Is.True);
            foreach (var cost in costs)
                session.Inventory.TryAdd(cost.Key, ResourceKind.Mushroom, cost.Value);

            var ground = areaRoot.GetComponentInChildren<GroundRestorationEffect>().GetComponent<SpriteRenderer>();
            var properties = new MaterialPropertyBlock();
            int progressId = Shader.PropertyToID("_RestorationProgress");
            ground.GetPropertyBlock(properties);
            Assert.That(properties.GetFloat(progressId), Is.Zero);
            var opacity = panel.GetComponent<CanvasGroup>();
            camera.orthographicSize = 4f;
            Assert.That(session.Restoration.TryRestore(area, 0), Is.True);
            Assert.That(area.IsExplorationUnlocked, Is.True);
            Assert.That(forest.IsPresentingRestoration, Is.True);
            Assert.That(worldInput.CanSelectForestArea, Is.False);
            Assert.That(label.text, Is.EqualTo("복원 필요"));
            float deadline = Time.realtimeSinceStartup + 12f;
            while (properties.GetFloat(progressId) == 0f && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                ground.GetPropertyBlock(properties);
            }
            Assert.That(properties.GetFloat(progressId), Is.InRange(0.000001f, 0.999999f));
            Assert.That(camera.orthographicSize, Is.EqualTo(6f).Within(0.001f));
            Assert.That(ground.enabled, Is.True);
            Assert.That(opacity.alpha, Is.Zero.Within(0.001f));
            while (ground != null && ground.enabled && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(ground == null || !ground.enabled, Is.True);
            Assert.That(forest.IsPresentingRestoration, Is.True);
            Assert.That(opacity.alpha, Is.Zero.Within(0.001f));
            Assert.That(worldInput.CanSelectForestArea, Is.False);
            yield return new WaitForSecondsRealtime(0.7f);
            Assert.That(opacity.alpha, Is.Zero.Within(0.001f));
            Assert.That(forest.IsPresentingRestoration, Is.True);
            while (opacity.alpha == 0f && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(label.text, Is.EqualTo("탐험 가능"));
            Assert.That(worldInput.CanSelectForestArea, Is.False);
            while (forest.IsPresentingRestoration && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(forest.IsPresentingRestoration, Is.False);
            Assert.That(opacity.alpha, Is.EqualTo(1f));
            Assert.That(worldInput.CanSelectForestArea, Is.True);
            var restored = areaRoot.GetComponentInChildren<RestorationObjects>().transform;
            var prefab = area.Definition.RestorationStages[0].RestoredAppearancePrefab.transform;
            foreach (string path in new[] { "leaf_0", "leaf_1", "tree", "flower_1", "mushroom_1", "grass_1", "grass_2" })
                Assert.That(Vector3.Distance(restored.Find(path).localScale, prefab.Find(path).localScale),
                    Is.LessThan(0.0001f), path);
            Assert.That(restored.Find("stump_0/moss_stump_0").GetComponent<SpriteRenderer>().color.a,
                Is.EqualTo(prefab.Find("stump_0/moss_stump_0").GetComponent<SpriteRenderer>().color.a).Within(0.0001f));
            Assert.That(label.text, Is.EqualTo("탐험 가능"));
            Assert.That(icon.sprite.name, Is.EqualTo("Leaf"));

            var exploration = Object.FindFirstObjectByType<ExplorationManager>();
            exploration.Enter();
            yield return new WaitUntil(() => !SceneFade.IsRunning);
            Assert.That(session.Exploration.IsExploring, Is.True);
            Assert.That(layer.GetComponent<CanvasGroup>().alpha, Is.Zero);
            session.Exploration.RequestLeave();
            exploration.ConfirmReturn();
            yield return new WaitUntil(() => !SceneFade.IsRunning);
            Assert.That(layer.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
            Assert.That(icon.sprite.name, Is.EqualTo("Clock"));
            Assert.That(label.text, Does.StartWith("재탐험 "));
            session.Exploration.Tick(area.Definition.ExplorationCooldownSeconds);
            Assert.That(label.text, Is.EqualTo("탐험 가능"));
        }

        [UnityTest]
        public IEnumerator DisablingWorldInputClearsAreaWithoutNotifyingUi()
        {
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;
            var session = Object.FindFirstObjectByType<GameManager>();
            var input = Object.FindFirstObjectByType<WorldInteractionController>();
            var area = session.ForestAreas[session.Exploration.FirstArea.Id];
            input.SelectAreaFromPanel(area);
            Assert.That(input.SelectedArea, Is.SameAs(area));

            int changes = 0;
            input.AreaSelectionChanged += () => changes++;
            input.enabled = false;
            Assert.That(input.SelectedArea, Is.Null);
            Assert.That(changes, Is.Zero);

            input.enabled = true;
            input.SelectAreaFromPanel(area);
            Assert.That(changes, Is.EqualTo(1));
            input.SuspendForExploration();
            Assert.That(input.SelectedArea, Is.Null);
            Assert.That(changes, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator ExplorationCameraKeepsTheViewportInsideTheBackground()
        {
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;

            var session = Object.FindFirstObjectByType<GameManager>();
            var manager = Object.FindFirstObjectByType<ExplorationManager>();
            var worldInput = Object.FindFirstObjectByType<WorldInteractionController>();
            var camera = Camera.main;
            camera.aspect = 2f;
            worldInput.SelectAreaFromPanel(session.ForestAreas[session.Exploration.FirstArea.Id]);
            manager.Enter();
            yield return new WaitUntil(() => !SceneFade.IsRunning);
            Assert.That(session.Exploration.IsExploring, Is.True);

            var map = Object.FindFirstObjectByType<ExplorationMap>();
            Assert.That(camera.orthographicSize, Is.LessThanOrEqualTo(map.CameraBounds.extents.y));
            Assert.That(camera.orthographicSize * camera.aspect, Is.LessThanOrEqualTo(map.CameraBounds.extents.x));

            var background = map.transform.Find("Background").GetComponent<SpriteRenderer>();
            var texture = new Texture2D(16, 8);
            var sprite = Sprite.Create(texture, new Rect(0, 0, 16, 8), new Vector2(0.5f, 0.5f), 1f);
            try
            {
                background.sprite = sprite;
                background.transform.localPosition = new Vector3(3, -2, 0);
                Bounds bounds = background.bounds;
                float depth = camera.transform.position.z;

                camera.aspect = 10f;
                camera.transform.position = new Vector3(100, 100, depth);
                yield return null;
                Assert.That(camera.orthographicSize, Is.EqualTo(0.8f).Within(0.0001f));
                Assert.That(camera.transform.position.x, Is.EqualTo(bounds.center.x).Within(0.0001f));
                Assert.That(camera.transform.position.y + camera.orthographicSize, Is.EqualTo(bounds.max.y).Within(0.0001f));

                camera.aspect = 0.75f;
                camera.orthographicSize = 99f;
                camera.transform.position = new Vector3(-100, -100, depth);
                yield return null;
                Assert.That(camera.orthographicSize, Is.EqualTo(4f).Within(0.0001f));
                Assert.That(camera.transform.position.x - camera.orthographicSize * camera.aspect,
                    Is.EqualTo(bounds.min.x).Within(0.0001f));
                Assert.That(camera.transform.position.y, Is.EqualTo(bounds.center.y).Within(0.0001f));
                Assert.That(camera.transform.position.z, Is.EqualTo(depth));
            }
            finally
            {
                camera.ResetAspect();
                session.Exploration.RequestLeave();
                manager.ConfirmReturn();
                Object.Destroy(sprite);
                Object.Destroy(texture);
            }
            yield return new WaitUntil(() => !SceneFade.IsRunning);
        }

        [UnityTest]
        public IEnumerator ExplorationCollectionShowsAndFadesRewardAtTheMushroom()
        {
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;

            var session = Object.FindFirstObjectByType<GameManager>();
            var manager = Object.FindFirstObjectByType<ExplorationManager>();
            var worldInput = Object.FindFirstObjectByType<WorldInteractionController>();
            worldInput.SelectAreaFromPanel(session.ForestAreas[session.Exploration.FirstArea.Id]);
            manager.Enter();
            yield return new WaitUntil(() => !SceneFade.IsRunning);
            var map = Object.FindFirstObjectByType<ExplorationMap>();
            Assert.That(map, Is.Not.Null);

            var target = map.Targets.First();
            var item = map.SpawnedCollectibles.Single(candidate => candidate.Id == target.Id);
            var screenPosition = Camera.main.WorldToScreenPoint(item.Sprite.bounds.center);
            Assert.That(session.Exploration.TryCollect(target.Id), Is.True);
            Assert.That(session.Exploration.TryCollect(target.Id), Is.False);
            var shown = Object.FindObjectsByType<ExplorationRewardFeedback>(FindObjectsSortMode.None);
            Assert.That(shown, Has.Length.EqualTo(1));
            var feedback = shown[0];
            var sign = feedback.transform.GetChild(0).GetComponent<TMP_Text>();
            var icon = feedback.transform.GetChild(1).GetComponent<Image>();
            var label = feedback.transform.GetChild(2).GetComponent<TMP_Text>();
            var group = feedback.GetComponent<CanvasGroup>();
            Assert.That(sign.text, Is.EqualTo("+"));
            Assert.That(label.text, Is.EqualTo(target.Yield.ToString()));
            Assert.That(icon.sprite, Is.EqualTo(target.Mushroom.Icon));
            Assert.That(group.blocksRaycasts, Is.False);
            Assert.That(group.alpha, Is.EqualTo(1f));
            Assert.That(RectTransformUtility.ScreenPointToLocalPointInRectangle(
                (RectTransform)feedback.transform.parent, screenPosition, null, out var start), Is.True);
            Assert.That((Vector2)feedback.transform.localPosition, Is.EqualTo(start));

            float deadline = Time.realtimeSinceStartup + 2f;
            while (feedback != null && group.alpha >= 0.98f && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(feedback, Is.Not.Null);
            Assert.That(group.alpha, Is.LessThan(0.98f));
            Assert.That(feedback.transform.localPosition.y, Is.GreaterThan(start.y));

            while (feedback != null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(feedback == null, Is.True);
        }

        [UnityTest]
        public IEnumerator FacilitiesCanBeBuiltMovedFlippedAndDemolishedThroughTheActionMenu()
        {
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;

            var session = Object.FindFirstObjectByType<GameManager>();
            if (session.Tutorial != null) Assert.Ignore("This test exercises unrestricted facility management.");
            var forest = Object.FindFirstObjectByType<ForestGridView>();
            var input = Object.FindFirstObjectByType<WorldInteractionController>();
            Assert.That(forest.transform.Find("Ground Tiles"), Is.Null);
            var definition = session.BuildableFacilities.Single(data => data.SupportedMushroom == session.StartingMushroom);
            var mushroomId = definition.SupportedMushroom.Id;
            var occupiedCell = forest.Facilities.Single(view => view.State.InstanceId == "starting-oyster-shelf").State.Origin;
            var buildCell = new Vector2Int(-4, -2);
            var moveCell = new Vector2Int(-3, -2);
            int originalCount = forest.Facilities.Count;

            Vector2 ScreenPoint(Vector2Int cell) => Camera.main.WorldToScreenPoint(
                forest.transform.TransformPoint(forest.Grid.CellCenterToWorld(cell)));

            GameObject.Find("Build").GetComponent<Button>().onClick.Invoke();
            var buildPanel = Object.FindFirstObjectByType<FacilityBuildPanel>();
            Assert.That(buildPanel, Is.Not.Null);
            Assert.That(buildPanel.GetComponentsInChildren<PopupListCard>().Length, Is.EqualTo(1));
            Assert.That(buildPanel.transform.Find("Facility Selection Prompt").gameObject.activeInHierarchy, Is.True);
            Assert.That(GameObject.Find("Build Selected Facility"), Is.Null);
            buildPanel.GetComponentInChildren<PopupListCard>().Button.onClick.Invoke();
            var buildOption = GameObject.Find("Build Selected Facility").GetComponent<Button>();
            Assert.That(buildOption.IsInteractable(), Is.False);
            Assert.That(buildOption.image.overrideSprite, Is.Not.EqualTo(buildOption.image.sprite));
            var costCard = buildPanel.GetComponentInChildren<PopupResourceAmount>();
            var costText = costCard.transform.Find("Resource Amount").GetComponent<TMP_Text>();
            Assert.That(costText.text, Is.EqualTo($"<color=#B66B46>0</color> / {definition.ConstructionCost}"));
            var buildWarning = buildPanel.transform.Find("Facility Details/Build Warning").GetComponent<TMP_Text>();
            Assert.That(buildWarning.text, Is.EqualTo("버섯이 부족합니다."));
            Assert.That(buildWarning.color, Is.EqualTo(costCard.InsufficientColor));

            var secondDefinition = session.BuildableFacilities.First(option => option != definition);
            Assert.That(session.Progress.TryDiscover(secondDefinition.SupportedMushroom.Id), Is.True);
            var cards = buildPanel.GetComponentsInChildren<PopupListCard>();
            Assert.That(cards.Length, Is.EqualTo(2));
            cards[1].Button.onClick.Invoke();
            var facilityName = buildPanel.transform.Find("Facility Details/Detail Scroll Area/Detail Content/Facility Header/Facility Text/Facility Name").GetComponent<TMP_Text>();
            Assert.That(facilityName.text, Is.EqualTo(secondDefinition.DisplayName));
            cards[0].Button.onClick.Invoke();
            Assert.That(facilityName.text, Is.EqualTo(definition.DisplayName));

            session.Inventory.TryAdd(mushroomId, ResourceKind.Mushroom, definition.ConstructionCost);
            Assert.That(buildOption.IsInteractable(), Is.True);
            Assert.That(buildOption.image.overrideSprite, Is.EqualTo(buildOption.image.sprite));
            Assert.That(buildWarning.text, Is.Empty);
            Assert.That(costText.text, Is.EqualTo($"{definition.ConstructionCost} / {definition.ConstructionCost}"));
            buildOption.onClick.Invoke();
            Canvas.ForceUpdateCanvases();
            Assert.That(input.IsPlacingFacility, Is.True);
            var groundTiles = forest.transform.Find("Ground Tiles");
            Assert.That(groundTiles, Is.Not.Null);
            Assert.That(groundTiles.gameObject.activeSelf, Is.True);
            Assert.That(groundTiles.childCount, Is.EqualTo(forest.TileCount));
            GameObject.Find("Cancel Placement").GetComponent<Button>().onClick.Invoke();
            Assert.That(input.IsPlacingFacility, Is.False);
            Assert.That(groundTiles.gameObject.activeSelf, Is.False);
            input.BeginConstruction(definition);
            Canvas.ForceUpdateCanvases();
            Assert.That(groundTiles.gameObject.activeSelf, Is.True);
            Assert.That(input.TrySelectAtScreenPosition(ScreenPoint(occupiedCell)), Is.False);
            Assert.That(groundTiles.gameObject.activeSelf, Is.True);
            Assert.That(session.TryBuildFacility(definition, new Vector2Int(7, 7), false, out _), Is.False);
            Assert.That(session.Inventory.State.GetAmounts(mushroomId).Mushrooms, Is.EqualTo(definition.ConstructionCost));
            Assert.That(input.TrySelectAtScreenPosition(ScreenPoint(buildCell)), Is.True);
            Assert.That(input.IsPlacingFacility, Is.False);
            Assert.That(groundTiles.gameObject.activeSelf, Is.False);
            Assert.That(forest.Facilities.Count, Is.EqualTo(originalCount + 1));
            Assert.That(session.Inventory.State.GetAmounts(mushroomId).Mushrooms, Is.Zero);

            var facility = forest.Selection.Selected;
            var view = forest.Facilities.Single(item => item.State == facility);
            Assert.That(facility.Origin, Is.EqualTo(buildCell));
            Assert.That(session.Cultivation.TryInoculate(facility), Is.True);
            session.Cultivation.Tick(facility.Cultivation.SecondsUntilWatering);
            Assert.That(session.Cultivation.TryWater(facility), Is.True);
            double elapsed = facility.Cultivation.ElapsedSeconds;

            AssertVisibleButtonLabel("Move Facility", "이동");
            AssertVisibleButtonLabel("Demolish Facility", "철거");
            Vector3 originalPosition = view.transform.position;
            Vector2 movePointer = Camera.main.WorldToScreenPoint(forest.transform.TransformPoint(
                forest.Grid.GridToWorld((Vector2)moveCell + (Vector2)facility.Footprint * 0.5f)));
            GameObject.Find("Move Facility").GetComponent<Button>().onClick.Invoke();
            var preview = forest.transform.Find("Facility Placement Preview");
            Assert.That(forest.transform.Find("Ground Tiles"), Is.SameAs(groundTiles));
            Assert.That(groundTiles.gameObject.activeSelf, Is.True);
            Assert.That(groundTiles.childCount, Is.EqualTo(forest.TileCount));
            var gridRenderer = groundTiles.GetChild(0).GetComponent<SpriteRenderer>();
            Assert.That(gridRenderer.sprite.name, Is.EqualTo("GroundTile"));
            Assert.That((Color32)gridRenderer.color, Is.EqualTo(new Color32(64, 64, 64, 255)));
            Assert.That(view.gameObject.activeSelf, Is.False);
            Assert.That(preview.gameObject.activeSelf, Is.True);
            Assert.That(preview.position, Is.EqualTo(originalPosition));
            Assert.That(preview.GetComponent<SpriteRenderer>().color.a, Is.LessThan(1f));
            Assert.That(preview.Find("Growth").GetComponent<SpriteRenderer>().sprite,
                Is.SameAs(view.transform.Find("Growth").GetComponent<SpriteRenderer>().sprite));
            AssertVisibleButtonLabel("Flip Placement", "좌우 반전\n[R]");
            AssertVisibleButtonLabel("Cancel Placement", "취소\n[Esc]");
            GameObject.Find("Flip Placement").GetComponent<Button>().onClick.Invoke();
            GameObject.Find("Cancel Placement").GetComponent<Button>().onClick.Invoke();
            Assert.That(facility.Origin, Is.EqualTo(buildCell));
            Assert.That(facility.IsFlipped, Is.False);
            Assert.That(view.gameObject.activeSelf, Is.True);
            Assert.That(view.transform.position, Is.EqualTo(originalPosition));
            Assert.That(preview.gameObject.activeSelf, Is.False);
            Assert.That(groundTiles.gameObject.activeSelf, Is.False);

            GameObject.Find("Move Facility").GetComponent<Button>().onClick.Invoke();
            Assert.That(forest.transform.Find("Ground Tiles"), Is.SameAs(groundTiles));
            Assert.That(groundTiles.gameObject.activeSelf, Is.True);
            GameObject.Find("Flip Placement").GetComponent<Button>().onClick.Invoke();
            Canvas.ForceUpdateCanvases();
            Assert.That(input.TrySelectAtScreenPosition(movePointer), Is.True);
            Assert.That(view.gameObject.activeSelf, Is.True);
            Assert.That(preview.gameObject.activeSelf, Is.False);
            Assert.That(groundTiles.gameObject.activeSelf, Is.False);
            Assert.That(forest.Selection.Selected, Is.SameAs(facility));
            Assert.That(facility.Origin, Is.EqualTo(moveCell));
            Assert.That(facility.Footprint, Is.EqualTo(new Vector2Int(definition.Footprint.y, definition.Footprint.x)));
            Assert.That(view.GetComponent<SpriteRenderer>().flipX, Is.True);
            Assert.That(facility.Cultivation.ElapsedSeconds, Is.EqualTo(elapsed));
            Assert.That(facility.Cultivation.HasBeenWatered, Is.True);
            session.Cultivation.Tick(100);
            Assert.That(session.Cultivation.CanHarvest(facility), Is.True);

            GameObject.Find("Demolish Facility").GetComponent<Button>().onClick.Invoke();
            GameObject.Find("Cancel Confirmation").GetComponent<Button>().onClick.Invoke();
            Assert.That(forest.Selection.Selected, Is.SameAs(facility));
            GameObject.Find("Demolish Facility").GetComponent<Button>().onClick.Invoke();
            GameObject.Find("Confirm Action").GetComponent<Button>().onClick.Invoke();
            Assert.That(forest.Selection.Selected, Is.Null);
            Assert.That(forest.Facilities.Count, Is.EqualTo(originalCount));
            Assert.That(session.Cultivation.CanHarvest(facility), Is.False);
            Assert.That(session.Inventory.State.GetAmounts(mushroomId).Mushrooms, Is.EqualTo(definition.ConstructionCost));
            Assert.That(session.CanPlaceFacility(definition, moveCell, true), Is.True);
        }

        [UnityTest]
        public IEnumerator BuildDetailsWrapCostsAndScrollIndependentlyOfConstructionControls()
        {
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;

            var session = Object.FindFirstObjectByType<GameManager>();
            var definition = session.BuildableFacilities.First(option => option.SupportedMushroom == session.StartingMushroom);
            var second = session.BuildableFacilities.First(option => option != definition);
            Assert.That(session.Progress.TryDiscover(second.SupportedMushroom.Id), Is.True);
            GameObject.Find("Build").GetComponent<Button>().onClick.Invoke();
            var panel = Object.FindFirstObjectByType<FacilityBuildPanel>();
            var cards = panel.GetComponentsInChildren<PopupListCard>();
            cards[0].Button.onClick.Invoke();
            yield return null;

            var details = panel.transform.Find("Facility Details");
            var scroll = details.Find("Detail Scroll Area").GetComponent<ScrollRect>();
            var listScroll = panel.transform.Find("Facility List").GetComponent<ScrollRect>();
            Assert.That(scroll.verticalScrollbar.gameObject.activeSelf, Is.False);
            Assert.That(listScroll.verticalScrollbar.gameObject.activeSelf, Is.False);
            var preview = scroll.content.Find("Facility Header/Preview Area");
            var information = scroll.content.Find("Facility Header/Facility Text");
            var footprint = information.Find("Facility Footprint");
            Assert.That(footprint.GetSiblingIndex(), Is.EqualTo(information.Find("Facility Name").GetSiblingIndex() + 1));
            Assert.That(footprint.GetComponent<TMP_Text>().text,
                Does.EndWith($"{definition.Footprint.x} × {definition.Footprint.y}"));
            Assert.That(information.Find("Description").GetSiblingIndex(), Is.EqualTo(footprint.GetSiblingIndex() + 1));

            var grid = scroll.content.Find("Cost Grid").GetComponent<GridLayoutGroup>();
            var costCard = grid.GetComponentInChildren<PopupResourceAmount>();
            costCard.OnPointerEnter(new PointerEventData(EventSystem.current));
            var tooltip = details.Find("Cost Tooltip");
            Assert.That(tooltip.gameObject.activeSelf, Is.True);
            Assert.That(tooltip.GetComponentInChildren<TMP_Text>().text, Is.EqualTo(definition.SupportedMushroom.DisplayName));
            costCard.OnPointerExit(new PointerEventData(EventSystem.current));
            Assert.That(tooltip.gameObject.activeSelf, Is.False);

            for (int i = 0; i < 3; i++)
                Object.Instantiate(costCard, grid.transform);
            for (int i = 0; i < 6; i++)
                Object.Instantiate(cards[0], listScroll.content);
            var description = scroll.content.Find("Facility Header/Facility Text/Description").GetComponent<TMP_Text>();
            description.text = string.Join(" ", Enumerable.Repeat("긴 시설 설명입니다.", 50));
            var build = details.Find("Build Selected Facility");
            var initialButtonPosition = build.position;
            Canvas.ForceUpdateCanvases();
            yield return null;
            yield return null;

            Assert.That(description.rectTransform.rect.height, Is.GreaterThan(preview.GetComponent<RectTransform>().rect.height));
            Assert.That(grid.transform.GetChild(0).localPosition.y, Is.EqualTo(grid.transform.GetChild(2).localPosition.y));
            Assert.That(grid.transform.GetChild(3).localPosition.y, Is.LessThan(grid.transform.GetChild(0).localPosition.y));
            Assert.That(scroll.verticalScrollbar.gameObject.activeSelf, Is.True);
            Assert.That(listScroll.verticalScrollbar.gameObject.activeSelf, Is.True);
            scroll.verticalNormalizedPosition = 0;
            Assert.That(listScroll.verticalNormalizedPosition, Is.EqualTo(1).Within(0.01f));
            Assert.That(build.position, Is.EqualTo(initialButtonPosition));

            cards[1].Button.onClick.Invoke();
            yield return null;
            Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(1).Within(0.01f));
        }

        private static void AssertVisibleButtonLabel(string buttonName, string expectedText)
        {
            var label = GameObject.Find(buttonName).GetComponentInChildren<TMP_Text>();
            Assert.That(label, Is.Not.Null, buttonName);
            Assert.That(label.isActiveAndEnabled, Is.True, buttonName);
            Assert.That(label.text, Is.EqualTo(expectedText));
            Assert.That(label.font != null && label.font.HasCharacter(expectedText[0], true, true), Is.True, buttonName);
        }

        [UnityTest]
        public IEnumerator SpawnWorkbenchCanBeMovedAndStillOpensProduction()
        {
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;

            var session = Object.FindFirstObjectByType<GameManager>();
            if (session.Tutorial != null) Assert.Ignore("This test exercises unrestricted facility management.");
            var forest = Object.FindFirstObjectByType<ForestGridView>();
            var input = Object.FindFirstObjectByType<WorldInteractionController>();
            var view = forest.Facilities.Single(item => item.State.Definition.Kind == FacilityKind.SpawnWorkbench);
            var workbench = view.State;
            var destination = FindFreeCell(forest, workbench.Definition, workbench);
            forest.Selection.Select(workbench);

            Assert.That(GameObject.Find("Demolish Facility"), Is.Null);
            Assert.That(session.TryDemolishFacility(workbench), Is.False);
            GameObject.Find("Move Facility").GetComponent<Button>().onClick.Invoke();
            Assert.That(input.IsPlacingFacility, Is.True);
            Assert.That(view.gameObject.activeSelf, Is.False);
            Vector2 pointer = Camera.main.WorldToScreenPoint(forest.transform.TransformPoint(
                forest.Grid.GridToWorld((Vector2)destination + (Vector2)workbench.Footprint * 0.5f)));
            Canvas.ForceUpdateCanvases();
            Assert.That(input.TrySelectAtScreenPosition(pointer), Is.True);
            Assert.That(view.gameObject.activeSelf, Is.True);
            Assert.That(workbench.Origin, Is.EqualTo(destination));
            Assert.That(forest.Selection.Selected, Is.SameAs(workbench));

            GameObject.Find("Open Production").GetComponent<Button>().onClick.Invoke();
            Assert.That(Object.FindFirstObjectByType<SpawnProductionPanel>().Content.gameObject.activeInHierarchy, Is.True);
        }

        [UnityTest]
        public IEnumerator CultivationProductionAndExplorationUsePrefabUiWithoutReparenting()
        {
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;
            var session = Object.FindFirstObjectByType<GameManager>();
            var forest = Object.FindFirstObjectByType<ForestGridView>();
            var input = Object.FindFirstObjectByType<WorldInteractionController>();
            var panel = Object.FindFirstObjectByType<SpawnProductionPanel>();
            var shelf = session.Tutorial?.GuidanceTarget
                ?? forest.Facilities.Single(view => view.State.InstanceId == "starting-oyster-shelf").State;
            forest.Selection.Select(shelf);

            GameObject.Find("Inoculate Button").GetComponent<Button>().onClick.Invoke();
            session.Tutorial?.ContinueMessage();
            session.Cultivation.Tick(100);
            Assert.That(shelf.Cultivation.Stage, Is.EqualTo(GrowthStage.Ready));
            ClickFacility(input, forest.Facilities.Single(view => view.State == shelf));
            if (session.Tutorial != null) Assert.That(session.Tutorial.Step, Is.EqualTo(TutorialStep.FirstSpawnProduction));
            forest.Selection.Select(session.Tutorial?.GuidanceTarget
                ?? forest.Facilities.Single(view => view.State.Definition.Kind == FacilityKind.SpawnWorkbench).State);
            Assert.That(panel.Content.gameObject.activeInHierarchy, Is.False);

            var contentParent = panel.Content.parent;
            var open = GameObject.Find("Open Production").GetComponent<Button>();
            open.onClick.Invoke();
            // GameplayPopup focuses its own close button, including nested prefab instances.
            var closeProduction = EventSystem.current.currentSelectedGameObject.GetComponent<Button>();
            Assert.That(closeProduction, Is.Not.Null);
            Assert.That(closeProduction.transform.IsChildOf(panel.Content.parent), Is.True);
            yield return null;
            Assert.That(panel.Content.parent.name, Is.EqualTo("Popup Window"));
            Assert.That(panel.Content.parent, Is.SameAs(contentParent), "Opening production must not reparent its content.");
            Assert.That(panel.Content.gameObject.activeInHierarchy, Is.True);
            Assert.That(open.IsInteractable(), Is.False);

            var backdrop = GameObject.Find("Popup Backdrop").GetComponent<Image>();
            Assert.That(backdrop.raycastTarget, Is.True);
            var bench = forest.Facilities.Single(view => view.State == forest.Selection.Selected);
            Vector2 pointer = Camera.main.WorldToScreenPoint(bench.GetComponent<PolygonCollider2D>().bounds.center);
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = pointer }, hits);
            Assert.That(hits.Any(hit => hit.gameObject == backdrop.gameObject), Is.True);
            Assert.That(input.TrySelectAtScreenPosition(pointer), Is.False);

            closeProduction.onClick.Invoke();
            Assert.That(panel.Content.gameObject.activeInHierarchy, Is.False);
            Assert.That(panel.Content.parent, Is.SameAs(contentParent));
            Assert.That(open.IsInteractable(), Is.True);
            open.onClick.Invoke();
            GameObject.Find("Produce").GetComponent<Button>().onClick.Invoke();
            if (session.Tutorial != null)
                Assert.That(session.Tutorial.Step, Is.EqualTo(TutorialStep.SecondInoculation));
            else
                closeProduction.onClick.Invoke();
            Assert.That(panel.Content.gameObject.activeInHierarchy, Is.False);

            // Exercise watering and the separate exploration confirmation popup with either tutorial setting.
            forest.Selection.Select(shelf);
            GameObject.Find("Inoculate Button").GetComponent<Button>().onClick.Invoke();
            session.Cultivation.Tick(shelf.Cultivation.SecondsUntilWatering);
            ClickFacility(input, forest.Facilities.Single(view => view.State == shelf));
            if (session.Tutorial != null) Assert.That(session.Tutorial.Step, Is.EqualTo(TutorialStep.WateringComplete));
            session.Tutorial?.ContinueMessage();
            session.Cultivation.Tick(100);
            ClickFacility(input, forest.Facilities.Single(view => view.State == shelf));
            if (session.Tutorial != null) Assert.That(session.Tutorial.Step, Is.EqualTo(TutorialStep.AwaitFirstExploration));
            session.Tutorial?.ContinueMessage();

            var exploration = Object.FindFirstObjectByType<ExplorationManager>();
            if (session.Tutorial == null)
            {
                forest.Selection.Select(null);
                var area = session.ForestAreas[session.Exploration.FirstArea.Id];
                var areaPanel = Object.FindFirstObjectByType<ForestAreaPanelLayer>()
                    .GetComponentsInChildren<ForestAreaPanel>()
                    .Single(item => item.transform.Find("Card/Area Name").GetComponent<TMP_Text>().text
                        == area.Definition.DisplayName);
                var areaButton = areaPanel.GetComponentInChildren<Button>();
                Assert.That(areaButton.IsInteractable(), Is.True);
                areaButton.onClick.Invoke();
                Assert.That(input.SelectedArea, Is.SameAs(area));
                Assert.That(exploration.EnterButton.IsInteractable(), Is.True);
            }
            var buttonParent = exploration.EnterButton.transform.parent;
            exploration.EnterButton.onClick.Invoke();
            Assert.That(SceneFade.IsRunning, Is.True);
            Assert.That(session.Exploration.IsExploring, Is.False);
            yield return new WaitUntil(() => !SceneFade.IsRunning);
            Assert.That(session.Exploration.IsExploring, Is.True);
            session.Tutorial?.ContinueMessage();
            exploration.ReturnButton.onClick.Invoke();
            Assert.That(session.Exploration.IsExitConfirmationOpen, Is.True);
            Assert.That(panel.Content.gameObject.activeInHierarchy, Is.False);
            GameObject.Find("Cancel Confirmation").GetComponent<Button>().onClick.Invoke();
            Assert.That(session.Exploration.IsExitConfirmationOpen, Is.False);
            Assert.That(session.Exploration.IsExploring, Is.True);
            exploration.ReturnButton.onClick.Invoke();
            GameObject.Find("Confirm Action").GetComponent<Button>().onClick.Invoke();
            Assert.That(SceneFade.IsRunning, Is.True);
            Assert.That(session.Exploration.IsExploring, Is.True);
            yield return new WaitUntil(() => !SceneFade.IsRunning);
            Assert.That(session.Exploration.IsExploring, Is.False);
            Assert.That(forest.gameObject.activeInHierarchy, Is.True);
            Assert.That(exploration.EnterButton.transform.parent, Is.SameAs(buttonParent));
            Assert.That(exploration.ReturnButton.transform.parent, Is.SameAs(buttonParent));
            Assert.That(panel.Content.parent, Is.SameAs(contentParent));
            yield return null;
            var menu = Object.FindFirstObjectByType<GameplayActionMenu>();
            int uiCount = buttonParent.root.GetComponentsInChildren<RectTransform>(true).Length;
            var popupsBefore = Object.FindObjectsByType<GameplayPopup>(FindObjectsSortMode.None);
            menu.enabled = false;
            menu.enabled = true;
            Assert.That(buttonParent.root.GetComponentsInChildren<RectTransform>(true).Length, Is.EqualTo(uiCount));
            var popupsAfter = Object.FindObjectsByType<GameplayPopup>(FindObjectsSortMode.None);
            CollectionAssert.AreEquivalent(popupsBefore, popupsAfter);
            GameObject.Find("Mushroom Catalogue").GetComponent<Button>().onClick.Invoke();
            Assert.That(GameObject.Find("Popup Backdrop"), Is.Not.Null);
            GameObject.Find("Close Popup").GetComponent<Button>().onClick.Invoke();
        }

        [UnityTest]
        public IEnumerator ProductionTabsShowSelectedRecipeAndLimitBatchesToOwnedMushrooms()
        {
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;
            var session = Object.FindFirstObjectByType<GameManager>();
            if (session.Tutorial != null) Assert.Ignore("This test exercises unrestricted batch selection.");

            var forest = Object.FindFirstObjectByType<ForestGridView>();
            var panel = Object.FindFirstObjectByType<SpawnProductionPanel>();
            var first = session.SpawnProduction.Recipes.Single(recipe => recipe.Mushroom == session.StartingMushroom);
            var second = session.SpawnProduction.Recipes.First(recipe => recipe != first);
            Assert.That(session.Progress.TryDiscover(second.Mushroom.Id), Is.True);
            int owned = session.Inventory.State.GetAmounts(first.Mushroom.Id).Mushrooms;
            if (owned > 0)
                Assert.That(session.Inventory.TrySpend(first.Mushroom.Id, ResourceKind.Mushroom, owned), Is.True);
            int twoBatches = 2 * first.MushroomCost;
            Assert.That(session.Inventory.TryAdd(first.Mushroom.Id, ResourceKind.Mushroom, twoBatches), Is.True);

            forest.Selection.Select(forest.Facilities.Single(view => view.State.Definition.Kind == FacilityKind.SpawnWorkbench).State);
            GameObject.Find("Open Production").GetComponent<Button>().onClick.Invoke();
            yield return null;

            var tabs = panel.Content.Find("Recipe Tabs");
            var body = panel.Content.Find("Recipe Body");
            Assert.That(tabs.childCount, Is.EqualTo(2));
            var tabBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(panel.Content, tabs);
            var bodyBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(panel.Content, body);
            Assert.That(tabBounds.min.y, Is.GreaterThanOrEqualTo(bodyBounds.max.y - 0.01f));
            Assert.That(tabBounds.min.x, Is.EqualTo(bodyBounds.min.x).Within(0.01f));
            var bodyImage = body.GetComponent<Image>();
            var joinedBodySprite = bodyImage.overrideSprite;
            Assert.That(joinedBodySprite, Is.Not.EqualTo(bodyImage.sprite));

            var increase = body.Find("Increase").GetComponent<Button>();
            var decrease = body.Find("Decrease").GetComponent<Button>();
            var produce = body.Find("Produce").GetComponent<Button>();
            var cost = body.Find("Recipe Totals/Mushroom Input/Mushroom Cost").GetComponent<TMP_Text>();
            var output = body.Find("Recipe Totals/Spawn Output Group/Spawn Output").GetComponent<TMP_Text>();
            var quantity = body.Find("Batch Count").GetComponent<TMP_Text>();
            var remaining = body.Find("Owned Mushrooms").GetComponent<TMP_Text>();
            var title = body.Find("Details").GetComponent<TMP_Text>();
            var feedback = body.Find("Feedback").GetComponent<TMP_Text>();
            var feedbackPosition = feedback.rectTransform.anchoredPosition;
            var firstTab = tabs.GetComponentsInChildren<Button>().Single(button => !button.interactable);
            Assert.That(firstTab.image.overrideSprite, Is.Not.EqualTo(firstTab.image.sprite));
            Assert.That(increase.interactable, Is.True);
            increase.onClick.Invoke();
            Assert.That(cost.text, Is.EqualTo(first.Mushroom.Icon == null ? $"버섯 {twoBatches}개" : $"{twoBatches}"));
            int twoBatchOutput = 2 * first.SpawnOutput;
            Assert.That(output.text, Is.EqualTo(first.Mushroom.SpawnIcon == null ? $"종균 {twoBatchOutput}개" : $"{twoBatchOutput}"));
            Assert.That(remaining.text, Is.EqualTo($"보유 버섯: <b>{twoBatches}개</b>"));
            Assert.That(increase.interactable, Is.False);
            increase.onClick.Invoke();
            Assert.That(quantity.text, Is.EqualTo("2회"));

            var secondTab = tabs.GetComponentsInChildren<Button>().Single(button => button.interactable);
            secondTab.onClick.Invoke();
            Assert.That(bodyImage.overrideSprite, Is.SameAs(joinedBodySprite));
            Assert.That(firstTab.image.overrideSprite, Is.EqualTo(firstTab.image.sprite));
            Assert.That(secondTab.image.overrideSprite, Is.Not.EqualTo(secondTab.image.sprite));
            Assert.That(title.text, Is.EqualTo(second.Mushroom.DisplayName));
            Assert.That(quantity.text, Is.EqualTo("1회"));
            Assert.That(remaining.text, Is.EqualTo("보유 버섯: <b>0개</b>"));
            Assert.That(produce.interactable, Is.False);
            Assert.That(increase.interactable, Is.False);

            tabs.GetComponentsInChildren<Button>().Single(button => button.interactable).onClick.Invoke();
            increase.onClick.Invoke();
            decrease.onClick.Invoke();
            Assert.That(cost.text, Is.EqualTo(first.Mushroom.Icon == null ? $"버섯 {first.MushroomCost}개" : $"{first.MushroomCost}"));
            increase.onClick.Invoke();
            produce.onClick.Invoke();
            Assert.That(remaining.text, Is.EqualTo("보유 버섯: <b>0개</b>"));
            Assert.That(quantity.text, Is.EqualTo("1회"));
            Assert.That(produce.interactable, Is.False);
            Assert.That(feedback.text, Does.Contain("제작 완료"));
            var successColor = feedback.color;
            yield return new WaitForSecondsRealtime(3f);
            Assert.That(feedback.text, Is.EqualTo("버섯이 부족합니다."));
            Assert.That(feedback.color, Is.Not.EqualTo(successColor));
            Assert.That(feedback.rectTransform.anchoredPosition, Is.EqualTo(feedbackPosition));
        }

        [UnityTest]
        public IEnumerator ForestHasExpectedLayoutAndBothFacilitiesCanBeSelected()
        {
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;
            var forest = Object.FindFirstObjectByType<ForestGridView>();
            var input = Object.FindFirstObjectByType<WorldInteractionController>();
            var panel = Object.FindFirstObjectByType<FacilityPanel>();
            var camera = Camera.main;
            Assert.That(forest.Grid.Size, Is.EqualTo(16));
            Assert.That(forest.TileCount, Is.EqualTo(256));
            Assert.That(forest.Facilities.Count, Is.EqualTo(2));
            forest.Initialize();
            Assert.That(forest.Facilities.Count, Is.EqualTo(2));
            Assert.That(forest.TileCount, Is.EqualTo(256));
            var buttonLabel = panel.InoculateButtonTransform.GetComponentInChildren<TMP_Text>(true);
            Assert.That(buttonLabel.font != null && buttonLabel.font.HasCharacter('M', true, true), Is.True);
            Physics2D.SyncTransforms();
            foreach (var view in forest.Facilities)
            {
                Assert.That(forest.Grid.ContainsFootprint(view.State.Origin, view.State.Definition.Footprint), Is.True);
                Vector3 centre = view.GetComponent<PolygonCollider2D>().bounds.center;
                Vector3 viewport = camera.WorldToViewportPoint(centre);
                Assert.That(viewport.x, Is.InRange(0f, 1f));
                Assert.That(viewport.y, Is.InRange(0f, 1f));
                Assert.That(input.TrySelectAtScreenPosition(camera.WorldToScreenPoint(centre)), Is.True);
                Assert.That(forest.Selection.Selected, Is.SameAs(view.State));
                StringAssert.Contains(view.State.Definition.DisplayName, panel.Status);
                Assert.That(view.GetComponent<LineRenderer>().enabled, Is.True);
            }
            var empty = forest.Grid.CellCenterToWorld(new Vector2Int(-8, -8));
            Assert.That(input.TrySelectAtScreenPosition(camera.WorldToScreenPoint(empty)), Is.True);
            Assert.That(forest.Selection.Selected, Is.Null);
            StringAssert.Contains("시설 선택", panel.Status);
        }

        [UnityTest]
        public IEnumerator ForestCameraCanPanToTheBackgroundEdgesWithoutShowingOutside()
        {
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;
            var camera = Camera.main;
            var forestCamera = camera.GetComponent<ForestCamera>();
            var forest = Object.FindFirstObjectByType<ForestGridView>();
            var background = forest.transform.Find("Center Background").GetComponent<SpriteRenderer>().bounds;
            camera.aspect = 16f / 9f;
            forestCamera.ShowWholeMap();
            // The map centre may be too close to an edge to keep the viewport on the background.
            Vector3 centre = forest.MapBounds.center;
            float halfHeight = camera.orthographicSize;
            float halfWidth = halfHeight * camera.aspect;
            Assert.That(camera.transform.position.x, Is.EqualTo(Mathf.Clamp(centre.x,
                background.min.x + halfWidth, background.max.x - halfWidth)).Within(0.001f));
            Assert.That(camera.transform.position.y, Is.EqualTo(Mathf.Clamp(centre.y,
                background.min.y + halfHeight, background.max.y - halfHeight)).Within(0.001f));

            var drag = new Vector2(100000f, 100000f);
            forestCamera.Pan(Vector2.zero, drag);
            Vector3 lowerLeft = camera.ViewportToWorldPoint(Vector3.zero);
            Assert.That(lowerLeft.x, Is.EqualTo(background.min.x).Within(0.001f));
            Assert.That(lowerLeft.y, Is.EqualTo(background.min.y).Within(0.001f));

            forestCamera.Zoom(camera.pixelRect.center, 100f);
            forestCamera.Pan(drag, Vector2.zero);
            Vector3 upperRight = camera.ViewportToWorldPoint(new Vector3(1f, 1f, 0f));
            Assert.That(upperRight.x, Is.EqualTo(background.max.x).Within(0.001f));
            Assert.That(upperRight.y, Is.EqualTo(background.max.y).Within(0.001f));

            forestCamera.Zoom(camera.pixelRect.center, -100f);
            upperRight = camera.ViewportToWorldPoint(new Vector3(1f, 1f, 0f));
            Assert.That(upperRight.x, Is.EqualTo(background.max.x).Within(0.001f));
            Assert.That(upperRight.y, Is.EqualTo(background.max.y).Within(0.001f));

            camera.aspect = 9f / 16f;
            yield return null;
            lowerLeft = camera.ViewportToWorldPoint(Vector3.zero);
            upperRight = camera.ViewportToWorldPoint(new Vector3(1f, 1f, 0f));
            Assert.That(lowerLeft.x, Is.GreaterThanOrEqualTo(background.min.x - 0.001f));
            Assert.That(lowerLeft.y, Is.GreaterThanOrEqualTo(background.min.y - 0.001f));
            Assert.That(upperRight.x, Is.LessThanOrEqualTo(background.max.x + 0.001f));
            Assert.That(upperRight.y, Is.LessThanOrEqualTo(background.max.y + 0.001f));
        }

        [UnityTest]
        public IEnumerator TutorialSelectsTheHighlightedShelfThroughAGapInItsCollider()
        {
            GameManager.TutorialEnabledOverride = true;
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;

            var session = Object.FindFirstObjectByType<GameManager>();
            var forest = Object.FindFirstObjectByType<ForestGridView>();
            var input = Object.FindFirstObjectByType<WorldInteractionController>();
            var panel = Object.FindFirstObjectByType<FacilityPanel>();
            var shelf = forest.Facilities.Single(view => view.State == session.Tutorial.GuidanceTarget);
            var spriteBounds = shelf.GetComponent<SpriteRenderer>().bounds;
            Vector2 localMin = shelf.transform.InverseTransformPoint(spriteBounds.min);
            Vector2 localSize = shelf.transform.InverseTransformVector(spriteBounds.size);
            Vector2 leftEdge = localMin + new Vector2(localSize.x * 0.25f, 0);
            var collider = shelf.GetComponent<PolygonCollider2D>();
            collider.pathCount = 1;
            collider.SetPath(0, new[] { localMin, localMin + Vector2.up * localSize.y,
                leftEdge + Vector2.up * localSize.y, leftEdge });
            Physics2D.SyncTransforms();
            Canvas.ForceUpdateCanvases();

            var workbench = forest.Facilities.Single(view => view.State.Definition.Kind == FacilityKind.SpawnWorkbench);
            Assert.That(input.TrySelectAtScreenPosition(Camera.main.WorldToScreenPoint(workbench.transform.position)), Is.False);
            Assert.That(collider.OverlapPoint(spriteBounds.center), Is.False);
            Assert.That(input.TrySelectAtScreenPosition(Camera.main.WorldToScreenPoint(spriteBounds.center)), Is.True);
            Assert.That(forest.Selection.Selected, Is.SameAs(shelf.State));
            var inoculate = panel.InoculateButtonTransform.GetComponent<Button>();
            Assert.That(inoculate.IsInteractable(), Is.True);
            inoculate.onClick.Invoke();
            Assert.That(session.Tutorial.Step, Is.EqualTo(TutorialStep.FirstHarvest));

            Assert.That(GameObject.Find("Settings Button"), Is.Not.Null);
            session.Tutorial.ContinueMessage();
            session.Cultivation.Tick(session.StartingMushroom.GrowthDurationSeconds);
            Canvas.ForceUpdateCanvases();
            Assert.That(input.TrySelectAtScreenPosition(Camera.main.WorldToScreenPoint(spriteBounds.center)), Is.True);
            Assert.That(session.Tutorial.Step, Is.EqualTo(TutorialStep.FirstSpawnProduction));
        }

        [UnityTest]
        public IEnumerator UiOverlayBlocksWorldSelectionAtTheSamePointerPosition()
        {
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;
            var forest = Object.FindFirstObjectByType<ForestGridView>();
            var input = Object.FindFirstObjectByType<WorldInteractionController>();
            var shelf = forest.Facilities.Single(v => v.State.InstanceId == "starting-oyster-shelf");
            var bench = forest.Facilities.Single(v => v.State.Definition.Kind == FacilityKind.SpawnWorkbench);
            forest.Selection.Select(shelf.State);
            var inventory = Object.FindFirstObjectByType<InventoryPanel>();
            var rect = (RectTransform)inventory.transform;
            Vector3 pointer = Camera.main.WorldToScreenPoint(bench.GetComponent<PolygonCollider2D>().bounds.center);
            rect.position = pointer + new Vector3(-30, 30, 0);
            Canvas.ForceUpdateCanvases();
            Physics2D.SyncTransforms();
            Assert.That(input.TrySelectAtScreenPosition(pointer), Is.False);
            Assert.That(forest.Selection.Selected, Is.SameAs(shelf.State));
            inventory.gameObject.SetActive(false);
            Assert.That(input.TrySelectAtScreenPosition(pointer), Is.True);
            Assert.That(forest.Selection.Selected, Is.SameAs(bench.State));
        }

        [UnityTest]
        public IEnumerator OverlappingClickRegionsSelectTheFrontmostFacilityWithAnOutlineHit()
        {
            yield return SceneManager.LoadSceneAsync(GameManager.MainScene, LoadSceneMode.Single);
            yield return null;
            var forest = Object.FindFirstObjectByType<ForestGridView>();
            var input = Object.FindFirstObjectByType<WorldInteractionController>();
            var back = forest.Facilities[0];
            var front = forest.Facilities[1];
            front.transform.position = back.transform.position;
            front.GetComponent<SpriteRenderer>().sortingOrder = back.SortingOrder + 10;
            Physics2D.SyncTransforms();
            Vector3 worldPoint = back.GetComponent<PolygonCollider2D>().bounds.center;
            Vector3 pointer = Camera.main.WorldToScreenPoint(worldPoint);
            Assert.That(input.TrySelectAtScreenPosition(pointer), Is.True);
            Assert.That(forest.Selection.Selected, Is.SameAs(front.State));

            // A concave outline can include the click in its bounds while leaving the point uncovered.
            var frontCollider = front.GetComponent<PolygonCollider2D>();
            Vector2 localPoint = front.transform.InverseTransformPoint(worldPoint);
            var outline = new Vector2[]
            {
                new Vector2(-2, -2), new Vector2(-2, 2), new Vector2(2, 2), new Vector2(2, 1),
                new Vector2(-1, 1), new Vector2(-1, -1), new Vector2(2, -1), new Vector2(2, -2)
            };
            frontCollider.pathCount = 1;
            frontCollider.SetPath(0, outline.Select(point => point * 0.25f + localPoint).ToArray());
            Physics2D.SyncTransforms();
            Assert.That(frontCollider.bounds.Contains(worldPoint), Is.True);
            Assert.That(input.TrySelectAtScreenPosition(pointer), Is.True);
            Assert.That(forest.Selection.Selected, Is.SameAs(back.State));
        }
    }
}
