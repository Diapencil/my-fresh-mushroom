using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MyFreshMushroom
{
    public sealed class ExplorationManager : MonoBehaviour
    {
        [SerializeField] private GameManager session;
        [SerializeField] private ForestGridView forest;
        [SerializeField] private WorldInteractionController worldInput;
        [SerializeField] private Camera worldCamera;
        [SerializeField] private ForestCamera forestCamera;
        [SerializeField] private EventSystem eventSystem;
        [SerializeField] private Button enterButton;
        [SerializeField] private Button returnButton;
        [SerializeField] private Canvas rewardCanvas;
        [SerializeField] private ExplorationRewardFeedback rewardFeedbackPrefab;
        [SerializeField, Min(0.1f)] private float minimumZoom = 1.2f;
        [SerializeField, Min(0.1f)] private float maximumZoom = 5.5f;
        [SerializeField, Min(0.01f)] private float zoomSensitivity = 0.2f;

        private readonly List<RaycastResult> uiHits = new List<RaycastResult>();
        private readonly List<ExplorationRewardFeedback> rewardFeedback = new List<ExplorationRewardFeedback>();
        private ExplorationService exploration;
        private ExplorationMap activeMap;
        private Vector3 savedPosition;
        private float savedSize;
        private Color savedBackground;
        private float previousCameraAspect;
        private bool pressed;
        private bool dragged;
        private Vector2 pressPosition;
        private Vector2 previousPosition;
        private string lastReward;

        public Button EnterButton => enterButton;
        public Button ReturnButton => returnButton;
        public string Status { get; private set; } = "";
        internal bool IsTutorialExplorationPending => session.Tutorial?.Step is TutorialStep.AwaitFirstExploration
            or TutorialStep.FirstExploration or TutorialStep.FindFirstMushroom;

        public ForestAreaState EntryArea
        {
            get
            {
                if (worldInput.SelectedArea != null) return worldInput.SelectedArea;
                var firstArea = session.Exploration.FirstArea;
                return firstArea != null && IsTutorialExplorationPending
                    && session.ForestAreas.TryGetValue(firstArea.Id, out var area) ? area : null;
            }
        }

        internal bool HasEntryMap(ForestAreaState area) => GetTutorialMap(area) != null
            || area?.Definition.HasExplorationMaps == true;

        private ExplorationMap GetTutorialMap(ForestAreaState area) => area != null && IsTutorialExplorationPending
            && area.Definition == session.Exploration.FirstArea ? area.Definition.TutorialExplorationMap : null;

#if UNITY_EDITOR
        private const string ResetCooldownsMenu = "Tools/My Fresh Mushroom/Reset Exploration Cooldowns";

        [UnityEditor.MenuItem(ResetCooldownsMenu, true)]
        private static bool CanResetCooldowns()
        {
            return Application.isPlaying && FindFirstObjectByType<ExplorationManager>()?.exploration != null;
        }

        [UnityEditor.MenuItem(ResetCooldownsMenu)]
        private static void ResetCooldowns()
        {
            if (!Application.isPlaying) return;
            FindFirstObjectByType<ExplorationManager>()?.exploration?.ResetCooldownsForEditor();
        }
#endif

        private void OnEnable()
        {
            if (session == null || forest == null || worldInput == null
                || worldCamera == null || forestCamera == null || eventSystem == null || enterButton == null
                || returnButton == null)
            {
                Debug.LogError("ExplorationManager requires its session, camera and UI references.", this);
                return;
            }
            if (!session.Initialize()) return;
            exploration = session.Exploration;
            var returnLabel = returnButton.GetComponentInChildren<TMP_Text>(true);
            if (returnLabel != null) returnLabel.text = "돌아가기";
            enterButton.AddClickListener(Enter);
            returnButton.AddClickListener(Return);
            exploration.Changed += Refresh;
            exploration.TargetCollected += OnTargetCollected;
            if (session.Tutorial != null) session.Tutorial.Changed += Refresh;
            Refresh();
        }

        private void Start()
        {
            if (session == null || session.PendingJourney == null) return;
            var journey = session.PendingJourney;
            var area = session.ForestAreas[journey.areaId];
            bool resumed = exploration != null && OpenMap(area, area.Definition.FindExplorationMap(journey.mapId), journey);
            session.FinishJourneyRestore(resumed);
        }

        public void Enter()
        {
            if (SceneFade.IsRunning || exploration == null || activeMap != null || forest.IsPresentingRestoration) return;
            var area = EntryArea;
            if (!exploration.CanEnter(area)) return;
            var mapPrefab = GetTutorialMap(area);
            if (mapPrefab == null && !exploration.TryChooseExplorationMap(area, out mapPrefab))
            {
                Debug.LogError($"No usable exploration map prefab for {area.Definition.Id}.", this);
                return;
            }

            SceneFade.ChangeExplorationMap(() =>
            {
                if (this != null && isActiveAndEnabled) OpenMap(area, mapPrefab, null);
            });
        }

        private bool OpenMap(ForestAreaState area, ExplorationMap mapPrefab, JourneySaveData journey)
        {
            if (mapPrefab == null) return false;
            activeMap = Instantiate(mapPrefab, forest.transform.position, Quaternion.identity, transform);
            if (!activeMap.Prepare(journey))
            {
                Debug.LogError($"Invalid exploration map configuration: {mapPrefab.name}.", mapPrefab);
                RemoveMap();
                return false;
            }
            lastReward = null;
            bool entered = journey == null ? exploration.TryEnter(area, activeMap.Targets, mapPrefab.SaveId)
                : exploration.TryResume(area, activeMap.Targets, journey);
            if (!entered)
            {
                Debug.LogError($"Exploration map contains invalid or unregistered mushroom targets: {mapPrefab.name}.", mapPrefab);
                RemoveMap();
                return false;
            }

            savedPosition = worldCamera.transform.position;
            savedSize = worldCamera.orthographicSize;
            savedBackground = worldCamera.backgroundColor;
            forest.Selection.Select(null);
            forestCamera.enabled = false;
            worldInput.SuspendForExploration();
            forest.gameObject.SetActive(false);
            var centre = activeMap.CameraBounds.center;
            worldCamera.transform.position = new Vector3(centre.x, centre.y, savedPosition.z);
            previousCameraAspect = worldCamera.aspect;
            worldCamera.orthographicSize = MaximumCameraSize();
            worldCamera.backgroundColor = new Color(0.07f, 0.13f, 0.10f);
            pressed = dragged = false;
            Refresh();
            return true;
        }

        private void Return()
        {
            exploration?.RequestLeave();
        }

        internal void ConfirmReturn()
        {
            if (exploration?.IsExitConfirmationOpen != true) return;
            SceneFade.ChangeExplorationMap(() =>
            {
                if (this != null && isActiveAndEnabled && exploration.TryConfirmLeave()) ExitExploration();
            });
        }

        private void ExitExploration()
        {
            RemoveMap();
            forest.gameObject.SetActive(true);
            worldCamera.transform.position = savedPosition;
            worldCamera.orthographicSize = savedSize;
            worldCamera.backgroundColor = savedBackground;
            forestCamera.enabled = true;
            worldInput.enabled = true;
            pressed = dragged = false;
            exploration.Leave();
        }

        private void RemoveMap()
        {
            ClearRewardFeedback();
            if (activeMap == null) return;
            activeMap.gameObject.SetActive(false);
            Destroy(activeMap.gameObject);
            activeMap = null;
        }

        private void Refresh()
        {
            returnButton.interactable = !session.IsGameplayPaused && !exploration.IsExitConfirmationOpen;
            var area = exploration.ActiveArea;
            if (area == null || activeMap == null) return;
            foreach (var item in activeMap.SpawnedCollectibles)
                item.SetVisible(!exploration.IsTargetCollected(item.Id));
            const string controls = "드래그: 화면 이동 / 휠: 확대·축소";
            Status = $"{area.Definition.DisplayName}\n{controls}\n"
                + $"채집 {exploration.CollectedCount}/{exploration.TargetCount}"
                + (lastReward == null ? "\n보이는 버섯을 누르면 바로 획득합니다." : $"\n{lastReward}");
        }

        private void OnTargetCollected(ExplorationTarget target, int quantity)
        {
            lastReward = $"{target.Mushroom.DisplayName} {quantity}개 획득";
            if (activeMap == null || rewardCanvas == null || rewardFeedbackPrefab == null) return;

            foreach (var item in activeMap.SpawnedCollectibles)
            {
                if (item.Id != target.Id) continue;
                rewardFeedback.RemoveAll(feedback => feedback == null);
                var feedback = Instantiate(rewardFeedbackPrefab, rewardCanvas.transform);
                feedback.transform.SetAsFirstSibling();
                feedback.Play(rewardCanvas, worldCamera, item.Sprite.bounds.center, quantity,
                    target.Mushroom.Icon != null ? target.Mushroom.Icon : item.Sprite.sprite);
                rewardFeedback.Add(feedback);
                return;
            }
        }

        private void ClearRewardFeedback()
        {
            foreach (var feedback in rewardFeedback)
            {
                if (feedback == null) continue;
                feedback.gameObject.SetActive(false);
                Destroy(feedback.gameObject);
            }
            rewardFeedback.Clear();
        }

        private bool IsOverUi(Vector2 position)
        {
            uiHits.Clear();
            eventSystem.RaycastAll(new PointerEventData(eventSystem) { position = position }, uiHits);
            return uiHits.Count > 0;
        }

        private Vector3 ScreenToWorld(Vector2 point) => worldCamera.ScreenToWorldPoint(
            new Vector3(point.x, point.y, -worldCamera.transform.position.z));

        private void Update()
        {
            if (activeMap == null || !exploration.IsExploring) return;
            float aspect = worldCamera.aspect;
            if (aspect != previousCameraAspect)
            {
                previousCameraAspect = aspect;
                worldCamera.orthographicSize = Mathf.Min(worldCamera.orthographicSize, MaximumCameraSize());
                ClampCamera();
            }
            if (Mouse.current == null) return;
            if (SceneFade.IsRunning || session.IsSettingsOpen || session.IsGameplayPaused || exploration.IsExitConfirmationOpen)
            {
                pressed = dragged = false;
                return;
            }
            var mouse = Mouse.current;
            Vector2 point = mouse.position.ReadValue();
            bool overUi = IsOverUi(point);
            float scroll = mouse.scroll.ReadValue().y;
            if (!overUi && scroll != 0)
            {
                Vector3 before = ScreenToWorld(point);
                // Input System's default uniform scroll range uses one unit per wheel notch.
                float maximumSize = MaximumCameraSize();
                worldCamera.orthographicSize = Mathf.Clamp(worldCamera.orthographicSize * Mathf.Exp(-scroll * zoomSensitivity),
                    Mathf.Min(minimumZoom, maximumSize), maximumSize);
                worldCamera.transform.position += before - ScreenToWorld(point);
                ClampCamera();
            }
            if (mouse.leftButton.wasPressedThisFrame && !overUi)
            {
                pressed = true;
                dragged = false;
                pressPosition = previousPosition = point;
            }
            if (pressed && mouse.leftButton.isPressed)
            {
                if ((point - pressPosition).sqrMagnitude > 25) dragged = true;
                if (dragged)
                {
                    worldCamera.transform.position += ScreenToWorld(previousPosition) - ScreenToWorld(point);
                    ClampCamera();
                }
                previousPosition = point;
            }
            ExplorationMap.Collectible hovered = null;
            if (!overUi)
            {
                Vector3 worldPoint = ScreenToWorld(point);
                foreach (var item in activeMap.SpawnedCollectibles)
                {
                    var sprite = item.Sprite;
                    if (!sprite.enabled || !sprite.gameObject.activeInHierarchy || exploration.IsTargetCollected(item.Id)) continue;
                    Bounds bounds = sprite.bounds;
                    bounds.size = Vector3.Max(bounds.size, new Vector3(0.7f, 0.6f, 0.1f));
                    worldPoint.z = bounds.center.z;
                    if (!bounds.Contains(worldPoint)) continue;
                    if (hovered == null || SortingLayer.GetLayerValueFromID(sprite.sortingLayerID)
                        > SortingLayer.GetLayerValueFromID(hovered.Sprite.sortingLayerID)
                        || sprite.sortingLayerID == hovered.Sprite.sortingLayerID
                        && sprite.sortingOrder > hovered.Sprite.sortingOrder) hovered = item;
                }
            }
            if (mouse.leftButton.wasReleasedThisFrame)
            {
                if ((point - pressPosition).sqrMagnitude > 25) dragged = true;
                if (pressed && !dragged && hovered != null) exploration.TryCollect(hovered.Id);
                pressed = dragged = false;
            }
        }

        private void ClampCamera()
        {
            Vector3 position = worldCamera.transform.position;
            Bounds bounds = activeMap.CameraBounds;
            float halfHeight = worldCamera.orthographicSize;
            float halfWidth = halfHeight * worldCamera.aspect;
            float horizontalTravel = Mathf.Max(0f, bounds.extents.x - halfWidth);
            float verticalTravel = Mathf.Max(0f, bounds.extents.y - halfHeight);
            position.x = Mathf.Clamp(position.x, bounds.center.x - horizontalTravel, bounds.center.x + horizontalTravel);
            position.y = Mathf.Clamp(position.y, bounds.center.y - verticalTravel, bounds.center.y + verticalTravel);
            worldCamera.transform.position = position;
        }

        private float MaximumCameraSize()
        {
            var extents = activeMap.CameraBounds.extents;
            float backgroundLimit = Mathf.Min(extents.y, extents.x / worldCamera.aspect);
            return Mathf.Min(maximumZoom, backgroundLimit);
        }

        private void OnDisable()
        {
            if (enterButton != null) enterButton.RemoveClickListener(Enter);
            if (returnButton != null) returnButton.RemoveClickListener(Return);
            if (exploration != null) exploration.Changed -= Refresh;
            if (exploration != null) exploration.TargetCollected -= OnTargetCollected;
            if (session != null && session.Tutorial != null) session.Tutorial.Changed -= Refresh;
            ClearRewardFeedback();
        }
    }
}
