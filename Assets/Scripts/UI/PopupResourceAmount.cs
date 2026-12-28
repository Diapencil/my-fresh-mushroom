using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MyFreshMushroom
{
    public sealed class PopupResourceAmount : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private Image icon;
        [SerializeField] private TMP_Text amount;
        [SerializeField] private Color insufficientColor = new Color32(182, 107, 70, 255);
        private string resourceName;
        public event Action<PopupResourceAmount, string> HoverChanged;
        public Color InsufficientColor => insufficientColor;

        public void SetAmount(Sprite sprite, string displayName, int owned, int required)
        {
            icon.sprite = sprite;
            icon.enabled = sprite != null;
            resourceName = displayName;
            amount.text = required == 0 ? "무료 설치" : owned >= required
                ? $"{owned} / {required}"
                : $"<color=#{ColorUtility.ToHtmlStringRGB(insufficientColor)}>{owned}</color> / {required}";
        }

        public void OnPointerEnter(PointerEventData eventData) => HoverChanged?.Invoke(this, resourceName);
        public void OnPointerExit(PointerEventData eventData) => HoverChanged?.Invoke(this, null);
    }
}
