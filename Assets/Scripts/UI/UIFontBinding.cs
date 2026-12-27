using TMPro;
using UnityEngine;

namespace MyFreshMushroom
{
    [DisallowMultipleComponent, RequireComponent(typeof(TextMeshProUGUI))]
    public sealed class UIFontBinding : MonoBehaviour
    {
        [SerializeField] private UIFontSettings settings;
        [SerializeField] private bool bold;
        [SerializeField] private Color outlineColor;
        [SerializeField, Range(0, 1)] private float outlineWidth;

        private void Awake()
        {
            settings.Apply(GetComponent<TextMeshProUGUI>(), bold, outlineColor, outlineWidth);
        }
    }
}

