using UnityEngine;
using UnityEngine.UI;

namespace MyFreshMushroom
{
    public sealed class SessionSettingsMenu : MonoBehaviour
    {
        [SerializeField] private GameManager session;
        [SerializeField] private Button settingsButton;
        [SerializeField] private GameplayPopup popup;
        [SerializeField] private VolumeControls volumeControls;

        private void OnEnable()
        {
            if (session == null || settingsButton == null || popup == null)
            {
                Debug.LogError("SessionSettingsMenu requires its session, settings button and popup.", this);
                return;
            }
            if (!session.Initialize() || !popup.Initialize(Close, null)) return;
            settingsButton.AddClickListener(Open);
        }

        private void Open()
        {
            session.IsSettingsOpen = true;
            popup.ShowSingleAction("설정", "타이틀로 돌아가기", ReturnToTitle);
            popup.ShowVolumeControls(volumeControls);
        }

        private void ReturnToTitle()
        {
            if (!session.TryReturnToTitle())
            {
                popup.SetText("진행 상황을 저장하지 못했습니다. 다시 시도해 주세요.");
                return;
            }
            popup.SetConfirmationInteractable(false);
        }

        private void Close()
        {
            session.IsSettingsOpen = false;
            popup.Hide();
        }

        private void OnDisable()
        {
            if (settingsButton != null) settingsButton.RemoveClickListener(Open);
            if (session != null && session.IsSettingsOpen && popup != null && popup.IsOpen) Close();
        }
    }
}
