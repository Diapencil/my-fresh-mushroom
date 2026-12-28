using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MyFreshMushroom
{
    public sealed class FacilityBuildPanel : MonoBehaviour
    {
        [SerializeField] private Vector2 popupSize = new Vector2(800, 420);
        [SerializeField] private ScrollRect list;
        [SerializeField] private PopupListCard cardPrefab;
        [SerializeField] private TMP_Text placeholder;
        [SerializeField] private GameObject details;
        [SerializeField] private ScrollRect detailScroll;
        [SerializeField] private Image facilityImage;
        [SerializeField] private TMP_Text footprint;
        [SerializeField] private TMP_Text facilityName;
        [SerializeField] private TMP_Text description;
        [SerializeField] private RectTransform costGrid;
        [SerializeField] private PopupResourceAmount costCardPrefab;
        [SerializeField] private TMP_Text costTooltip;
        [SerializeField] private TMP_Text warning;
        [SerializeField] private Button buildButton;

        private readonly List<PopupListCard> cards = new List<PopupListCard>();
        private readonly List<FacilityData> available = new List<FacilityData>();
        private readonly List<PopupResourceAmount> costCards = new List<PopupResourceAmount>();
        private readonly (MushroomData Mushroom, int Required)[] selectedCosts = new (MushroomData, int)[1];
        private GameManager session;
        private Action<FacilityData> beginBuild;
        private FacilityData selected;
        private PopupResourceAmount hoveredCost;

        public Vector2 PopupSize => popupSize;

        public void Initialize(GameManager game, Action<FacilityData> onBuild)
        {
            session = game;
            beginBuild = onBuild;
            warning.color = costCardPrefab.InsufficientColor;
            buildButton.onClick.AddListener(Build);
            detailScroll.onValueChanged.AddListener(_ => HideCostTooltip());
        }

        public void Open()
        {
            selected = null;
            HideCostTooltip();
            Refresh();
            LayoutRebuilder.ForceRebuildLayoutImmediate(list.content);
            list.StopMovement();
            list.verticalNormalizedPosition = 1;
        }

        public void Refresh()
        {
            available.Clear();
            foreach (var facility in session.BuildableFacilities)
                if (session.IsFacilityUnlocked(facility)) available.Add(facility);
            if (selected != null && !available.Contains(selected)) selected = null;

            while (cards.Count < available.Count)
            {
                int index = cards.Count;
                var card = Instantiate(cardPrefab, list.content);
                card.Button.onClick.AddListener(() => Select(index));
                cards.Add(card);
            }

            for (int i = 0; i < cards.Count; i++)
                cards[i].gameObject.SetActive(i < available.Count);
            RefreshDetails();
        }

        private void Select(int index)
        {
            if (index >= available.Count || selected == available[index]) return;
            selected = available[index];
            HideCostTooltip();
            RefreshDetails();
            LayoutRebuilder.ForceRebuildLayoutImmediate(detailScroll.content);
            detailScroll.StopMovement();
            detailScroll.verticalNormalizedPosition = 1;
        }

        private void RefreshDetails()
        {
            for (int i = 0; i < available.Count; i++)
            {
                var facility = available[i];
                cards[i].SetContent(facility.Sprite, facility.DisplayName, facility == selected);
            }

            placeholder.gameObject.SetActive(selected == null);
            details.SetActive(selected != null);
            if (selected == null)
            {
                placeholder.text = available.Count == 0
                    ? "건설할 수 있는 시설이 없습니다."
                    : "시설을 선택해 주세요";
                buildButton.interactable = false;
                return;
            }

            facilityImage.sprite = selected.Sprite;
            footprint.text = $"설치 면적  {selected.Footprint.x} × {selected.Footprint.y}";
            facilityName.text = selected.DisplayName;
            description.text = selected.Description;
            selectedCosts[0] = (selected.SupportedMushroom, session.GetConstructionCost(selected));
            bool shortOnMaterials = DisplayCosts(selectedCosts);
            warning.text = shortOnMaterials ? "버섯이 부족합니다." : "";
            buildButton.interactable = session.CanManageFacilities && session.CanAffordFacility(selected);
        }

        private bool DisplayCosts(IReadOnlyList<(MushroomData Mushroom, int Required)> costs)
        {
            bool shortOnMaterials = false;
            for (int i = 0; i < costs.Count; i++)
            {
                if (i == costCards.Count)
                {
                    var card = Instantiate(costCardPrefab, costGrid);
                    card.HoverChanged += OnCostHover;
                    costCards.Add(card);
                }

                var (mushroom, required) = costs[i];
                int owned = session.Inventory.State.GetAmounts(mushroom.Id).Mushrooms;
                var entry = costCards[i];
                entry.gameObject.SetActive(true);
                entry.SetAmount(mushroom.Icon, mushroom.DisplayName, owned, required);
                shortOnMaterials |= owned < required;
            }
            for (int i = costs.Count; i < costCards.Count; i++)
                costCards[i].gameObject.SetActive(false);
            return shortOnMaterials;
        }

        private void OnCostHover(PopupResourceAmount card, string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                if (hoveredCost == card) HideCostTooltip();
                return;
            }

            hoveredCost = card;
            costTooltip.text = name;
            var tooltip = (RectTransform)costTooltip.transform.parent;
            var owner = (RectTransform)tooltip.parent;
            var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(owner, card.transform);
            var halfSize = tooltip.rect.size * 0.5f;
            tooltip.localPosition = new Vector2(
                Mathf.Clamp(bounds.center.x, owner.rect.xMin + halfSize.x, owner.rect.xMax - halfSize.x),
                Mathf.Clamp(bounds.max.y + halfSize.y + 4, owner.rect.yMin + halfSize.y, owner.rect.yMax - halfSize.y));
            tooltip.gameObject.SetActive(true);
        }

        private void HideCostTooltip()
        {
            hoveredCost = null;
            costTooltip.transform.parent.gameObject.SetActive(false);
        }

        private void OnDisable()
        {
            if (costTooltip != null) HideCostTooltip();
        }

        private void Build()
        {
            if (selected != null && buildButton.interactable) beginBuild(selected);
        }
    }
}
