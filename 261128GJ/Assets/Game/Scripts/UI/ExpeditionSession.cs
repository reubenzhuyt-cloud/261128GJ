using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew
{
    public sealed class ExpeditionSession : MonoBehaviour
    {
        public TextAsset configuration;
        public PageNavigator navigation;
        public GameObject entryPanel, combatPanel, resultPanel;
        public Text stock, roomLabel, heroLabel, enemyLabel, feedback, outcome, lootTitle, soundLabel;
        public RectTransform heroMeter, enemyMeter;
        public Button enter, extract, acknowledge, sound;
        public Text[] statValues;
        public Button[] upgradeButtons;
        public Text[] upgradeLabels;
        public Text facilityStatus;
        public Button facilityTemplate;
        public AudioSource music;
        public LootGrid loot;
        private readonly string[] targets = { "health", "attack", "defense" };
        private ExpeditionGame game;
        private ExpeditionChoices choices;
        public void Redraw() => Refresh();
        public void Apply(Func<bool> action) => Change(action);
        private ProfileStore store;
        private bool waitingToContinue, paused, unfocused, blocked;
        private bool writePending;
        private bool volumeChanged;
        private float volumeSaveTime;
        public void SetVolume(float volume)
        {
            if (blocked) return;
            Profile.musicVolume = Mathf.Clamp01(volume);
            if (music) music.volume = Profile.musicVolume;
            volumeChanged = true;
            volumeSaveTime = Time.unscaledTime + .35f;
        }
        private CombatPortrait heroPortrait, enemyPortrait;
        private int previousHealth, previousEnemyHealth;
        public PlayerProfile Profile => game?.Profile;

        private void Start()
        {
            if (store == null && !blocked)
                Initialize(Path.Combine(Application.persistentDataPath, "ExpeditionAnew"));
        }

        public void Initialize(string directory)
        {
            try
            {
                var rules = ExpeditionRules.Parse(configuration.text);
                store = new ProfileStore(directory, rules);
                game = new ExpeditionGame(store.Load(), rules);
                if (!File.Exists(store.PathName)) store.Save(game.Profile);
                waitingToContinue = Profile.run != null;
                heroPortrait = CombatPortrait.Attach(heroLabel, false);
                enemyPortrait = CombatPortrait.Attach(enemyLabel, true);
                loot.BindTab(stock.transform.parent.Find("Page title").GetComponent<Text>());
                for (int i = 0; i < targets.Length; i++)
                {
                    string target = targets[i];
                    upgradeButtons[i].onClick.AddListener(() => Change(() => game.Upgrade(target)));
                }
                choices=gameObject.AddComponent<ExpeditionChoices>();
                choices.Setup(this,game);
                BindFacilities();
                if (music && music.clip)
                {
                    music.mute = Profile.muted;
                    music.volume = Mathf.Clamp01(Profile.musicVolume);
                    music.Play();
                }
                Refresh();
            }
            catch (Exception ex) { ShowError(ex); }
        }

        private void BindFacilities()
        {
            int index = 0;
            foreach (var pair in game.Rules.facilities)
            {
                string id = pair.Key;
                var button = Instantiate(facilityTemplate, facilityTemplate.transform.parent);
                ((RectTransform)button.transform).anchoredPosition += Vector2.down * 62 * index++;
                button.gameObject.SetActive(true);
                button.GetComponentInChildren<Text>().text = pair.Value.target + " · 建设";
                button.onClick.AddListener(() => Change(() => game.Build(id)));
                buildingButtons.Add(id, button);
            }
        }

        private readonly System.Collections.Generic.Dictionary<string,Button> buildingButtons = new();

        public void EnterOrContinue()
        {
            if (blocked) return;
            choices.OpenBag();
            if (waitingToContinue)
            {
                waitingToContinue = false;
                Refresh();
            }
            else Change(game.Enter);
        }
        public void Extract() => Change(game.Extract);
        public void Confirm()
        {
            if (blocked)
            {
                if (writePending && Save()) { blocked = false; Refresh(); }
                else if (!writePending && game == null && store != null && store.HasBackup)
                {
                    try
                    {
                        store.RestoreBackup();
                        blocked = false;
                        Initialize(Path.GetDirectoryName(store.PathName));
                    }
                    catch (Exception ex) { ShowError(ex); }
                }
                return;
            }
            choices.Home();
            Change(game.Acknowledge);
        }
        public void ToggleSound()
        {
            if (blocked || !music) return;
            Profile.muted = !Profile.muted;
            music.mute = Profile.muted;
            if (Save()) Refresh();
        }

        private void Change(Func<bool> action)
        {
            if (blocked || game == null || !action()) return;
            if (Save()) Refresh();
        }
        private void Update()
        {
            if (!blocked && volumeChanged && Time.unscaledTime >= volumeSaveTime) Save();
            if (blocked || paused || unfocused || waitingToContinue || game?.Profile.run == null) return;
            if (game.Advance(Time.deltaTime) && Save()) Refresh();
        }
        private void OnApplicationPause(bool pause)
        {
            paused = pause;
            if (pause) Checkpoint();
        }
        private void OnApplicationFocus(bool focus)
        {
            unfocused = !focus;
            if (!focus) Checkpoint();
        }
        private void OnApplicationQuit() => Checkpoint();
        private void OnDisable() => Checkpoint();
        private void Checkpoint()
        {
            if (!blocked && (volumeChanged || game?.Profile.run != null)) Save();
        }
        private bool Save()
        {
            writePending = true;
            try { store.Save(Profile); writePending = false; volumeChanged = false; return true; }
            catch (Exception ex) { ShowError(ex); return false; }
        }
        private void ShowError(Exception ex)
        {
            blocked = true;
            navigation.ShowExpedition();
            combatPanel.SetActive(false);
            entryPanel.SetActive(false);
            resultPanel.SetActive(true);
            outcome.text = "无法继续远征\n" + ex.Message;
            bool canRestore = game == null && store != null && store.HasBackup;
            acknowledge.interactable = writePending || canRestore;
            acknowledge.GetComponentInChildren<Text>().text = writePending ? "重试保存" : canRestore ? "恢复上次备份" : "请检查本地文件";
            Debug.LogWarning(ex.Message);
        }

        private void Refresh()
        {
            var profile = Profile;
            var run = profile.run;
            var result = profile.result;
            bool fighting = run != null && !waitingToContinue;
            entryPanel.SetActive(result == null && !fighting);
            combatPanel.SetActive(fighting);
            resultPanel.SetActive(result != null);
            enter.interactable = true;
            enter.GetComponentInChildren<Text>().text = waitingToContinue ? "继续本趟远征" : "进入远征";
            stock.text = "长期库存  ·  " + (profile.inventory.Any(p => p.Value > 0) ?
                string.Join("   ", profile.inventory.Where(p => p.Value > 0).Select(p => $"{game.Rules.ItemName(p.Key)} {p.Value}")) : "暂无物资");
            if (run != null)
            {
                var enemy = game.Enemy;
                if (run.health < previousHealth) heroPortrait.Flash();
                if (run.enemyHealth < previousEnemyHealth) enemyPortrait.Flash();
                previousHealth = run.health;
                previousEnemyHealth = run.enemyHealth;
                var stages = Enumerable.Range(0, game.Rules.rooms.Length).Select(i =>
                    (i < run.room || run.atGate ? "✓" : i == run.room ? "●" : "○") + $"{run.depth}-{i+1}");
                roomLabel.text = string.Join("   ", stages);
                heroLabel.text = $"破雾者    {run.health}/{profile.maxHealth}";
                string sequence = run.room == 4 ? "首领" : $"{run.enemyIndex + 1}/{enemy.count}";
                enemyLabel.text = $"{sequence}  {enemy.name}    {run.enemyHealth}/{enemy.health*run.depth}";
                Meter(heroMeter, run.health, profile.maxHealth);
                Meter(enemyMeter, run.enemyHealth, enemy.health*run.depth);
                feedback.text = game.Feedback;
            }
            if (result != null)
            {
                navigation.ShowExpedition();
                string title = result.kind == "defeat" ? "远征失败" : result.kind == "boss" ? "首领已击败" : "成功撤离";
                outcome.text = title + (result.kind == "defeat" ? "\n本趟战利品已失去" : "\n本趟战利品已存入长期库存");
                acknowledge.interactable = true;
                acknowledge.GetComponentInChildren<Text>().text = "回家";
            }
            lootTitle.text = result == null ? "远征背包" : result.kind == "defeat" ? "失去的物品" : "保留的物品";

            string[] values = { profile.maxHealth.ToString(), game.Attack.ToString(), game.Defense.ToString(),
                profile.critPercent + "%", profile.critDamagePercent + "%", profile.attackSpeed.ToString("0.##") + "/秒" };
            for (int i = 0; i < values.Length; i++) statValues[i].text = values[i];
            for (int i = 0; i < targets.Length; i++)
            {
                var offer = Array.Find(game.Rules.upgrades, o => o.target == targets[i]);
                upgradeButtons[i].interactable = game.CanBuy(offer);
                upgradeLabels[i].text = offer == null ? "未开放" : run != null ? "远征中锁定" :
                    $"{game.Rules.ItemName(offer.material)} {profile.inventory.GetValueOrDefault(offer.material)}/{offer.cost}   +{offer.amount}";
            }
            facilityStatus.text = buildingButtons.Count == 0 ? "设施尚未开放" : "藏身处设施";
            foreach (var pair in buildingButtons)
            {
                var offer = game.Rules.facilities[pair.Key];
                pair.Value.interactable = game.CanBuy(offer);
                pair.Value.GetComponentInChildren<Text>().text = $"{offer.target} Lv.{profile.facilities.GetValueOrDefault(pair.Key)}   {game.Rules.ItemName(offer.material)} ×{offer.cost}";
            }
            sound.interactable = music && music.clip;
            soundLabel.text = (music && music.clip) ? (profile.muted ? "背景音乐 · 关" : "背景音乐 · 开") : "暂无背景音乐";
            choices.Draw();
        }
        private static readonly System.Collections.Generic.Dictionary<string,int> Empty = new();
        private static void Meter(RectTransform rect, int value, int max)
        {
            rect.anchorMax = new Vector2(Mathf.Clamp01((float)value / max), 1);
        }
    }
}
