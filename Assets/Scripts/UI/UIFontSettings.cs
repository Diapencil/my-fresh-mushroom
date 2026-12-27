using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace MyFreshMushroom
{
    public sealed class UIFontSettings : ScriptableObject
    {
        [Tooltip("기본 TMP 폰트입니다. Dynamic OS 에셋은 기기에 설치된 폰트를 사용합니다.")]
        [SerializeField] private TMP_FontAsset regularFont;
        [Tooltip("비워 두면 기본 폰트에 TMP 굵게 효과를 적용합니다.")]
        [SerializeField] private TMP_FontAsset boldFont;
        [Tooltip("시스템 폰트가 설치되어 있지 않을 때 사용할 한글 TMP 폰트입니다.")]
        [SerializeField] private TMP_FontAsset fallbackFont;

        private readonly Dictionary<(TMP_FontAsset, Color, float), Material> outlines = new();
        private TMP_FontAsset systemFallback;
        private bool searchedFallback;

        internal void Apply(TMP_Text label, bool bold, Color outlineColor, float outlineWidth)
        {
            var font = bold && boldFont != null ? boldFont : regularFont;
            if (font == null || (font.atlasPopulationMode == AtlasPopulationMode.DynamicOS
                && !font.HasCharacter('가', false, true)))
                font = fallbackFont != null ? fallbackFont : GetSystemFallback();

            if (font == null)
            {
                Debug.LogError("Assign a Korean TMP font in UIFontSettings.", this);
                return;
            }

            label.font = font;
            if (bold && font != boldFont) label.fontStyle |= FontStyles.Bold;

            // A material must use the atlas belonging to the selected typeface.
            var material = font.material;
            if (outlineWidth > 0 && material.HasProperty("_OutlineWidth"))
            {
                var key = (font, outlineColor, outlineWidth);
                if (!outlines.TryGetValue(key, out var outline) || outline == null)
                {
                    outline = new Material(material) { hideFlags = HideFlags.HideAndDontSave };
                    outline.EnableKeyword("OUTLINE_ON");
                    outline.SetColor("_OutlineColor", outlineColor);
                    outline.SetFloat("_OutlineWidth", outlineWidth);
                    outline.SetFloat("_FaceDilate", outlineWidth * 0.75f);
                    outlines[key] = outline;
                }
                material = outline;
            }
            label.fontSharedMaterial = material;
        }

        private TMP_FontAsset GetSystemFallback()
        {
            if (searchedFallback) return systemFallback;
            searchedFallback = true;
            foreach (var family in new[] { "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR" })
            {
                systemFallback = TMP_FontAsset.CreateFontAsset(family, "Regular");
                if (systemFallback != null) break;
            }
            return systemFallback;
        }

        private void OnDisable()
        {
            foreach (var material in outlines.Values) ReleaseGeneratedObject(material);
            outlines.Clear();
            if (systemFallback != null)
            {
                foreach (var texture in systemFallback.atlasTextures) ReleaseGeneratedObject(texture);
                ReleaseGeneratedObject(systemFallback.material);
                ReleaseGeneratedObject(systemFallback);
                systemFallback = null;
            }
            searchedFallback = false;
        }

        private static void ReleaseGeneratedObject(Object resource)
        {
            if (resource == null) return;
            if (Application.isPlaying)
                Destroy(resource);
            else
                DestroyImmediate(resource);
        }
    }
}

