using UnityEngine;
using UnityEngine.UI;

namespace StockGame
{
    /// <summary>0~1 값으로 막대 길이를 바꾼다. Image 가 스프라이트 있는 Filled 면 fillAmount, 아니면 RectTransform 가로 비율.
    /// (스프라이트 없는 Image 는 Filled 를 무시하고 전체를 그리므로 비율 방식으로 처리한다)</summary>
    public class BindFill : BindBase
    {
        public string key;
        Image img;
        RectTransform rt;

        void Awake() { img = GetComponent<Image>(); rt = (RectTransform)transform; }

        void LateUpdate()
        {
            if (!Live || string.IsNullOrEmpty(key)) return;
            float v = Mathf.Clamp01(Src.Value(key, Context));
            if (img != null && img.type == Image.Type.Filled && img.sprite != null) img.fillAmount = v;
            else
            {
                var max = rt.anchorMax;
                if (!Mathf.Approximately(max.x, v)) { max.x = v; rt.anchorMax = max; }
            }
        }
    }
}
