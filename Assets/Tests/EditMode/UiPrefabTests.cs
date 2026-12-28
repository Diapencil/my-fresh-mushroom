using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace MyFreshMushroom.Tests
{
    public sealed class UiPrefabTests
    {
        [TestCase("Assets/Prefabs/UI/HUD/ContextActions.prefab")]
        [TestCase("Assets/Prefabs/UI/HUD/InventoryPanel.prefab")]
        [TestCase("Assets/Prefabs/UI/HUD/TitleScreen.prefab")]
        [TestCase("Assets/Prefabs/UI/HUD/SettingsMenu.prefab")]
        [TestCase("Assets/Prefabs/UI/Elements/ExplorationRewardFeedback.prefab")]
        [TestCase("Assets/Prefabs/UI/Popups/InformationPopup.prefab")]
        [TestCase("Assets/Prefabs/UI/Popups/ProductionPopup.prefab")]
        [TestCase("Assets/Prefabs/UI/Popups/FacilityBuildPanel.prefab")]
        [TestCase("Assets/Prefabs/UI/Elements/PopupListCard.prefab")]
        [TestCase("Assets/Prefabs/UI/Elements/PopupResourceAmount.prefab")]
        [TestCase("Assets/Prefabs/UI/Elements/PopupPrimaryButton.prefab")]
        [TestCase("Assets/Prefabs/UI/Elements/RecipeButton.prefab")]
        [TestCase("Assets/Prefabs/UI/Elements/VolumeControls.prefab")]
        [TestCase("Assets/Prefabs/UI/Elements/ForestAreaPanel.prefab")]
        [TestCase("Assets/Prefabs/UI/Tutorial/TutorialPanel.prefab")]
        public void UiPrefabHasNoMissingScriptsOrBrokenInternalReferences(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);
            var settings = AssetDatabase.LoadAssetAtPath<UIFontSettings>("Assets/Settings/UIFontSettings.asset");
            Assert.That(settings, Is.Not.Null);
            Assert.That(prefab.GetComponentsInChildren<UnityEngine.UI.Text>(true), Is.Empty, path);
            var labels = prefab.GetComponentsInChildren<TextMeshProUGUI>(true);
            Assert.That(labels, Is.Not.Empty, path);
            foreach (var label in labels)
            {
                var binding = label.GetComponent<UIFontBinding>();
                Assert.That(binding, Is.Not.Null, label.name);
                Assert.That(new SerializedObject(binding).FindProperty("settings").objectReferenceValue,
                    Is.SameAs(settings), label.name);
                Assert.That(label.font, Is.Not.Null, label.name);
            }
            foreach (var transform in prefab.GetComponentsInChildren<Transform>(true))
                Assert.That(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject), Is.Zero, transform.name);
            foreach (var component in prefab.GetComponentsInChildren<MonoBehaviour>(true))
            {
                var property = new SerializedObject(component).GetIterator();
                while (property.NextVisible(true))
                    if (property.propertyType == SerializedPropertyType.ObjectReference)
                        Assert.That(property.objectReferenceValue != null || property.objectReferenceInstanceIDValue == 0,
                            Is.True, path + ": " + component.name + "." + property.propertyPath);
            }
        }

        [Test]
        public void ProductionContentAndRecipeTemplateAreOwnedByTheirPrefabs()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/Popups/ProductionPopup.prefab");
            var production = prefab.GetComponent<SpawnProductionPanel>();
            var popup = prefab.GetComponent<GameplayPopup>();
            Assert.That(production, Is.Not.Null);
            Assert.That(production.Content.parent, Is.SameAs(popup.Window));
            var recipe = new SerializedObject(production).FindProperty("recipeButtonPrefab").objectReferenceValue;
            Assert.That(AssetDatabase.GetAssetPath(recipe), Is.EqualTo("Assets/Prefabs/UI/Elements/RecipeButton.prefab"));
        }
    }
}
