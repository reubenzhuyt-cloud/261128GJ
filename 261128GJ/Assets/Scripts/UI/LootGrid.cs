using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using ExpeditionAnew.Core;

namespace ExpeditionAnew.UI
{
    public sealed class LootGrid : MonoBehaviour
    {
        [SerializeField] public GridLayoutGroup grid;
        [SerializeField] public Text tile;
        [SerializeField] public Text empty;
        public System.Action<string,int> OnItem;

        public void ScrollToTop()
        {
            var scroll = grid.GetComponentInParent<PageScrollRect>(true);
            Canvas.ForceUpdateCanvases();
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1f;
        }

        private sealed class Slot
        {
            public Button button;
            public Text glyph, price, quantity;
            public string id;
            public int count;
        }
        private readonly List<Slot> slots = new();
        private int used;
        public int OccupiedCount => used;
        private static readonly Color Vacant = new(.13f,.15f,.17f);

        private Text CellLabel(Transform parent, TextAnchor align, int size)
        {
            var label=Instantiate(tile,parent);
            label.gameObject.SetActive(true);
            label.alignment=align; label.fontSize=size; label.raycastTarget=false;
            var rect=label.rectTransform;rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;
            rect.offsetMin=new Vector2(4,3);rect.offsetMax=new Vector2(-4,-3);
            return label;
        }

        private Slot GetSlot(int index)
        {
            if(index<slots.Count) return slots[index];
            var node=new GameObject("物品格",typeof(RectTransform),typeof(Image),typeof(Button));
            node.transform.SetParent(grid.transform,false);
            var slot=new Slot {button=node.GetComponent<Button>(),glyph=CellLabel(node.transform,TextAnchor.MiddleCenter,24),
                price=CellLabel(node.transform,TextAnchor.UpperLeft,13),quantity=CellLabel(node.transform,TextAnchor.LowerRight,15)};
            slot.button.targetGraphic=node.GetComponent<Image>();
            slot.button.onClick.AddListener(()=>{if(slot.count>0) OnItem?.Invoke(slot.id,slot.count);});
            slots.Add(slot);
            return slot;
        }
        internal static Color Tint(string rarity)=>rarity switch {
            "uncommon"=>new Color(.17f,.27f,.22f), "rare"=>new Color(.15f,.24f,.34f),
            "epic"=>new Color(.23f,.16f,.32f), "legend"=>new Color(.31f,.21f,.09f), _=>new Color(.17f,.19f,.22f)
        };
        public void Show(Dictionary<string,int> items, ExpeditionRules rules, string emptyMessage)
        {
            used=0;
            foreach(var pair in items)
            {
                if(pair.Value<=0) continue;
                var slot=GetSlot(used++); slot.button.gameObject.SetActive(true);
                rules.catalog.TryGetValue(pair.Key,out var def);
                slot.id=pair.Key;slot.count=pair.Value;slot.glyph.text=def?.glyph??pair.Key;
                slot.price.text=def?.value.ToString()??"";slot.quantity.text=pair.Value>1?pair.Value.ToString():"";
                slot.button.image.color=Tint(def?.rarity);
            }
            empty.gameObject.SetActive(used==0); empty.text=emptyMessage;
            Arrange();
        }

        private void LateUpdate()=>Arrange();
        private void Arrange()
        {
            var rect=(RectTransform)grid.transform;
            int columns = Mathf.Max(1, grid.constraintCount);
            var spacing = grid.spacing;
            float width = (rect.rect.width - grid.padding.horizontal - spacing.x * (columns - 1)) / columns;
            if (width < 8) return;
            grid.cellSize = new Vector2(width, width);
            float height = ((RectTransform)rect.parent).rect.height - grid.padding.vertical;
            int rows = Mathf.FloorToInt(Mathf.Max(0, height + spacing.y) / (width + spacing.y));
            int visible = Mathf.Max(used, columns * rows);
            for(int i=used;i<visible;i++)
            {
                var slot=GetSlot(i);slot.button.gameObject.SetActive(true);
                slot.count=0;slot.id=null;slot.glyph.text=slot.price.text=slot.quantity.text="";
                slot.button.image.color=Vacant;
            }
            for(int i=visible;i<slots.Count;i++)slots[i].button.gameObject.SetActive(false);
        }
    }
}
