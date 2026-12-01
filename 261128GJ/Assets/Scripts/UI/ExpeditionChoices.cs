using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using ExpeditionAnew.Core;
using ExpeditionAnew.Gameplay;

namespace ExpeditionAnew.UI
{
    public sealed partial class ExpeditionChoices : MonoBehaviour
    {
        private ExpeditionSession view;
        private ExpeditionGame game;
        private Font font;
        private Transform dialog, gear;
        private Button deeper, restart, bagTab, warehouseTab;
        private Text bagTabLabel, warehouseTabLabel;
        private Text date, entryTitle;
        private bool inWarehouse = true;
        private readonly List<GameObject> gearRows = new();
        private string gearSignature;
        private static readonly Color Paper = new(.96f,.94f,.89f), Card = new(.99f,.98f,.95f),
            Ink = new(.17f,.15f,.13f), Gold = new(.73f,.59f,.32f), Night = new(.11f,.12f,.14f);
        private static readonly string[] Slots = {"head","chest","legs","feet","weapon"};
        private static readonly string[] Names = {"头盔","胸甲","腿甲","靴子","武器"};

        public void Setup(ExpeditionSession session, ExpeditionGame model, Text clock, Button descend,
            Button backpack, Button warehouse, Text backpackLabel, Text warehouseLabel)
        {
            view = session;
            game = model;
            font = view.stock.font;
            date = clock;
            deeper = descend;
            bagTab = backpack;
            warehouseTab = warehouse;
            bagTabLabel = backpackLabel;
            warehouseTabLabel = warehouseLabel;
            var safe=view.transform.parent;
            foreach(var img in safe.GetComponentsInChildren<Image>(true))
                if(img.transform.IsChildOf(view.loot.transform) == false)
                    img.color = img.GetComponent<Button>() ? Gold : Card;
            safe.GetComponent<Image>().color=Paper;
            foreach(var t in safe.GetComponentsInChildren<Text>(true))
                if(!t.transform.IsChildOf(view.loot.transform)) t.color=Ink;
            view.heroMeter.GetComponent<Image>().color=new Color(.35f,.60f,.42f);
            view.enemyMeter.GetComponent<Image>().color=new Color(.72f,.30f,.24f);
            SetupSettings();
            entryTitle = view.entryPanel.transform.Find("Entry title").GetComponent<Text>();
            bagTab.onClick.AddListener(() => SelectTab(false));
            warehouseTab.onClick.AddListener(() => SelectTab(true));
            deeper.onClick.AddListener(() => view.Apply(game.Descend));
            SetRect(view.acknowledge.transform,0,.49f,165,56);
            restart=ButtonAt(view.resultPanel.transform,"重新开始远征",.50f,1,165,56,()=>{
                inWarehouse=false;view.Apply(()=>game.Acknowledge() && game.Enter());
            });
            var content=view.statValues[0].transform.parent.parent as RectTransform;
            content.sizeDelta+=Vector2.up*510;
            foreach(RectTransform child in content) child.anchoredPosition+=Vector2.down*510;
            gear=Panel(content,"装备装配",Card,0,1,8,480);
            dialog=Panel(safe,"详情遮罩",new Color(0,0,0,.75f),0,1,0,1);
            var rect=(RectTransform)dialog;rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;
            rect.offsetMin=rect.offsetMax=Vector2.zero;dialog.gameObject.SetActive(false);
            view.loot.OnItem=ShowItem;
            SetupDailyControls();
        }
        private void SelectTab(bool warehouse)
        {
            inWarehouse = warehouse;
            view.Redraw();
            view.loot.ScrollToTop();
        }

        public void OpenBag() => inWarehouse=false;
        public void Home() => inWarehouse=true;
        public void Draw()
        {
            var profile=game.Profile; var run=profile.run;
            deeper.gameObject.SetActive(!game.IsFormal && run?.atGate == true);
            view.extract.gameObject.SetActive(!game.IsFormal && run?.atGate == true);
            if(run!=null) deeper.GetComponentInChildren<Text>().text=$"进入 {run.depth+1}-1";
            restart.gameObject.SetActive(profile.result!=null);
            UpdateClock();
            entryTitle.text=$"破雾者   HP {profile.maxHealth}   攻 {game.Attack}   防 {game.Defense}";
            if(!string.IsNullOrEmpty(profile.lastOutcome)) entryTitle.text+="\n上趟远征  "+profile.lastOutcome;
            entryTitle.fontSize=20;
            DrawDailyControls();
            SetTabStyle(bagTab, bagTabLabel, !inWarehouse);
            SetTabStyle(warehouseTab, warehouseTabLabel, inWarehouse);
            var day = profile.daily?.day;
            bool inDailyWarehouse = game.IsFormal && day != null && !day.returned;
            warehouseTabLabel.text = game.IsFormal && !inDailyWarehouse ? "藏身处仓库" : "远征仓库";
            var bag = inWarehouse ? (inDailyWarehouse ? day.warehouse : profile.inventory) :
                run?.bag ?? profile.result?.items ?? EmptyInventory;
            long value=bag.Sum(p=>(long)p.Value*(game.Rules.catalog.TryGetValue(p.Key,out var item)?item.value:0));
            view.lootTitle.text = $"{bag.Values.Sum()} 件 · 价值 {value}";
            view.loot.Show(bag,game.Rules,inWarehouse?"仓库暂无物品":"本趟暂无战利品");
            view.stock.text=run==null?$"王国币  {profile.inventory.GetValueOrDefault("coin")}    黑晶矿  {profile.inventory.GetValueOrDefault("ore")}":
                $"本次收益  +{run.bag.Where(p=>p.Key!="potion").Sum(p=>(long)p.Value*(game.Rules.catalog.TryGetValue(p.Key,out var item)?item.value:0))}";
            if (game.IsFormal && run != null)
                view.stock.text += $"  ·  补给 {run.bag.GetValueOrDefault("potion")} 瓶";
            var signature=string.Join(",",profile.equipped.Values) + (game.IsFormal ? "|正式|" : "|教程|") +"|"+string.Join(",",profile.inventory.Where(p=>game.Rules.catalog.TryGetValue(p.Key,out var i)&&i.slot!=null).Select(p=>p.Key+":"+p.Value));
            if(signature!=gearSignature){gearSignature=signature;BuildGear();}
        }
        private static void SetTabStyle(Button tab, Text label, bool active)
        {
            tab.image.color = active ? Night : Paper;
            label.color = active ? Gold : Ink;
        }

        private void SetupSettings()
        {
            var page=view.sound.transform.parent;
            SetRect(view.sound.transform,.06f,.94f,90,54);
            var parent=Panel(page,"音乐音量",Card,.06f,.94f,154,60);
            Label(parent,"音乐音量",0,.30f,0,60,18);
            var track=Panel(parent,"音量轨道",Night,.31f,.95f,22,16);
            var slider=track.gameObject.AddComponent<Slider>();
            var handle=Panel(track,"滑块",Gold,0,0,-8,32) as RectTransform;
            handle.sizeDelta=new Vector2(20,32);
            slider.handleRect=handle;
            slider.targetGraphic=handle.GetComponent<Image>();
            slider.SetValueWithoutNotify(Mathf.Clamp01(game.Profile.musicVolume));
            slider.onValueChanged.AddListener(view.SetVolume);
            void Preference(string name,int y,Func<bool> read,Action<bool> write)
            {
                Text caption=null;
                var button=ButtonAt(page,name,.06f,.94f,y,48,()=>view.Apply(()=>{
                    write(!read());
                    caption.text=name+(read()?" · 开":" · 关");
                    return true;
                }));
                caption=button.GetComponentInChildren<Text>();
                caption.text=name+(read()?" · 开":" · 关");
            }
            Preference("音效",224,()=>game.Profile.soundEffects,on=>game.Profile.soundEffects=on);
            Preference("震动",282,()=>game.Profile.vibration,on=>game.Profile.vibration=on);
            Label(page,"存档位置 · 本机     |     自动保存",.06f,.94f,342,42,17);
            SetRect(page.GetComponentsInChildren<Button>(true).First(b=>b.name=="返回远征").transform,.06f,.94f,400,54);
            Label(page,"v"+Application.version+" · 示意稿",.06f,.94f,466,36,15);
        }
        private long displayedMinute=-1;
        private void Update() => UpdateClock();
        private void UpdateClock()
        {
            var now=DateTime.Now;
            long minute=now.Ticks/TimeSpan.TicksPerMinute;
            if(!date || minute==displayedMinute) return;
            displayedMinute=minute;
            date.text=$"{now:HH:mm}\n{now.Month}月{now.Day}日 周{"日一二三四五六"[(int)now.DayOfWeek]}";
        }
        private void BuildGear()
        {
            foreach(var o in gearRows){o.SetActive(false);Destroy(o);}gearRows.Clear();
            void Keep(Component c)=>gearRows.Add(c.gameObject);
            Keep(Label(gear,"装备装配     战力 "+game.Power,0,1,0,44,24));
            Keep(Label(gear,"破雾者",.34f,.65f,75,65,22));
            for(int i=0;i<Slots.Length;i++){
                string slot=Slots[i]; bool left=i<2;
                string id=game.Profile.equipped.GetValueOrDefault(slot);
                Keep(ButtonAt(gear,Names[i]+" · "+(id==null?"空":game.Rules.ItemName(id)),left?0:.64f,left?.36f:1,
                    50+(left?i:i-2)*44,42,()=>{if(id!=null) view.Apply(()=>game.Unequip(slot));}));
            }
            Keep(Label(gear,"仓库装备 · 按战力排序",0,1,190,38,19));
            int n=0;
            foreach(var p in game.Profile.inventory.Where(p=>p.Value>0 && game.Rules.catalog.TryGetValue(p.Key,out var i)&&i.slot!=null)
                .OrderByDescending(p=>game.Rules.catalog[p.Key].value).ThenBy(p=>p.Key)){
                var id=p.Key;int col=n%2;
                Keep(ButtonAt(gear,game.Rules.ItemName(id)+"  "+game.Rules.catalog[id].value,col*.50f,(col+1)*.50f,232+n/2*48,44,()=>Compare(id)));n++;
            }
        }
        private Transform Sheet(string title, int height = 350)
        {
            foreach(Transform child in dialog){child.gameObject.SetActive(false);Destroy(child.gameObject);}
            dialog.gameObject.SetActive(true);dialog.SetAsLastSibling();
            var panel=Panel(dialog,title,Card,.05f,.95f,0,height);
            var r=(RectTransform)panel;r.anchorMin=new Vector2(.05f,.5f);r.anchorMax=new Vector2(.95f,.5f);r.anchoredPosition=Vector2.zero;
            Label(panel,title,0,1,8,52,26);
            return panel;
        }
        private void Close()=>dialog.gameObject.SetActive(false);
        private void ShowItem(string id,int quantity)
        {
            if(!game.Rules.catalog.TryGetValue(id,out var i)) return;
            var p=Sheet(i.name);
            p.GetComponent<Image>().color=Night;
            p.GetComponentInChildren<Text>().color=Paper;
            var icon=Panel(p,"物品图标",LootGrid.Tint(i.rarity),.31f,.69f,54,88);
            Label(icon,string.IsNullOrEmpty(i.glyph)?i.name:i.glyph,0,1,0,88,48).color=Paper;
            Label(p,Rarity(i.rarity),.69f,.97f,54,32,16).color=Gold;
            void Field(string key,string value,int row,int col)
            {
                var cell=Panel(p,key,new Color(.17f,.19f,.22f),col*.48f+.02f,col*.48f+.50f,148+row*30,29);
                var label=Label(cell,key,0,.35f,0,29,15);
                label.alignment=TextAnchor.MiddleLeft;label.color=Paper;
                var content=Label(cell,value,.35f,1,0,29,16);
                content.alignment=TextAnchor.MiddleRight;content.color=Gold;
            }
            Field("名称",i.name,0,0); Field("价值",i.value.ToString(),0,1);
            Field("堆叠",quantity.ToString(),1,0); Field("稀有度",Rarity(i.rarity),1,1);
            Field("类型",i.type,2,0); Field("总价值",((long)i.value*quantity).ToString(),2,1);
            var description = i.healing > 0 ? $"{i.description} 恢复 {i.healing} 点生命。" : i.description;
            Label(p,description,.04f,.96f,241,38,16).color=Paper;
            if (game.IsFormal && inWarehouse && game.Profile.daily.day?.returned != false &&
                id != "coin" && game.AvailableInventory(id) > 0)
            {
                ButtonAt(p,$"卖出 1 件 · {i.value} 币",.04f,.55f,282,49,() => {
                    view.Apply(() => game.Sell(id));
                    Close();
                });
                ButtonAt(p,"关闭",.57f,.96f,282,49,Close);
            }
            else ButtonAt(p,"关闭",.18f,.82f,282,49,Close);
        }
        private static string Rarity(string id)=>id switch {"rare"=>"稀有","uncommon"=>"精良","epic"=>"史诗","legend"=>"传说",_=>"普通"};
        private void Compare(string id)
        {
            var i=game.Rules.catalog[id];var old=game.Profile.equipped.GetValueOrDefault(i.slot);
            var prior=old==null?null:game.Rules.catalog[old];
            var p=Sheet("装备对比");
            string Stats(ExpeditionRules.Item x)=>x==null?"空\n—":$"{x.name}\n攻 {x.atk}   防 {x.def}\n价值 {x.value}";
            Label(p,Stats(prior),0,.49f,63,120,18);Label(p,Stats(i),.51f,1,63,120,18);
            int gain=i.value-(prior?.value??0);
            Label(p,$"战力 {game.Power} → {game.Power+gain}  ({gain:+#;-#;0})",0,1,188,55,22);
            var left=ButtonAt(p,gain<0?"不换了":"放弃",0,.49f,275,55,Close);
            var wear=ButtonAt(p,old==null?"穿戴":"替换穿戴",.50f,1,275,55,()=>{view.Apply(()=>game.Equip(id));Close();});
            (gain<0?wear:left).image.color=Paper;
            wear.interactable = game.CanPrepare && game.AvailableInventory(id) > 0;
        }
        private static void SetRect(Transform t,float left,float right,float top,float height)
        {
            var r=(RectTransform)t;r.anchorMin=new Vector2(left,1);r.anchorMax=new Vector2(right,1);
            r.offsetMin=new Vector2(4,-top-height);r.offsetMax=new Vector2(-4,-top);
        }
        private static Transform Panel(Transform parent,string name,Color color,float l,float r,float top,float h)
        {
            var g=new GameObject(name,typeof(RectTransform),typeof(Image));g.transform.SetParent(parent,false);
            g.GetComponent<Image>().color=color;SetRect(g.transform,l,r,top,h);return g.transform;
        }
        private Text Label(Transform parent,string value,float l,float r,float top,float h,int size)
        {
            var g=new GameObject(value,typeof(RectTransform),typeof(Text));g.transform.SetParent(parent,false);
            SetRect(g.transform,l,r,top,h);var t=g.GetComponent<Text>();t.text=value;t.color=Ink;t.font=font;
            t.fontSize=size;t.resizeTextForBestFit=true;t.resizeTextMinSize=12;t.resizeTextMaxSize=size;
            t.alignment=TextAnchor.MiddleCenter;t.raycastTarget=false;return t;
        }
        private Button ButtonAt(Transform parent,string value,float l,float r,float y,float h,Action click)
        {
            var p=Panel(parent,value,Gold,l,r,y,h);var b=p.gameObject.AddComponent<Button>();b.targetGraphic=p.GetComponent<Image>();
            Label(p,value,0,1,0,h,18);b.onClick.AddListener(()=>click());return b;
        }
    }
}
