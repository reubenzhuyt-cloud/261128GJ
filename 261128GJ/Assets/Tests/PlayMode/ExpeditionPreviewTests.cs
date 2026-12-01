#if UNITY_EDITOR
using System.Collections;
using System.IO;
using ExpeditionAnew.Core;
using ExpeditionAnew.Data;
using ExpeditionAnew.Gameplay;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class ExpeditionPreviewTests
{
    private const string ScenePath = "Assets/Game/Scenes/ExpeditionPreview.unity";
    private bool loadedForTest;
    private string saveDirectory;
    private ExpeditionSession session;

    [UnitySetUp]
    public IEnumerator LoadIsolatedPreview()
    {
        saveDirectory = Path.Combine(Path.GetTempPath(), "ExpeditionUI-" + System.Guid.NewGuid().ToString("N"));
        void Bind(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != ScenePath) return;
            foreach (var item in scene.GetRootGameObjects())
            {
                session = item.GetComponentInChildren<ExpeditionSession>(true);
                if (session) { session.Initialize(saveDirectory); break; }
            }
        }
        SceneManager.sceneLoaded += Bind;
        try
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            loadedForTest = true;
        }
        finally { SceneManager.sceneLoaded -= Bind; }
    }

    [UnityTest]
    public IEnumerator ExpeditionPreviewRoutesButtonsAndPointerDrags()
    {
        var scene = session.gameObject.scene;
        var roots = scene.GetRootGameObjects();
        var root = System.Array.Find(roots, item => item.TryGetComponent<Canvas>(out _));
        var navigator = root.GetComponentInChildren<PageNavigator>();
        var scroll = root.GetComponentInChildren<PageScrollRect>(true);
        var eventSystem = System.Array.Find(roots, item => item.TryGetComponent<EventSystem>(out _)).GetComponent<EventSystem>();
        float scale = root.GetComponent<Canvas>().scaleFactor;

        Assert.That(navigator.CurrentPage, Is.Zero);
        Assert.That(root.GetComponentInChildren<Text>().font.HasCharacter('远'), Is.True, "The UI font must render Chinese.");
        var entry = FindButton(root, "进入远征");
        Assert.That(entry.interactable, Is.True);
        Drag(entry.gameObject, eventSystem, new Vector2(120 * scale, 0), -1);
        Assert.That(navigator.CurrentPage, Is.Zero, "Dragging beyond the first page must stay on P1.");
        Drag(entry.gameObject, eventSystem, new Vector2(-120 * scale, 0), -1);
        Assert.That(navigator.CurrentPage, Is.EqualTo(1));
        yield return null;
        Canvas.ForceUpdateCanvases();

        scroll.verticalNormalizedPosition = 1f;
        var viewport = scroll.viewport.gameObject;
        Drag(viewport, eventSystem, new Vector2(50 * scale, 320 * scale), 5);
        Assert.That(navigator.CurrentPage, Is.EqualTo(1));
        Assert.That(scroll.verticalNormalizedPosition, Is.LessThan(0.95f));
        Drag(viewport, eventSystem, new Vector2(-140 * scale, 125 * scale), 5);
        Assert.That(navigator.CurrentPage, Is.EqualTo(1), "A near-diagonal drag must not change pages.");
        Drag(viewport, eventSystem, new Vector2(-150 * scale, 12 * scale), 5);
        Assert.That(navigator.CurrentPage, Is.EqualTo(2));

        var back = FindButton(root, "返回远征");
        Drag(back.gameObject, eventSystem, new Vector2(-120 * scale, 0), -1);
        Assert.That(navigator.CurrentPage, Is.EqualTo(2), "Dragging beyond the last page must stay on P3.");
        Click(back, eventSystem);
        Assert.That(navigator.CurrentPage, Is.Zero);
        Click(FindButton(root, "角色与藏身处"), eventSystem);
        Assert.That(navigator.CurrentPage, Is.EqualTo(1));
        Drag(viewport, eventSystem, new Vector2(135 * scale, 0), 6);
        Assert.That(navigator.CurrentPage, Is.Zero);
    }

    [UnityTest]
    public IEnumerator SettingsStoreVolumeAndBothPreferences()
    {
        session.navigation.ShowSettings();
        var page = session.sound.transform.parent;
        var slider = page.GetComponentInChildren<Slider>();
        slider.value = .35f;
        page.Find("音效").GetComponent<Button>().onClick.Invoke();
        page.Find("震动").GetComponent<Button>().onClick.Invoke();
        var rules = session.Rules;
        var saved = new ProfileStore(saveDirectory, rules).Load();
        Assert.That(saved.musicVolume, Is.EqualTo(.35f).Within(.001f));
        Assert.That(saved.soundEffects, Is.False);
        Assert.That(saved.vibration, Is.False);
        yield return null;
    }

    [UnityTearDown]
    public IEnumerator UnloadPreview()
    {
        var scene = session ? session.gameObject.scene : SceneManager.GetSceneByPath(ScenePath);
        if (loadedForTest && scene.isLoaded)
            yield return SceneManager.UnloadSceneAsync(scene);
        if (Directory.Exists(saveDirectory)) Directory.Delete(saveDirectory, true);
    }

    [UnityTest]
    public IEnumerator ResumeTheSameFightThenBeatBossAndUpgrade()
    {
        float previousStep = Time.captureDeltaTime;
        try
        {
            Time.captureDeltaTime = 0.25f;
            session.SendMessage("OnApplicationFocus", true);
            session.enter.onClick.Invoke();
            var id = session.Profile.run.id;
            session.navigation.ShowSettings();
            for (int i = 0; i < 80 && !session.Profile.run.bag.ContainsKey("coin"); i++) yield return null;
            Assert.That(session.Profile.run.bag.Count, Is.GreaterThan(0), "Battle must continue on P3.");
            session.gameObject.SetActive(false);
            int hp = session.Profile.run.health, index = session.Profile.run.enemyIndex;
            double timer = session.Profile.run.untilPlayer;
            yield return SceneManager.UnloadSceneAsync(session.gameObject.scene);
            void Restore(Scene reopened, LoadSceneMode mode)
            {
                foreach (var root in reopened.GetRootGameObjects())
                {
                    var candidate = root.GetComponentInChildren<ExpeditionSession>(true);
                    if (!candidate) continue;
                    session = candidate;
                    session.Initialize(saveDirectory);
                    break;
                }
            }
            SceneManager.sceneLoaded += Restore;
            try { yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive)); }
            finally { SceneManager.sceneLoaded -= Restore; }
            Assert.That(session.Profile.run.id, Is.EqualTo(id));
            Assert.That(session.Profile.run.health, Is.EqualTo(hp));
            Assert.That(session.Profile.run.enemyIndex, Is.EqualTo(index));
            Assert.That(session.Profile.run.untilPlayer, Is.EqualTo(timer));
            Assert.That(session.enter.GetComponentInChildren<Text>().text, Does.Contain("继续"));
            session.SendMessage("OnApplicationFocus", true);
            session.enter.onClick.Invoke();
            for (int i = 0; i < 480 && !session.Profile.run.atGate; i++) yield return null;
            Assert.That(session.Profile.run.atGate);
            session.extract.onClick.Invoke();
            Assert.That(session.outcome.text, Does.Contain("成功撤离"));
            Assert.That(session.Profile.inventory["eternity"], Is.EqualTo(1));
            session.acknowledge.onClick.Invoke();
            session.navigation.ShowCharacter();
            Assert.That(session.upgradeButtons[0].interactable);
            session.upgradeButtons[0].onClick.Invoke();
            Assert.That(session.Profile.maxHealth, Is.EqualTo(1010));
            Assert.That(session.Profile.inventory["eternity"], Is.Zero);
        }
        finally { Time.captureDeltaTime = previousStep; }
    }

    [UnityTest]
    public IEnumerator BackpackTabScrollsLongLootListBackToTop()
    {
        var items = new System.Collections.Generic.Dictionary<string, int>();
        for (int i = 0; i < 80; i++) items.Add("test-item-" + i, 3);
        session.loot.Show(items, session.Rules, "");
        yield return null;
        Canvas.ForceUpdateCanvases();
        var scroll = session.loot.grid.GetComponentInParent<PageScrollRect>();
        Assert.That(scroll.content.rect.height, Is.GreaterThan(scroll.viewport.rect.height));
        scroll.verticalNormalizedPosition = 0;
        var bag = FindButton(session.loot.gameObject, "远征背包");
        var warehouse = FindButton(session.loot.gameObject, "远征仓库");
        Assert.That(session.loot.OccupiedCount, Is.EqualTo(80));
        session.loot.ScrollToTop();
        Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(1f).Within(.01f));

        session.enter.onClick.Invoke();
        bag.onClick.Invoke();
        Assert.That(session.loot.OccupiedCount, Is.EqualTo(1));
        warehouse.onClick.Invoke();
        Assert.That(session.loot.OccupiedCount, Is.GreaterThan(1));
        bag.onClick.Invoke();
        Assert.That(session.loot.OccupiedCount, Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator CompareEquipAndRemoveWithPlayerButtons()
    {
        session.navigation.ShowCharacter();
        var safe=session.transform.parent.gameObject;
        FindButton(safe,"雾行头盔  120").onClick.Invoke();
        var wear=FindButton(safe,"穿戴");
        Assert.That(wear.gameObject.activeInHierarchy);
        wear.onClick.Invoke();
        Assert.That(session.Profile.equipped["head"],Is.EqualTo("g1"));
        yield return null;
        FindButton(safe,"头盔 · 雾行头盔").onClick.Invoke();
        Assert.That(session.Profile.equipped.Count,Is.Zero);
        Assert.That(session.Profile.inventory["g1"],Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator EnterLeaveAndAcknowledgeThroughSceneButtons()
    {
        session.enter.onClick.Invoke();
        Assert.That(session.combatPanel.activeInHierarchy);
        Assert.That(session.heroLabel.text, Does.Contain("1000/1000"));
        session.navigation.ShowCharacter();
        Assert.That(session.upgradeButtons[0].interactable, Is.False);
        session.navigation.ShowExpedition();
        Assert.That(session.extract.gameObject.activeSelf, Is.False);
        session.extract.onClick.Invoke();
        Assert.That(session.Profile.run, Is.Not.Null);
        session.navigation.ShowSettings();
        session.sound.onClick.Invoke();
        Assert.That(session.soundLabel.text, Does.Contain("关"));
        yield return null;
    }


    [UnityTest]
    public IEnumerator TutorialSwitchesToFormalExpeditionAndShowsReturnReport()
    {
        var now = new System.DateTimeOffset(2026, 12, 1, 17, 59, 50, System.TimeSpan.FromHours(8));
        session.LocalClock = () => now;
        session.SendMessage("OnApplicationFocus", true);
        session.navigation.ShowExpedition();

        FindButton(session.entryPanel, "完成教程").onClick.Invoke();
        var safe = session.transform.parent.gameObject;
        FindButton(safe, "进入正式远征").onClick.Invoke();
        Assert.That(session.Profile.daily, Is.Not.Null);
        Assert.That(session.combatPanel.activeInHierarchy, Is.True);
        Assert.That(session.extract.gameObject.activeSelf, Is.False);

        FindButton(session.combatPanel, "远征策略").onClick.Invoke();
        FindButton(safe, "激进").onClick.Invoke();
        Assert.That(session.Profile.daily.preset, Is.EqualTo(2));
        var run = session.Profile.run;
        now = now.AddSeconds(10);
        yield return new WaitForSecondsRealtime(1.2f);

        Assert.That(session.Profile.run, Is.Null);
        Assert.That(session.Profile.daily.day.returned, Is.True);
        Assert.That(session.Profile.daily.day.reports[0].kind, Is.EqualTo("cutoff"));
        Assert.That(run.health, Is.GreaterThan(0));
        FindButton(session.entryPanel, "远征战报").onClick.Invoke();
        Assert.That(safe.transform.Find("详情遮罩/远征战报").gameObject.activeInHierarchy, Is.True);
    }

    private static Button FindButton(GameObject root, string name) =>
        System.Array.Find(root.GetComponentsInChildren<Button>(true), button => button.name == name);

    private static void Click(Button button, EventSystem system) =>
        ExecuteEvents.Execute(button.gameObject, new PointerEventData(system), ExecuteEvents.pointerClickHandler);

    private static void Drag(GameObject target, EventSystem system, Vector2 delta, int id)
    {
        var origin = new Vector2(Screen.width / 2f, Screen.height / 2f);
        var pointer = new PointerEventData(system)
        {
            pointerId = id,
            pressPosition = origin,
            position = origin,
            button = PointerEventData.InputButton.Left
        };
        GameObject handler = ExecuteEvents.GetEventHandler<IDragHandler>(target);
        Assert.That(handler, Is.Not.Null);
        ExecuteEvents.Execute(handler, pointer, ExecuteEvents.initializePotentialDrag);
        pointer.position = origin + delta * 0.2f;
        ExecuteEvents.Execute(handler, pointer, ExecuteEvents.beginDragHandler);
        pointer.position = origin + delta;
        ExecuteEvents.Execute(handler, pointer, ExecuteEvents.dragHandler);
        ExecuteEvents.Execute(handler, pointer, ExecuteEvents.endDragHandler);
    }
}
#endif
