using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MyFreshMushroom
{
    public sealed class TitleScreenMenu : MonoBehaviour
    {
        private const string ResetWarning = "현재까지의 진행 상황이 모두 삭제되며, 처음부터 다시 시작합니다.\n\n"
            + "삭제된 데이터는 복구할 수 없습니다.";

        [SerializeField] private GameObject menu;
        [SerializeField] private Button newGame;
        [SerializeField] private Button continueGame;
        [SerializeField] private Button settings;
        [SerializeField] private Button quit;
        [SerializeField] private GameplayPopup popup;
        [SerializeField] private VolumeControls volumeControls;

        private Button lastSelected;
        private bool leaving;

        private void Start()
        {
            popup.Initialize(ClosePopup, null);
            newGame.AddClickListener(ConfirmNewGame);
            continueGame.AddClickListener(ContinueGame);
            settings.AddClickListener(OpenSettings);
            quit.AddClickListener(Quit);
            continueGame.interactable = SaveManager.HasSaveFiles();

            lastSelected = newGame;
            string failure = GameManager.TakeSaveFailureMessage();
            if (failure != null)
            {
                menu.SetActive(false);
                popup.ShowText("저장 데이터", failure);
            }
            else
                Select(lastSelected);
        }

        private void ConfirmNewGame()
        {
            if (leaving) return;
            if (!SaveManager.HasSaveFiles())
            {
                StartNewGame();
                return;
            }

            lastSelected = newGame;
            menu.SetActive(false);
            popup.ShowConfirmation("새 게임을 시작하시겠습니까?", "새 게임", StartNewGame);
            popup.SetText(ResetWarning);
            popup.HideCloseButton();
        }

        private void StartNewGame()
        {
            if (leaving) return;
            leaving = true;
            GameManager.StartNewGame();
        }

        private void ContinueGame()
        {
            if (leaving || !SaveManager.HasSaveFiles()) return;
            leaving = true;
            SceneFade.Load(GameManager.MainScene);
        }

        private void OpenSettings()
        {
            if (leaving) return;
            lastSelected = settings;
            menu.SetActive(false);
            popup.ShowAudioSettings(volumeControls);
        }

        private void ClosePopup()
        {
            popup.Hide();
            menu.SetActive(true);
            Select(lastSelected);
        }

        private static void Select(Button button)
        {
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(button.gameObject);
        }

        private void Quit()
        {
            if (!leaving) Application.Quit();
        }

        private void OnDestroy()
        {
            newGame.RemoveClickListener(ConfirmNewGame);
            continueGame.RemoveClickListener(ContinueGame);
            settings.RemoveClickListener(OpenSettings);
            quit.RemoveClickListener(Quit);
        }
    }
}
