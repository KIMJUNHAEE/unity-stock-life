using UnityEngine;
using UnityEngine.EventSystems;

namespace StockGame
{
    /// <summary>마우스를 올렸을 때만 대상(이름표 등)을 보여 준다. 방의 상호작용 지점 이름표가 항상 떠 있지 않게 한다.</summary>
    public class HoverReveal : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [Tooltip("보였다 숨길 대상")] public GameObject target;

        void OnEnable() { if (target != null) target.SetActive(false); }

        public void OnPointerEnter(PointerEventData e) { if (target != null) target.SetActive(true); }

        public void OnPointerExit(PointerEventData e) { if (target != null) target.SetActive(false); }
    }
}
