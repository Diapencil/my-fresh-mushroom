using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MyFreshMushroom
{
    public sealed class PopupListCard : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private Image icon;
        [SerializeField] private TMP_Text label;
        [SerializeField] private GameObject selection;

        public Button Button => button;

        public void SetContent(Sprite sprite, string name, bool selected)
        {
            icon.sprite = sprite;
            icon.enabled = sprite != null;
            label.text = name;
            selection.SetActive(selected);
        }
    }
}
