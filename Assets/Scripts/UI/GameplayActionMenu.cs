using DG.Tweening;
using System.Text;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MyFreshMushroom
{
    public sealed class GameplayActionMenu : MonoBehaviour
    {
        [SerializeField] private WorldInteractionController worldInput;
        [SerializeField] private GameManager session;
        [SerializeField] private ExplorationManager exploration;
        [SerializeField] private ForestGridView forest;
        [SerializeField] private FacilityPanel facilityPanel;
        [SerializeField] private SpawnProductionPanel productionPanel;
        [SerializeField] private bool showCooldownAsMinutesAndSeconds;

        private enum PopupPage { None, Facility, Area, Restoration, Catalogue, Production, Exploration, ExitExploration, Build, Demolish }

        [SerializeField] private RectTransform row;
        [SerializeField] private CanvasGroup actions;
        [SerializeField, Min(0.01f)] private float actionRiseSeconds = 0.22f;
        private Tween actionRise;
        private float restingY;
        private FacilityState displayedFacility;
        private ForestAreaState displayedArea;
        private int visibleButtons;
        private bool transitionPending;
        [SerializeField] private GameplayPopup popup;
        [SerializeField] private GameplayPopup productionPopup;
        [SerializeField] private FacilityBuildPanel buildPanelPrefab;
        private FacilityBuildPanel buildPanel;
        private bool bound;
        private PopupPage page;
        private FacilityState selectedFacility;
        [SerializeField] private Button build;
        [SerializeField] private Button catalogue;
        [SerializeField] private Button production;
        [SerializeField] private Button restore;
        [SerializeField] private Button information;
        [SerializeField] private Button moveFacility;
        [SerializeField] private Button demolishFacility;
        [SerializeField] private Button flipPlacement;
        [SerializeField] private Button cancelPlacement;
        private int restorationStage;
        private bool hintRevealed;

        public RectTransform ProductionTarget => production == null ? null
            : page == PopupPage.Production ? productionPopup.Window : (RectTransform)production.transform;

        private void OnEnable()
        {
            if (worldInput == null || session == null || exploration == null
                || forest == null || facilityPanel == null || productionPanel == null
                || row == null || actions == null || popup == null || productionPopup == null || buildPanelPrefab == null
                || build == null || catalogue == null || production == null
                || restore == null || information == null || moveFacility == null || demolishFacility == null
                || flipPlacement == null || cancelPlacement == null)
            {
                Debug.LogError("GameplayActionMenu requires its prefab UI, selection and gameplay panel references.", this);
                return;
            }
            if (!session.Initialize()) return;
            if (!popup.Initialize(ClosePopupFromButton, ConfirmRestoration)
                || !productionPopup.Initialize(ClosePopupFromButton, null)) return;
            if (buildPanel == null)
            {
                buildPanel = Instantiate(buildPanelPrefab, popup.Window);
                buildPanel.Initialize(session, BeginBuild);
            }
            build.AddClickListener(OpenBuild);
            moveFacility.AddClickListener(BeginMove);
            demolishFacility.AddClickListener(OpenDemolition);
            flipPlacement.AddClickListener(worldInput.FlipPlacement);
            cancelPlacement.AddClickListener(worldInput.CancelPlacement);
            catalogue.AddClickListener(OpenCatalogue);
            production.AddClickListener(OpenProduction);
            restore.AddClickListener(OpenRestoration);
            information.AddClickListener(OpenInformation);
            bound = true;
            restingY = row.anchoredPosition.y;
            row.gameObject.SetActive(true);
            forest.Selection.Changed += OnFacilityChanged;
            forest.RestorationPresentationChanged += RefreshActions;
            worldInput.AreaSelectionChanged += OnContextChanged;
            worldInput.PlacementChanged += RefreshActions;
            session.Exploration.Changed += OnContextChanged;
            session.Exploration.CooldownChanged += OnCooldownChanged;
            session.Progress.DiscoveryChanged += RefreshPopup;
            session.Inventory.Changed += RefreshPopup;
            facilityPanel.StatusChanged += RefreshFacilityPopup;
            if (session.Tutorial != null) session.Tutorial.Changed += OnTutorialChanged;
            OnFacilityChanged(forest.Selection.Selected);
        }

        private void OnDisable()
        {
            if (!bound) return;
            bound = false;
            Canvas.preWillRenderCanvases -= UpdateActionTransition;
            transitionPending = false;
            actionRise?.Kill();
            if (row != null) row.anchoredPosition = new Vector2(row.anchoredPosition.x, restingY);
            displayedFacility = null;
            displayedArea = null;
            visibleButtons = 0;
            build.RemoveClickListener(OpenBuild);
            moveFacility.RemoveClickListener(BeginMove);
            demolishFacility.RemoveClickListener(OpenDemolition);
            flipPlacement.RemoveClickListener(worldInput.FlipPlacement);
            cancelPlacement.RemoveClickListener(worldInput.CancelPlacement);
            catalogue.RemoveClickListener(OpenCatalogue);
            production.RemoveClickListener(OpenProduction);
            restore.RemoveClickListener(OpenRestoration);
            information.RemoveClickListener(OpenInformation);
            forest.Selection.Changed -= OnFacilityChanged;
            forest.RestorationPresentationChanged -= RefreshActions;
            worldInput.AreaSelectionChanged -= OnContextChanged;
            worldInput.PlacementChanged -= RefreshActions;
            worldInput.CancelPlacement();
            facilityPanel.SetActionsVisible(true);
            session.Exploration.Changed -= OnContextChanged;
            session.Exploration.CooldownChanged -= OnCooldownChanged;
            session.Progress.DiscoveryChanged -= RefreshPopup;
            session.Inventory.Changed -= RefreshPopup;
            facilityPanel.StatusChanged -= RefreshFacilityPopup;
            if (session.Tutorial != null) session.Tutorial.Changed -= OnTutorialChanged;
            if (selectedFacility != null) selectedFacility.Cultivation.Changed -= RefreshActions;
            selectedFacility = null;
            ClosePopup();
            if (row != null) row.gameObject.SetActive(false);
        }

        private void OpenCatalogue() => OpenText(PopupPage.Catalogue, "버섯 도감");

        private void OnFacilityChanged(FacilityState facility)
        {
            if (selectedFacility != null) selectedFacility.Cultivation.Changed -= RefreshActions;
            selectedFacility = facility;
            if (selectedFacility != null) selectedFacility.Cultivation.Changed += RefreshActions;
            OnContextChanged();
        }

        private void OnContextChanged()
        {
            ClosePopup();
            if (session.Exploration.IsExitConfirmationOpen)
            {
                page = PopupPage.ExitExploration;
                hintRevealed = false;
                popup.ShowExitConfirmation(session.Exploration.RemainingCount > 0, exploration.ConfirmReturn, ShowHint);
                RefreshPopup();
            }
            RefreshActions();
        }

        private void OnTutorialChanged()
        {
            var tutorial = session.Tutorial;
            if (page == PopupPage.Production && tutorial.IsMessageOpen
                && tutorial.Step != TutorialStep.FirstSpawnProduction) ClosePopup();
            if (tutorial.Step == TutorialStep.AwaitFirstExploration && tutorial.IsMessageOpen)
                forest.Selection.Select(null);
            RefreshActions();
            if (page == PopupPage.Restoration) RefreshPopup();
            if (page == PopupPage.Build) buildPanel.Refresh();
        }

        private void OnCooldownChanged()
        {
            RefreshActions();
            if (page == PopupPage.Area) RefreshPopup();
        }

        private string FormatCooldown(double remaining)
        {
            double seconds = System.Math.Ceiling(remaining);
            return showCooldownAsMinutesAndSeconds
                ? $"{System.Math.Floor(seconds / 60):0}:{seconds % 60:00}" : $"{seconds:0}초";
        }

        private void RefreshActions()
        {
            actions.interactable = page == PopupPage.None && !forest.IsPresentingRestoration;
            if (forest.IsPresentingRestoration) return;
            bool placing = worldInput.IsPlacingFacility;
            facilityPanel.SetActionsVisible(!placing);
            flipPlacement.gameObject.SetActive(placing);
            cancelPlacement.gameObject.SetActive(placing);
            bool exploring = session.Exploration.IsExploring;
            var area = worldInput.SelectedArea;
            bool facilitySelected = !placing && !exploring && selectedFacility != null;
            bool areaSelected = !placing && !exploring && !facilitySelected && area != null;
            bool defaultMenu = !placing && !exploring && !facilitySelected && !areaSelected;
            bool firstExploration = defaultMenu && exploration.IsTutorialExplorationPending;

            build.gameObject.SetActive(defaultMenu);
            build.interactable = session.CanManageFacilities;
            moveFacility.gameObject.SetActive(facilitySelected && session.CanMoveFacility(selectedFacility));
            demolishFacility.gameObject.SetActive(facilitySelected && session.CanDemolishFacility(selectedFacility));
            catalogue.gameObject.SetActive(defaultMenu);
            production.gameObject.SetActive(facilitySelected && selectedFacility.Definition.Kind == FacilityKind.SpawnWorkbench);
            restore.gameObject.SetActive(areaSelected
                && area.CompletedRestorationStages < area.Definition.RestorationStages.Count);
            exploration.EnterButton.gameObject.SetActive(firstExploration || areaSelected && area.IsExplorationUnlocked);
            var entryArea = exploration.EntryArea;
            exploration.EnterButton.interactable = session.Exploration.CanEnter(entryArea)
                && exploration.HasEntryMap(entryArea);
            var enterLabel = exploration.EnterButton.GetComponentInChildren<TMP_Text>(true);
            if (enterLabel != null)
                enterLabel.text = "탐험가기";
            exploration.ReturnButton.gameObject.SetActive(exploring);
            information.gameObject.SetActive(facilitySelected || areaSelected || exploring);
            RequestActionTransition();
        }

        private void RequestActionTransition()
        {
            // FacilityPanel and this menu can update different buttons during the same selection.
            if (!bound || transitionPending) return;
            transitionPending = true;
            Canvas.preWillRenderCanvases += UpdateActionTransition;
        }

        private void UpdateActionTransition()
        {
            Canvas.preWillRenderCanvases -= UpdateActionTransition;
            transitionPending = false;
            int buttons = 0;
            for (int i = 0; i < row.childCount; i++)
                if (row.GetChild(i).gameObject.activeSelf) buttons |= 1 << i;

            if (buttons == visibleButtons && ReferenceEquals(displayedFacility, selectedFacility)
                && ReferenceEquals(displayedArea, worldInput.SelectedArea)) return;

            visibleButtons = buttons;
            displayedFacility = selectedFacility;
            displayedArea = worldInput.SelectedArea;
            actionRise?.Kill();
            LayoutRebuilder.ForceRebuildLayoutImmediate(row);
            row.anchoredPosition = new Vector2(row.anchoredPosition.x, -row.rect.height);
            actionRise = row.DOAnchorPosY(restingY, actionRiseSeconds)
                .SetEase(Ease.OutBack).SetUpdate(true);
        }

        private void OpenBuild()
        {
            if (!session.CanManageFacilities) return;
            page = PopupPage.Build;
            actions.interactable = false;
            popup.ShowContent("시설 건설", buildPanel.PopupSize, (RectTransform)buildPanel.transform);
            buildPanel.Open();
        }

        private void BeginBuild(FacilityData definition)
        {
            if (page != PopupPage.Build || !session.CanManageFacilities || !session.CanAffordFacility(definition)) return;
            ClosePopup();
            worldInput.BeginConstruction(definition);
        }

        private void BeginMove() => worldInput.BeginFacilityMove(selectedFacility);

        private void OpenDemolition()
        {
            var facility = selectedFacility;
            if (!session.CanDemolishFacility(facility)) return;
            page = PopupPage.Demolish;
            actions.interactable = false;
            popup.ShowConfirmation("시설 철거", "철거 확정", () =>
            {
                if (page == PopupPage.Demolish && session.TryDemolishFacility(facility)) ClosePopup();
            });
            RefreshPopup();
        }

        private void OpenInformation()
        {
            if (session.Exploration.IsExploring) OpenText(PopupPage.Exploration, "탐험 정보");
            else if (selectedFacility != null) OpenText(PopupPage.Facility, "시설 정보");
            else if (worldInput.SelectedArea != null) OpenText(PopupPage.Area, "구역 정보");
        }

        private void OpenText(PopupPage target, string title)
        {
            page = target;
            actions.interactable = false;
            popup.ShowText(title, DescribePage());
        }

        private void OpenProduction()
        {
            if (selectedFacility?.Definition.Kind != FacilityKind.SpawnWorkbench) return;
            page = PopupPage.Production;
            actions.interactable = false;
            productionPopup.ShowContent("종균 배양대", productionPanel.PopupHeight);
        }

        private void OpenRestoration()
        {
            var area = worldInput.SelectedArea;
            if (area == null || session.IsGameplayPaused || forest.IsPresentingRestoration) return;
            restorationStage = area.CompletedRestorationStages;
            page = PopupPage.Restoration;
            actions.interactable = false;
            popup.ShowConfirmation("구역 복원");
            RefreshPopup();
        }

        private void ConfirmRestoration()
        {
            if (page != PopupPage.Restoration) return;
            if (session.Restoration.TryRestore(worldInput.SelectedArea, restorationStage))
                OnContextChanged();
            else
                RefreshPopup();
        }

        private void ClosePopup()
        {
            page = PopupPage.None;
            if (popup != null) popup.Hide();
            if (productionPopup != null) productionPopup.Hide();
            if (actions != null) actions.interactable = !forest.IsPresentingRestoration;
        }

        private void ClosePopupFromButton()
        {
            if (page == PopupPage.ExitExploration) session.Exploration.ContinueExploration();
            else ClosePopup();
        }

        private void ShowHint()
        {
            if (page != PopupPage.ExitExploration || !session.Exploration.IsExitConfirmationOpen) return;
            hintRevealed = true;
            RefreshPopup();
        }

        private void RefreshFacilityPopup()
        {
            RequestActionTransition();
            if (page == PopupPage.Facility) popup.SetText(facilityPanel.Status);
        }

        private void RefreshPopup()
        {
            if (page == PopupPage.Build) buildPanel.Refresh();
            else if (page != PopupPage.None && page != PopupPage.Production) popup.SetText(DescribePage());
        }

        private string DescribePage()
        {
            switch (page)
            {
                case PopupPage.Facility: return facilityPanel.Status;
                case PopupPage.Exploration: return exploration.Status;
                case PopupPage.ExitExploration: return DescribeExit();  
                case PopupPage.Area: return DescribeArea(worldInput.SelectedArea);
                case PopupPage.Restoration: return DescribeRestoration(worldInput.SelectedArea);
                case PopupPage.Catalogue: return DescribeCatalogue();
                case PopupPage.Demolish: return DescribeDemolition();
                default: return "";
            }
        }

        private string DescribeDemolition()
        {
            if (selectedFacility == null) return "";
            string description = $"{selectedFacility.Definition.DisplayName}을(를) 철거할까요?";
            int refund = session.GetDemolitionRefund(selectedFacility);
            description += refund == 0
                ? "\n돌려받는 버섯은 없지만, 다음 설치는 무료입니다."
                : $"\n{selectedFacility.Definition.SupportedMushroom.DisplayName} {refund}개를 돌려받습니다.";
            if (selectedFacility.Cultivation.Stage != GrowthStage.Empty)
                description += "\n재배 중인 버섯과 수확물은 사라집니다.";
            return description;
        }

        private string DescribeExit()
        {
            var current = session.Exploration;
            string message = current.RemainingCount == 0
                ? "모든 버섯을 찾았습니다."
                : $"아직 찾지 못한 버섯이 있습니다.\n남은 채집 대상 {current.RemainingCount}개";
            message += "\n\n재배지로 돌아갈까요?\n이미 획득한 버섯은 그대로 보유합니다.";
            if (hintRevealed && current.TryGetRemainingHint(out var hint)) message += $"\n\n힌트\n{hint}";
            return message;
        }

        private string DescribeArea(ForestAreaState area)
        {
            if (area == null) return "";
            string access = area.IsExplorationUnlocked ? "탐험 개방" : "탐험 잠김";
            if (area.IsExplorationUnlocked && area.RemainingCooldownSeconds > 0)
                access = $"재탐험 대기 · {FormatCooldown(area.RemainingCooldownSeconds)}";
            var species = new Dictionary<string, MushroomData>();
            var maps = new List<ExplorationMap>();
            int stages = area.Definition.RestorationStages.Count;
            bool showSpawnCounts = area.IsExplorationUnlocked && area.CompletedRestorationStages >= stages;
            if (area.Definition == session.Exploration.FirstArea)
                species.Add(session.Exploration.MushroomId, session.Exploration.FirstMushroom);
            foreach (var prefab in area.Definition.ExplorationMapPrefabs ?? System.Array.Empty<GameObject>())
            {
                if (prefab == null || !prefab.TryGetComponent<ExplorationMap>(out var map) || map.Collectibles == null) continue;
                maps.Add(map);
                foreach (var target in map.Collectibles)
                    if (target?.Mushroom != null && !string.IsNullOrWhiteSpace(target.Mushroom.Id))
                        species[target.Mushroom.Id] = target.Mushroom;
            }
            int discovered = 0;
            var names = new StringBuilder();
            foreach (var mushroom in species.Values)
            {
                bool known = session.Progress.IsDiscovered(mushroom.Id);
                if (known) discovered++;
                names.AppendLine().Append(known ? mushroom.DisplayName : "?");
                if (!showSpawnCounts || maps.Count == 0) continue;

                int min = int.MaxValue, max = 0;
                foreach (var map in maps)
                {
                    int count = map.GetSpawnCount(mushroom);
                    min = Mathf.Min(min, count);
                    max = Mathf.Max(max, count);
                }
                names.Append("  ").Append(min);
                if (min != max) names.Append('~').Append(max);
                names.Append("개");
            }
            string heading = showSpawnCounts && maps.Count > 0 ? "\n탐험 1회당 출현 개수" : "";
            string progress = $"발견 {discovered}/{species.Count}{heading}{names}";
            string restoration = stages > 0 ? $"\n복원 {area.CompletedRestorationStages}/{stages}" : "";
            return $"{area.Definition.DisplayName}\n\n{access}{restoration}\n{progress}";
        }

        private string DescribeRestoration(ForestAreaState area)
        {
            if (!session.Restoration.TryGetCosts(area, restorationStage, out var costs))
            {
                popup.SetConfirmationInteractable(false);
                return "현재 복원할 수 있는 단계가 없습니다.";
            }

            bool sufficient = true;
            var text = new StringBuilder(area.Definition.DisplayName)
                .AppendLine().AppendLine($"복원 {restorationStage + 1}/{area.Definition.RestorationStages.Count}단계")
                .AppendLine().Append("필요 버섯 (보유 / 필요)");
            foreach (var mushroom in session.Mushrooms)
            {
                if (!costs.TryGetValue(mushroom.Id, out int required)) continue;
                int stock = session.Inventory.State.GetAmounts(mushroom.Id).Mushrooms;
                text.AppendLine().Append($"{mushroom.DisplayName}  {stock} / {required}");
                if (stock >= required) continue;
                sufficient = false;
                text.Append($"  ({required - stock}개 부족)");
            }
            popup.SetConfirmationInteractable(sufficient && !session.IsGameplayPaused);
            return text.ToString();
        }

        private string DescribeCatalogue()
        {
            var text = new StringBuilder();
            int discovered = 0;
            foreach (var mushroom in session.Mushrooms)
            {
                if (!session.Progress.IsDiscovered(mushroom.Id))
                {
                    text.AppendLine("?  ·  미발견").AppendLine();
                    continue;
                }
                discovered++;
                text.AppendLine(mushroom.DisplayName);
                if (mushroom.HasValidCultivationSettings)
                    text.AppendLine($"성장 {mushroom.GrowthDurationSeconds:0.#}초  ·  기본 수확 {mushroom.BaseHarvestYield}개");
                text.AppendLine();
            }
            return text.Insert(0, $"발견 {discovered}/{session.Mushrooms.Count}\n\n").ToString();
        }
    }
}
