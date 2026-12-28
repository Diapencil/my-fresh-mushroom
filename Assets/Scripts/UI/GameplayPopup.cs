using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MyFreshMushroom
{
    // The prefab owns the hierarchy and appearance; this component only presents it.
    public sealed class GameplayPopup : MonoBehaviour
    {
        [SerializeField] private RectTransform backdrop;
        [SerializeField] private RectTransform window;
        [SerializeField] private TMP_Text title;
        [SerializeField] private TMP_Text body;
        [SerializeField] private Button close;
        [SerializeField] private RectTransform scrollArea;
        [SerializeField] private RectTransform footer;
        [SerializeField] private Button confirm;
        [SerializeField] private Button cancel;
        [SerializeField] private Button hint;
        [SerializeField] private RectTransform content;
        [SerializeField, Min(1)] private float textHeight = 360;
        [SerializeField, Min(0)] private float bodyBottomPadding = 20;
        [SerializeField, Min(0)] private float confirmationBottomPadding = 80;

        private Action onClose;
        private Action restorationConfirm;
        private Action confirmationAction;
        private Action hintAction;
        private bool initialized;
        private float defaultWidth;
        private RectTransform visibleContent;
        private VolumeControls volumeControls;

        public RectTransform Window => window;
        public bool IsOpen => backdrop != null && backdrop.gameObject.activeSelf;

        public bool Initialize(Action closeAction, Action confirmAction)
        {
            if (backdrop == null || window == null || title == null || body == null || close == null
                || scrollArea == null || footer == null || confirm == null || cancel == null || hint == null)
            {
                Debug.LogError("GameplayPopup requires its prefab UI references.", this);
                return false;
            }
            onClose = closeAction;
            restorationConfirm = confirmAction;
            if (!initialized)
            {
                defaultWidth = window.rect.width;
                close.AddClickListener(Close);
                cancel.AddClickListener(Close);
                confirm.AddClickListener(Confirm);
                hint.AddClickListener(ShowHint);
                initialized = true;
            }
            Hide();
            return true;
        }

        private void Close() => onClose?.Invoke();
        private void Confirm() => confirmationAction?.Invoke();
        private void ShowHint() => hintAction?.Invoke();

        public void ShowText(string heading, string description)
        {
            Show(heading, textHeight);
            SetText(description);
            body.rectTransform.anchoredPosition = Vector2.zero;
        }

        public void SetText(string description) => body.text = description;

        internal void ShowAudioSettings(VolumeControls prefab)
        {
            ShowText("설정", "");
            ShowVolumeControls(prefab);
        }

        internal void ShowVolumeControls(VolumeControls prefab)
        {
            if (prefab == null || AudioManager.Instance == null) return;
            if (volumeControls == null) volumeControls = Instantiate(prefab, window);
            visibleContent = (RectTransform)volumeControls.transform;
            visibleContent.gameObject.SetActive(true);
        }

        public void ShowConfirmation(string heading)
        {
            ShowConfirmation(heading, "복원 확정", restorationConfirm);
        }

        public void ShowConfirmation(string heading, string confirmLabel, Action onConfirm)
        {
            ShowText(heading, "");
            confirmationAction = onConfirm;
            confirm.interactable = true;
            cancel.GetComponentInChildren<TMP_Text>(true).text = "취소";
            confirm.GetComponentInChildren<TMP_Text>(true).text = confirmLabel;
            footer.gameObject.SetActive(true);
            SetBodyBottom(confirmationBottomPadding);
        }

        public void ShowSingleAction(string heading, string label, Action action)
        {
            ShowConfirmation(heading, label, action);
            cancel.gameObject.SetActive(false);
        }

        public void SetSecondaryAction(string label, Action action, bool interactable)
        {
            hintAction = action;
            hint.GetComponentInChildren<TMP_Text>(true).text = label;
            hint.interactable = interactable;
            hint.gameObject.SetActive(action != null);
        }

        public void ShowExitConfirmation(bool hasRemaining, Action onConfirm, Action onHint)
        {
            ShowConfirmation("탐험 종료", "돌아가기(확정)", onConfirm);
            cancel.GetComponentInChildren<TMP_Text>(true).text = "계속 탐색";
            SetSecondaryAction("힌트 보기", hasRemaining ? onHint : null, true);
        }

        public void SetConfirmationInteractable(bool value) => confirm.interactable = value;

        internal void HideCloseButton(bool hideCancel = false)
        {
            close.gameObject.SetActive(false);
            cancel.gameObject.SetActive(!hideCancel);
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(hideCancel ? confirm.gameObject : cancel.gameObject);
        }

        public void ShowContent(string heading, float height)
        {
            if (content == null)
            {
                Debug.LogError("This popup has no content assigned in its prefab.", this);
                return;
            }
            ShowContent(heading, new Vector2(defaultWidth, height), content);
        }

        public void ShowContent(string heading, Vector2 size, RectTransform panel)
        {
            Show(heading, size.y);
            window.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, size.x);
            scrollArea.gameObject.SetActive(false);
            visibleContent = panel;
            visibleContent.gameObject.SetActive(true);
        }

        private void Show(string heading, float height)
        {
            Hide();
            close.gameObject.SetActive(true);
            cancel.gameObject.SetActive(true);
            title.text = heading;
            window.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, defaultWidth);
            window.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            scrollArea.gameObject.SetActive(true);
            transform.SetAsLastSibling();
            backdrop.gameObject.SetActive(true);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(close.gameObject);
        }

        public void Hide()
        {
            if (backdrop == null) return;
            hint.gameObject.SetActive(false);
            confirmationAction = null;
            hintAction = null;
            footer.gameObject.SetActive(false);
            SetBodyBottom(bodyBottomPadding);
            if (visibleContent != null) visibleContent.gameObject.SetActive(false);
            visibleContent = null;
            if (content != null) content.gameObject.SetActive(false);
            if (IsOpen && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            backdrop.gameObject.SetActive(false);
        }

        private void SetBodyBottom(float padding)
        {
            var offset = scrollArea.offsetMin;
            offset.y = padding;
            scrollArea.offsetMin = offset;
        }

        private void OnDestroy()
        {
            if (close != null) close.RemoveClickListener(Close);
            if (cancel != null) cancel.RemoveClickListener(Close);
            if (confirm != null) confirm.RemoveClickListener(Confirm);
            if (hint != null) hint.RemoveClickListener(ShowHint);
        }
    }
}
