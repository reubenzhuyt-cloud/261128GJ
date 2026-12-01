using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using ExpeditionAnew.Core;
using ExpeditionAnew.Gameplay;

namespace ExpeditionAnew.UI
{
    public sealed partial class ExpeditionChoices
    {
        private static readonly Dictionary<string, int> EmptyInventory = new();
        private static readonly string[] Pickups = { "均衡", "价值优先", "材料优先", "装备优先", "收集品优先" };
        private Button finishTutorial, endPractice, practice, entryPolicy, entryReports, battlePolicy, battleReports;
        private Text dailyInfo;

        private void SetupDailyControls()
        {
            var entry = view.entryPanel.transform;
            var battle = view.combatPanel.transform;
            finishTutorial = ButtonAt(entry, "完成教程", .18f, .82f, 174, 34, ConfirmTutorial);
            endPractice = ButtonAt(battle, "结束练习", .48f, .98f, 224, 52, () => view.Apply(game.FinishTutorialRun));
            practice = ButtonAt(battle, "完成教程", .02f, .48f, 224, 52, ConfirmTutorial);
            dailyInfo = Label(entry, "", .04f, .96f, 75, 86, 19);
            entryPolicy = ButtonAt(entry, "远征策略与补给", .02f, .50f, 168, 39, OpenPolicy);
            entryReports = ButtonAt(entry, "远征战报", .50f, .98f, 168, 39, OpenReports);
            battlePolicy = ButtonAt(battle, "远征策略", .02f, .50f, 224, 52, OpenPolicy);
            battleReports = ButtonAt(battle, "远征战报", .50f, .98f, 224, 52, OpenReports);
        }

        private void DrawDailyControls()
        {
            bool formal = game.IsFormal;
            bool atGate = game.Profile.run?.atGate == true;
            finishTutorial.gameObject.SetActive(!formal);
            practice.gameObject.SetActive(!formal && !atGate);
            endPractice.gameObject.SetActive(!formal && !atGate);
            entryPolicy.gameObject.SetActive(formal);
            entryReports.gameObject.SetActive(formal);
            battlePolicy.gameObject.SetActive(formal);
            battleReports.gameObject.SetActive(formal);
            dailyInfo.gameObject.SetActive(formal);
            if (!formal) return;

            var day = game.Profile.daily.day;
            dailyInfo.text = game.ClockWentBack(view.LocalClock()) ? "本地时间早于上次记录，收益计算已暂停" :
                day?.returned == true ? $"已归途 · 自动入仓 {day.received.Values.Sum()} 件" :
                "本地时间 08:00 自动出发 · 18:00 归途";
            if (game.Profile.run != null)
            {
                var caption = battlePolicy.GetComponentInChildren<Text>();
                caption.text = $"{game.Rules.daily.presets[game.Profile.daily.preset].name} · 改策略";
            }
        }

        private void ConfirmTutorial()
        {
            var panel = Sheet("开始正式远征");
            Label(panel, "按本地时间 08:00 自动出发，18:00 归途。\n角色会在每层首领战后自行决定是否撤离。", .06f, .94f, 62, 120, 22);
            ButtonAt(panel, "继续教程", .04f, .49f, 275, 53, Close);
            ButtonAt(panel, "进入正式远征", .51f, .96f, 275, 53, () =>
            {
                view.Apply(() => game.FinishTutorial(view.LocalClock()));
                if (game.Profile.run != null) OpenBag();
                Close();
                view.Redraw();
            });
        }

        private void OpenPolicy()
        {
            if (!game.IsFormal) return;
            var panel = Sheet("远征策略", 610);
            for (int i = 0; i < game.Rules.daily.presets.Length; i++)
            {
                int preset = i;
                var button = ButtonAt(panel, game.Rules.daily.presets[i].name, i / 3f, (i + 1) / 3f,
                    57, 42, () =>
                    {
                        view.Apply(() => game.ChangePreset(preset, view.LocalClock()));
                        OpenPolicy();
                    });
                if (i != game.Profile.daily.preset) button.image.color = Paper;
            }

            int depth = game.TargetDepth;
            int retreat = game.RetreatHealth;
            int medicine = game.MedicineHealth;
            int pickup = game.Profile.daily.pickupPriority;
            int spare = game.SpareGearCount;
            int potion = game.PotionsPerRun;
            bool Apply() => game.ChangePolicy(depth, retreat, medicine, pickup, spare, view.LocalClock());
            void Row(int y, string name, Func<string> value, Action<int> change)
            {
                var caption = Label(panel, "", .03f, .68f, y, 41, 18);
                caption.text = $"{name}  {value()}";
                void Adjust(int step)
                {
                    change(step);
                    caption.text = $"{name}  {value()}";
                }
                ButtonAt(panel, "−", .69f, .82f, y, 41, () => Adjust(-1));
                ButtonAt(panel, "+", .83f, .96f, y, 41, () => Adjust(1));
            }
            Row(112, "目标层数", () => $"{depth} 层", s => depth = Mathf.Clamp(depth + s, 1, 20));
            Row(161, "撤离血量线", () => $"{retreat}%", s => retreat = Mathf.Clamp(retreat + s * 5, 10, 90));
            Row(210, "自动喝药线", () => $"{medicine}%", s => medicine = Mathf.Clamp(medicine + s * 5, 10, 90));
            Row(259, "拾取偏好", () => Pickups[pickup], s => pickup = (pickup + s + Pickups.Length) % Pickups.Length);
            Row(308, "次日备用装备", () => $"{spare} 件", s => spare = Mathf.Clamp(spare + s, 0, 5));
            Row(357, "次日每趟补给", () => $"{potion} 瓶", s => potion = Mathf.Clamp(potion + s, 0, game.Rules.daily.bagCapacity));
            Label(panel, "保存后立即影响当前趟的后续判断。携带配置于次日出发生效。", .06f, .94f, 405, 53, 17);
            var buy = ButtonAt(panel, $"购买生命泉 · {game.Rules.daily.potionPrice} 币", .04f, .96f, 464, 42, () =>
            {
                view.Apply(game.BuyPotion);
                OpenPolicy();
            });
            buy.interactable = game.Profile.inventory.GetValueOrDefault("coin") >= game.Rules.daily.potionPrice;
            ButtonAt(panel, "关闭", .04f, .49f, 533, 49, Close);
            ButtonAt(panel, "保存", .51f, .96f, 533, 49, () =>
            {
                view.Apply(() => Apply() && game.SetPotionLoad(potion));
                Close();
            });
        }

        public void OpenReports() => ShowReports(0);

        private void ShowReports(int page, bool previous = false)
        {
            var panel = Sheet("远征战报", 590);
            var state = game.Profile.daily;
            var day = previous ? state?.previousDay : state?.day;
            bool hasPrevious = state?.previousDay?.reports.Count > 0;
            var reports = day?.reports;
            if (reports == null || reports.Count == 0)
            {
                Label(panel, "首趟结算后显示战报", .05f, .95f, 100, 86, 22);
                if (hasPrevious && !previous)
                    ButtonAt(panel, "上一日战报", .12f, .88f, 210, 49, () => ShowReports(0, true));
                ButtonAt(panel, "关闭", .24f, .76f, 504, 49, Close);
                return;
            }

            var items = day.returned ? day.received : day.warehouse;
            int escapes = reports.Count(x => x.kind == "extracted");
            int failures = reports.Count(x => x.kind == "defeat");
            int cutoffs = reports.Count - escapes - failures;
            string destination = day.returned ? "已入藏身处仓库" : "暂存远征仓库";
            Label(panel, $"{reports.Count} 趟 · 撤离 {escapes} · 失败 {failures} · 归途 {cutoffs}\n" +
                $"{destination} {items.Values.Sum()} 件 · 满仓丢弃 {day.discardedItems} 件", .03f, .97f, 53, 67, 18);

            const int perPage = 5;
            int pageCount = (reports.Count + perPage - 1) / perPage;
            for (int i = 0; i < perPage; i++)
            {
                int index = reports.Count - 1 - page * perPage - i;
                if (index < 0) break;
                var report = reports[index];
                var finish = new DateTime(report.finishedAt, DateTimeKind.Utc).ToLocalTime();
                int y = 132 + i * 69;
                ButtonAt(panel, $"{finish:HH:mm:ss}  ·  {report.depth}-{report.room + 1}\n{report.reason}",
                    .04f, .96f, y, 61, () => ShowReport(report, page, previous));
            }
            if (page > 0) ButtonAt(panel, "上一页", .02f, .29f, 495, 48, () => ShowReports(page - 1, previous));
            ButtonAt(panel, $"关闭 · {page+1}/{pageCount}", .31f, .69f, 495, 48, Close);
            if (page + 1 < pageCount) ButtonAt(panel, "下一页", .71f, .98f, 495, 48, () => ShowReports(page + 1, previous));
            var representative = reports.FirstOrDefault(x => x.moments?.Count > 0);
            if (representative != null)
                ButtonAt(panel, "代表性远征", .04f, .5f, 550, 31, () => ShowMoment(representative, 0, page, previous));
            if (previous || hasPrevious)
                ButtonAt(panel, previous ? "当日战报" : "上一日战报", .52f, .96f, 550, 31,
                    () => ShowReports(0, !previous));
        }

        private void ShowReport(ExpeditionReport report, int page, bool previous)
        {
            var panel = Sheet($"第 {report.depth}-{report.room + 1} 房间", 530);
            string items = report.items.Count == 0 ? "无" : string.Join("、",
                report.items.Select(x => $"{game.Rules.ItemName(x.Key)} ×{x.Value}"));
            string lost = report.lostGear == null ? "无" : game.Rules.ItemName(report.lostGear);
            string purpose = report.kind == "extracted" ? "撤离时背包" : "本趟失去";
            Label(panel, $"{report.reason}\n\n{purpose}\n{items}\n\n损失装备 · {lost}", .06f, .94f, 58, 350, 19);
            ButtonAt(panel, "返回战报", .16f, .84f, 435, 51, () => ShowReports(page, previous));
        }

        private void ShowMoment(ExpeditionReport report, int frame, int page, bool previous)
        {
            var panel = Sheet("代表性远征");
            Label(panel, report.moments[frame], .05f, .95f, 75, 140, 23);
            string caption = $"{frame + 1} / {report.moments.Count}";
            Label(panel, caption, .10f, .90f, 222, 36, 17);
            if (frame > 0)
                ButtonAt(panel, "上一步", .02f, .30f, 271, 49, () => ShowMoment(report, frame - 1, page, previous));
            ButtonAt(panel, "战报", .32f, .68f, 271, 49, () => ShowReports(page, previous));
            if (frame + 1 < report.moments.Count)
                ButtonAt(panel, "下一步", .70f, .98f, 271, 49, () => ShowMoment(report, frame + 1, page, previous));
        }
    }
}
