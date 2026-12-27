using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MyFreshMushroom
{
    [AddComponentMenu("UI/Popup Button")]
    public sealed class PopupButton : Button
    {
        [SerializeField] private Sprite disabledBackground;
        private static readonly Color DisabledLabelColor = new Color32(171, 165, 149, 255);
        private Graphic label;
        private Color labelColor;

        protected override void Awake()
        {
            base.Awake();
            label = transform.Find("Label")?.GetComponent<Graphic>();
            if (label == null) label = GetComponentInChildren<TMP_Text>(true);
            if (label == null) return;

            // Keep the normal tint editable on the label or icon.
            labelColor = label.color;
            label.color = Color.white;
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);
            if (disabledBackground != null && image != null)
                image.overrideSprite = state == SelectionState.Disabled ? disabledBackground : null;
            if (label != null && gameObject.activeInHierarchy)
                label.CrossFadeColor(state == SelectionState.Disabled ? DisabledLabelColor : labelColor,
                    instant ? 0f : colors.fadeDuration, true, true);
        }
    }
}
