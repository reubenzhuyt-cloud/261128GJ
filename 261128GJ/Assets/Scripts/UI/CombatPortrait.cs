using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    // Small original pixel silhouettes rendered with the canvas, including at fractional scales.
    public sealed class CombatPortrait : MaskableGraphic
    {
        private static readonly string[] Traveler = {
            "   aaa   ", "  aaaaa  ", "  abbba  ", "  abcca  ",
            "   bbb   ", "  aaaaa c", " aaabaacc", " aabbaa c", "  bb bb  "
        };
        private static readonly string[] Shadow = {
            " a     a ", " aa   aa ", " aaaaaaa ", " aacacaa ",
            "  aaaaa  ", "  abbba  ", " abbbbba ", "aabbbbbaa", " aa   aa "
        };
        private bool enemy;
        private float flashUntil;

        public static CombatPortrait Attach(Text label, bool enemy)
        {
            var anchor = label.rectTransform;
            anchor.offsetMin += Vector2.right * 42;
            var node = new GameObject("Portrait", typeof(RectTransform));
            var rect = (RectTransform)node.transform;
            rect.SetParent(anchor, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
            rect.sizeDelta = new Vector2(36, 36);
            rect.anchoredPosition = new Vector2(-23, 0);
            var portrait = node.AddComponent<CombatPortrait>();
            portrait.raycastTarget = false;
            portrait.enemy = enemy;
            return portrait;
        }

        public void Flash()
        {
            flashUntil = Time.unscaledTime + .16f;
            SetVerticesDirty();
        }

        private void Update()
        {
            if (flashUntil > 0 && Time.unscaledTime >= flashUntil)
            {
                flashUntil = 0;
                SetVerticesDirty();
            }
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var pixels = enemy ? Shadow : Traveler;
            Rect rect = rectTransform.rect;
            float unit = rect.width / 9;
            for (int row = 0; row < pixels.Length; row++)
            for (int col = 0; col < pixels[row].Length; col++)
            {
                char px = pixels[row][col];
                if (px == ' ') continue;
                Color ink = px == 'c' ? new Color(1,.86f,.57f) : px == 'b' ? new Color(.40f,.49f,.52f) :
                    enemy ? new Color(.74f,.49f,.69f) : new Color(.56f,.84f,.72f);
                if (flashUntil > Time.unscaledTime) ink = Color.Lerp(ink, Color.white, .75f);
                float x = rect.xMin + col * unit, y = rect.yMax - row * unit;
                int i = mesh.currentVertCount;
                mesh.AddVert(new Vector3(x,y), ink, Vector2.zero);
                mesh.AddVert(new Vector3(x+unit,y), ink, Vector2.zero);
                mesh.AddVert(new Vector3(x+unit,y-unit), ink, Vector2.zero);
                mesh.AddVert(new Vector3(x,y-unit), ink, Vector2.zero);
                mesh.AddTriangle(i,i+1,i+2);
                mesh.AddTriangle(i,i+2,i+3);
            }
        }
    }
}
