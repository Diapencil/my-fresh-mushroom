using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MyFreshMushroom
{
    public sealed class VolumeControls : MonoBehaviour
    {
        [SerializeField] private Slider music;
        [SerializeField] private Slider effects;
        [SerializeField] private TMP_Text musicValue;
        [SerializeField] private TMP_Text effectsValue;
        private bool changed;

        private void OnEnable()
        {
            var manager = AudioManager.Instance;
            if (manager == null) return;
            music.SetValueWithoutNotify(manager.MusicVolume);
            effects.SetValueWithoutNotify(manager.EffectsVolume);
            UpdateLabels();
            music.onValueChanged.AddListener(SetMusic);
            effects.onValueChanged.AddListener(SetEffects);
        }

        private void SetMusic(float value)
        {
            AudioManager.Instance.MusicVolume = value;
            changed = true;
            UpdateLabels();
        }

        private void SetEffects(float value)
        {
            AudioManager.Instance.EffectsVolume = value;
            changed = true;
            UpdateLabels();
        }

        private void UpdateLabels()
        {
            musicValue.SetText("{0}", Mathf.RoundToInt(music.value * 100));
            effectsValue.SetText("{0}", Mathf.RoundToInt(effects.value * 100));
        }

        private void OnDisable()
        {
            music.onValueChanged.RemoveListener(SetMusic);
            effects.onValueChanged.RemoveListener(SetEffects);
            if (changed) PlayerPrefs.Save();
            changed = false;
        }
    }
}
