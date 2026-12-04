using UnityEngine;
using UnityEngine.UI;

namespace StockGame
{
    /// <summary>버튼을 누르면 행동 이름을 화면 컨트롤러에 알린다.</summary>
    [RequireComponent(typeof(Button))]
    public class BindButton : BindBase
    {
        [Tooltip("누르면 실행할 행동")] public string action;
        [Tooltip("이 값이 거짓이면 비활성 (비우면 항상 활성)")] public string enableKey;
        Button b;

        void Awake()
        {
            b = GetComponent<Button>();
            b.onClick.AddListener(OnClick);
        }

        void OnClick()
        {
            if (Src == null || string.IsNullOrEmpty(action)) return;
            UiSound(action);
            Src.Act(action, Context);
        }

        /// <summary>행동 이름으로 공용 UI 소리를 고른다 (열기 SND-005 · 닫기 SND-006 · 그 밖 선택 SND-004).
        /// 행동이 더 구체적인 소리(성공·실패·알바 판정)를 내면 같은 프레임의 선택음은 생략된다.</summary>
        static void UiSound(string a)
        {
            if (a.StartsWith("open") || a == "menu" || a == "settings" || a == "condition" || a == "pause_settings" || a == "schedule" || a.EndsWith("_open"))
                SoundManager.Play("ui_open");
            else if (a == "close" || a == "back" || a == "cancel" || a == "minimize" || a.EndsWith("_close") || a.StartsWith("close"))
                SoundManager.Play("ui_close");
            else SoundManager.Click();
        }

        void LateUpdate()
        {
            if (!Live || string.IsNullOrEmpty(enableKey)) return;
            bool on = Src.Flag(enableKey, Context);
            if (b.interactable != on) b.interactable = on;
        }
    }
}
