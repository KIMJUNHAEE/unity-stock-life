using UnityEngine;
using UnityEngine.UI;

namespace StockGame
{
    /// <summary>
    /// 방 배치: 그림 속 실제 내용(투명 여백 제외)의 아래 가운데를 바닥 기준점(foot)에 맞추고, 내용 높이를 정해진 크기로 맞춘다.
    /// 가구 그림마다 여백이 달라도 같은 자리에 같은 비율로 놓인다.
    /// 가구는 GameConfig ▸ 가구 ▸ 그림 내용 영역·방에서 보일 높이를 쓰고, 그 밖의 그림은 contentRect·height 를 쓴다.
    /// foot 은 부모 왼쪽 위 기준 (x 오른쪽, y 아래).
    /// </summary>
    [RequireComponent(typeof(Image))]
    public class PropFit : MonoBehaviour
    {
        [Tooltip("내용의 아래 가운데가 놓일 점 (부모 왼쪽 위 기준, y 는 아래로)")] public Vector2 foot = new Vector2(300, 900);
        [Tooltip("기본 내용 높이 (가구 설정에 높이가 없을 때)")] public float height = 200;
        [Tooltip("가구가 아닌 그림의 내용 영역 (UV, 왼쪽 아래 원점)")] public Rect contentRect = new Rect(0, 0, 1, 1);

        Image img;
        Sprite last;
        Vector2 lastFoot;
        float lastHeight;

        void Awake() { img = GetComponent<Image>(); }

        void LateUpdate()
        {
            if (img == null) img = GetComponent<Image>();
            var s = img.sprite;
            if (s == null || (s == last && foot == lastFoot && height == lastHeight)) return;
            last = s; lastFoot = foot; lastHeight = height;
            Apply(s);
        }

        public void Apply(Sprite s)
        {
            if (s == null) return;
            if (img == null) img = GetComponent<Image>();
            Rect cr = contentRect;
            float h = height;
            var cfg = GameConfig.Instance;
            if (cfg != null)
                foreach (var it in cfg.shop.items)
                    if (it != null && it.image == s)
                    {
                        var r = Rect.MinMaxRect(it.contentMin.x, it.contentMin.y, it.contentMax.x, it.contentMax.y);
                        if (r.width > 0 && r.height > 0) cr = r;
                        if (it.roomHeight > 0) h = it.roomHeight;
                        break;
                    }
            float tw = s.rect.width, th = s.rect.height;
            float aspect = (cr.width * tw) / Mathf.Max(1f, cr.height * th);
            float ch = h, cw = h * aspect;
            float fw = cw / Mathf.Max(0.01f, cr.width), fh = ch / Mathf.Max(0.01f, cr.height);
            float left = foot.x - cw / 2f - cr.x * fw;
            float bottom = foot.y + cr.y * fh;   // 아래쪽 여백만큼 더 내려간다
            float top = bottom - fh;
            var rt = (RectTransform)transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(left, -top);
            rt.sizeDelta = new Vector2(fw, fh);
            img.preserveAspect = false;
        }
    }
}
