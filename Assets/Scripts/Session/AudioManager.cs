using DG.Tweening;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MyFreshMushroom
{
    [DisallowMultipleComponent]
    public sealed class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        [SerializeField] private AudioClip click;
        [SerializeField, Min(0f)] private float clickGain = 1.5f;
        [SerializeField] private AudioClip inoculate;
        [SerializeField] private AudioClip watering;
        [SerializeField] private AudioClip harvest;
        [SerializeField] private AudioClip pick;
        [SerializeField] private AudioClip discovery;
        [SerializeField] private AudioClip restore;
        [SerializeField, Min(0f)] private float restoreGain = 1.5f;
        [SerializeField] private AudioClip mainForestMusic;
        [SerializeField, Min(0f)] private float musicFadeInSeconds = 0.25f;

        private AudioSource source;
        private AudioSource musicSource;
        private Tween musicFade;
        private float musicVolume;
        private float musicGain = 1f;
        private CultivationService cultivation;
        private ExplorationService exploration;
        private Scene sessionScene;

        private const string MusicKey = "Audio.MusicVolume";
        private const string EffectsKey = "Audio.EffectsVolume";

        internal float MusicVolume
        {
            get => musicVolume;
            set
            {
                musicVolume = Mathf.Clamp01(value);
                musicSource.volume = musicVolume * musicGain;
                PlayerPrefs.SetFloat(MusicKey, musicVolume);
            }
        }

        internal float EffectsVolume
        {
            get => source.volume;
            set
            {
                source.volume = Mathf.Clamp01(value);
#if UNITY_EDITOR
                if (previewSource != null) previewSource.volume = source.volume;
#endif
                PlayerPrefs.SetFloat(EffectsKey, source.volume);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (Instance != null) return;
            var prefab = Resources.Load<AudioManager>("AudioManager");
            if (prefab == null)
            {
                Debug.LogError("The AudioManager prefab is missing from Resources.");
                return;
            }

            Instantiate(prefab).name = prefab.name;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            musicSource = gameObject.AddComponent<AudioSource>();
            musicSource.playOnAwake = false;
            musicSource.spatialBlend = 0f;
            musicSource.loop = true;
            musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey, 1f));
            musicSource.volume = musicVolume;
            source.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(EffectsKey, 1f));
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == GameManager.TitleScene) PlayMusic(mainForestMusic);
            if (scene.name != GameManager.MainScene) return;
            var session = FindFirstObjectByType<GameManager>();
            if (session == null || !session.IsInitialized) return;
            UnbindSession();
            sessionScene = scene;
            cultivation = session.Cultivation;
            exploration = session.Exploration;
            cultivation.Inoculated += OnInoculated;
            cultivation.Watered += OnWatered;
            exploration.Collected += OnCollected;
            exploration.FirstDiscovered += OnFirstDiscovered;
            exploration.JourneyChanged += RefreshMusic;
            RefreshMusic();
        }

        internal void FadeOutMusic(float seconds) => FadeMusic(0f, seconds);
        internal void FadeInMusic() => FadeMusic(1f, musicFadeInSeconds);

        private void FadeMusic(float target, float seconds)
        {
            musicFade?.Kill();
            if (seconds <= 0f)
            {
                SetMusicGain(target);
                return;
            }
            musicFade = DOVirtual.Float(musicGain, target, seconds, SetMusicGain)
                .SetEase(Ease.Linear).SetUpdate(true).SetLink(gameObject);
        }

        private void SetMusicGain(float gain)
        {
            musicGain = gain;
            musicSource.volume = musicVolume * gain;
        }

        private void RefreshMusic()
        {
            var music = exploration.ActiveArea?.Definition.ExplorationMusic;
            PlayMusic(music != null ? music : mainForestMusic);
        }

        private void PlayMusic(AudioClip clip)
        {
            if (musicSource.clip == clip && musicSource.isPlaying) return;
            musicSource.Stop();
            musicSource.clip = clip;
            if (clip != null) musicSource.Play();
        }

        private void OnSceneUnloaded(Scene scene)
        {
            if (scene == sessionScene) UnbindSession();
        }

        private void UnbindSession()
        {
            if (cultivation == null) return;
            cultivation.Inoculated -= OnInoculated;
            cultivation.Watered -= OnWatered;
            exploration.Collected -= OnCollected;
            exploration.FirstDiscovered -= OnFirstDiscovered;
            exploration.JourneyChanged -= RefreshMusic;
            cultivation = null;
            exploration = null;
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            UnbindSession();
            Instance = null;
        }

        private void OnInoculated(FacilityState facility) => Play(inoculate);
        private void OnWatered(FacilityState facility) => Play(watering);
        private void OnCollected(string mushroomId, int quantity) => Play(pick);
        private void OnFirstDiscovered(string mushroomId) => Play(discovery);

        private void Play(AudioClip clip, float gain = 1f)
        {
            if (clip != null && isActiveAndEnabled) source.PlayOneShot(clip, gain);
        }

#if UNITY_EDITOR
        // Replay can interrupt the preview without stopping other gameplay sounds.
        private AudioSource previewSource;

        internal void PlayRestorePreview()
        {
            if (restore == null || !isActiveAndEnabled) return;
            if (previewSource == null)
            {
                previewSource = gameObject.AddComponent<AudioSource>();
                previewSource.playOnAwake = false;
            }
            previewSource.volume = source.volume;
            previewSource.PlayOneShot(restore, restoreGain);
        }

        internal void StopRestorePreview()
        {
            if (previewSource != null) previewSource.Stop();
        }
#endif

        internal static void PlayRestore()
        {
            if (Instance != null) Instance.Play(Instance.restore, Instance.restoreGain);
        }

        internal static void PlayHarvest()
        {
            if (Instance != null) Instance.Play(Instance.harvest);
        }

        internal static void PlayClick()
        {
            if (Instance != null) Instance.Play(Instance.click, Instance.clickGain);
        }
    }

    internal static class ButtonAudioExtensions
    {
        internal static void AddClickListener(this Button button, UnityAction action)
        {
            button.onClick.RemoveListener(AudioManager.PlayClick);
            button.onClick.AddListener(AudioManager.PlayClick);
            button.onClick.AddListener(action);
        }

        internal static void RemoveClickListener(this Button button, UnityAction action)
        {
            button.onClick.RemoveListener(AudioManager.PlayClick);
            button.onClick.RemoveListener(action);
        }
    }
}
