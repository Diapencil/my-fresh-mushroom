using System.Collections;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MyFreshMushroom
{
    public sealed class SceneFade : MonoBehaviour
    {
        [SerializeField] private Image cover;
        [SerializeField, Min(0)] private float coverSeconds = 0.2f;
        [SerializeField, Min(0)] private float revealSeconds = 0.3f;
        [SerializeField, Min(0)] private float explorationFadeSeconds = 0.5f;

        private static SceneFade active;
        private EventSystem navigationSystem;
        private bool previousNavigation;
        private AudioManager fadingAudio;

        internal static bool IsRunning => active != null;

        internal static void Load(string sceneName)
        {
            if (IsRunning) return;
            if (!CreateCover())
            {
                SceneManager.LoadScene(sceneName);
                return;
            }

            DontDestroyOnLoad(active.gameObject);
            active.StartCoroutine(active.Transition(sceneName));
        }

        private static bool CreateCover()
        {
            var prefab = Resources.Load<GameObject>("SceneFade")?.GetComponent<SceneFade>();
            if (prefab == null)
            {
                Debug.LogError("The SceneFade prefab is missing from Resources.");
                return false;
            }
            active = Instantiate(prefab);
            active.SetOpacity(0);
            active.BlockNavigation();
            return true;
        }

        internal static void ChangeExplorationMap(System.Action changeMap)
        {
            if (IsRunning) return;
            if (!CreateCover())
            {
                changeMap();
                return;
            }
            active.StartCoroutine(active.MapTransition(changeMap));
        }

        private IEnumerator MapTransition(System.Action changeMap)
        {
            fadingAudio = AudioManager.Instance;
            if (fadingAudio != null) fadingAudio.FadeOutMusic(explorationFadeSeconds);
            try
            {
                yield return FadeTo(1f, explorationFadeSeconds);
                changeMap();
                RestoreMusic();
                yield return FadeTo(0f, explorationFadeSeconds);
            }
            finally
            {
                if (this != null) Destroy(gameObject);
            }
        }

        private void RestoreMusic()
        {
            if (fadingAudio != null) fadingAudio.FadeInMusic();
            fadingAudio = null;
        }

        private IEnumerator Transition(string sceneName)
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            yield return FadeTo(1, coverSeconds);
            yield return SceneManager.LoadSceneAsync(sceneName);
            // Keep the cover opaque through the incoming scene's first frame.
            yield return null;
            yield return FadeTo(0, revealSeconds);
            Destroy(gameObject);
        }

        private IEnumerator FadeTo(float opacity, float duration)
        {
            if (duration <= 0f)
            {
                SetOpacity(opacity);
                yield break;
            }
            yield return cover.DOFade(opacity, duration).SetEase(Ease.Linear)
                .SetUpdate(true).SetLink(gameObject).WaitForCompletion();
        }

        private void SetOpacity(float opacity)
        {
            Color color = cover.color;
            color.a = opacity;
            cover.color = color;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => BlockNavigation();

        private void BlockNavigation()
        {
            var current = EventSystem.current;
            if (current == navigationSystem) return;
            RestoreNavigation();
            navigationSystem = current;
            if (navigationSystem == null) return;
            previousNavigation = navigationSystem.sendNavigationEvents;
            navigationSystem.sendNavigationEvents = false;
        }

        private void RestoreNavigation()
        {
            if (navigationSystem != null) navigationSystem.sendNavigationEvents = previousNavigation;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            RestoreMusic();
            RestoreNavigation();
            if (active == this) active = null;
        }
    }
}
