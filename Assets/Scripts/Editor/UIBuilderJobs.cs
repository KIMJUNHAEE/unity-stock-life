using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace StockGame.EditorTools
{
    /// <summary>배달·과외 알바 화면 (하루 플레이 상세 설계 3장). 이미 있으면 다시 만들지 않는다.</summary>
    public static partial class UIBuilder
    {
        static void JobIntro(Transform screen, string prefix, string titleKey, string howtoKey, string infoKey)
        {
            Panel(screen, "Intro", 460, 200, 1000, 620);
            var intro = FindDeep(screen, "Intro");
            Show(intro.gameObject, "intro");
            Show(FindDeep(screen, "Intro_Shadow").gameObject, "intro");
            Txt(intro, "Title", 44, 34, 912, 52, "알바", 34, TextC, TextAnchor.MiddleLeft, true, titleKey);
            Txt(intro, "Howto", 44, 104, 912, 220, "", 22, TextC, TextAnchor.UpperLeft, false, howtoKey);
            Txt(intro, "Info", 44, 340, 912, 64, "", 20, Dim, TextAnchor.UpperLeft, false, infoKey);
            Btn(intro, "Btn_Start", 44, 520, 440, 64, "근무 시작", "start", Kind.Primary, 24);
            Btn(intro, "Btn_Back", 516, 520, 440, 64, "다른 알바 고르기", "back", Kind.Normal, 22);
        }

        static void JobResult(Transform screen, string firstKey, string firstLabel)
        {
            Panel(screen, "Result", 560, 210, 800, 600);
            var res = FindDeep(screen, "Result");
            Show(res.gameObject, "result");
            Show(FindDeep(screen, "Result_Shadow").gameObject, "result");
            Txt(res, "Title", 40, 30, 720, 50, "근무 결과", 32, TextC, TextAnchor.MiddleLeft, true);
            string[] labels = { firstLabel, "기본급", "보너스", "받은 금액" };
            string[] keys = { firstKey, "r_base", "r_bonus", "r_total" };
            for (int i = 0; i < 4; i++)
            {
                Txt(res, "L" + i, 40, 110 + i * 54, 300, 40, labels[i], 22, Dim, TextAnchor.MiddleLeft);
                Txt(res, "V" + i, 300, 110 + i * 54, 460, 40, "", 23, TextC, TextAnchor.MiddleRight, i == 3, keys[i]);
            }
            Txt(res, "Note", 40, 340, 720, 60, "", 20, Dim, TextAnchor.UpperLeft, false, "r_note");
            Btn(res, "Btn_Done", 40, 500, 720, 64, "저녁으로", "done", Kind.Primary, 24);
        }

        static Transform JobTopBar(Transform playing, string timeKey, string fracKey, string colorKey, string statsKey)
        {
            Panel(playing, "TopBar", 40, 24, 1840, 70);
            var bar = FindDeep(playing, "TopBar");
            Txt(bar, "Time", 24, 0, 280, 70, "남은 시간", 24, TextC, TextAnchor.MiddleLeft, true, timeKey);
            var track = Box(bar, "TimeBar", 310, 26, 760, 18, P("grid", new Color(0.86f, 0.88f, 0.93f)), true, 4f);
            var fill = New("Fill", track.transform);
            Stretch(fill, 0, 0, 0, 0);
            var fi = fill.AddComponent<Image>();
            fi.sprite = rounded; fi.type = Image.Type.Sliced; fi.pixelsPerUnitMultiplier = 4f; fi.raycastTarget = false;
            fill.AddComponent<BindFill>().key = fracKey;
            fill.AddComponent<BindImage>().colorKey = colorKey;
            Txt(bar, "Stats", 1100, 0, 540, 70, "", 21, TextC, TextAnchor.MiddleRight, false, statsKey);
            Btn(bar, "Btn_Quit", 1664, 13, 152, 44, "그만두기", "quit", Kind.Normal, 18);
            return bar;
        }

        public static bool AddDeliveryScreen(Transform ui, GameRoot gr, DeliveryJobCfg cfg)
        {
            if (ui == null || FindDeep(ui, "Screen_Delivery") != null) return false;
            var screen = Full(ui, "Screen_Delivery");
            var bg = AddImage(screen, P("bg", new Color(0.95f, 0.96f, 0.99f)), false);
            bg.raycastTarget = true;
            var game = screen.AddComponent<DeliveryGame>();

            var playing = Full(screen.transform, "Playing");
            Show(playing, "playing", false, false);
            JobTopBar(playing.transform, "d_time", "d_time_frac", "d_time_color", "d_stats");
            var mapPanel = Panel(playing.transform, "MapPanel", 40, 112, 1240, 930);
            mapPanel.gameObject.AddComponent<RectMask2D>();
            var map = New("Map", mapPanel.transform);
            Stretch(map, 0, 0, 0, 0);
            game.map = (RectTransform)map.transform;

            var side = Panel(playing.transform, "Orders", 1310, 112, 570, 930).transform;
            Txt(side, "Title", 28, 20, 514, 40, "주문", 26, TextC, TextAnchor.MiddleLeft, true);
            Txt(side, "Hint", 28, 66, 514, 56, "", 19, Dim, TextAnchor.UpperLeft, false, "d_hint");
            var row = ScrollList(side, "List", 20, 132, 530, 780, "orders", 104, 10);
            AddImage(row.gameObject, P("panel_alt"));
            Txt(row, "Dest", 20, 14, 300, 34, "아파트", 24, TextC, TextAnchor.MiddleLeft, true, "o_dest");
            Txt(row, "State", 260, 14, 250, 34, "", 19, Dim, TextAnchor.MiddleRight, false, "o_state");
            var time = Txt(row, "Time", 20, 56, 490, 32, "", 20, TextC, TextAnchor.MiddleLeft, false, "o_time");
            time.GetComponent<BindText>().colorKey = "o_color";

            JobIntro(screen.transform, "d", "d_title", "d_howto", "d_info");
            JobResult(screen.transform, "r_orders", "배달");
            screen.SetActive(false);
            if (gr != null) { Undo.RecordObject(gr, "delivery"); gr.delivery = game; }
            Undo.RegisterCreatedObjectUndo(screen, "Delivery screen");
            return true;
        }

        /// <summary>배경 아래쪽 책상 띠를 수강생 앞에 한 번 더 그려, 수강생이 책상 뒤에 앉은 것처럼 보이게 한다.</summary>
        public static void AddTutorTableFront(Transform playing, TutorJobCfg cfg)
        {
            if (cfg.background == null || FindDeep(playing, "TableFront") != null) return;
            const float top = 915;
            var strip = Node(playing, "TableFront", 0, top, 1920, 1080 - top);
            strip.AddComponent<RectMask2D>();
            var img = Node(strip.transform, "Art", 0, -top, 1920, 1080).AddComponent<Image>();
            img.sprite = cfg.background; img.raycastTarget = false;
            var stu = FindDeep(playing, "Student");
            strip.transform.SetSiblingIndex(stu != null ? stu.GetSiblingIndex() + 1 : 0);
        }

        public static bool AddTutorScreen(Transform ui, GameRoot gr, TutorJobCfg cfg)
        {
            if (ui == null || FindDeep(ui, "Screen_Tutor") != null) return false;
            var screen = Full(ui, "Screen_Tutor");
            var bg = AddImage(screen, P("bg", new Color(0.95f, 0.96f, 0.99f)), false);
            bg.raycastTarget = true;
            if (cfg.background != null)
            {
                var art = Full(screen.transform, "Background");
                var ai = art.AddComponent<Image>();
                ai.sprite = cfg.background; ai.raycastTarget = false;
                var fit = art.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = cfg.background.rect.width / cfg.background.rect.height;
            }
            var game = screen.AddComponent<TutorGame>();

            var playing = Full(screen.transform, "Playing");
            Show(playing, "playing", false, false);
            JobTopBar(playing.transform, "t_time", "t_time_frac", "t_time_color", "t_stats");

            if (cfg.student != null)
            {
                var stu = Node(playing.transform, "Student", 40, 150, 640, 1010);
                var si = stu.AddComponent<Image>();
                si.sprite = cfg.student; si.preserveAspect = true; si.raycastTarget = false;
            }
            AddTutorTableFront(playing.transform, cfg);
            var bubble = Box(playing.transform, "Speech", 60, 116, 620, 96, Color.white, true, 2f);
            Txt(bubble.transform, "Text", 22, 10, 576, 76, "", 21, TextC, TextAnchor.MiddleLeft, false, "t_speech");

            var work = Panel(playing.transform, "Work", 720, 112, 1160, 940).transform;
            Txt(work, "Topic", 32, 22, 1096, 32, "", 19, P("accent_dark", TextC), TextAnchor.MiddleLeft, true, "t_topic");
            Txt(work, "Problem", 32, 58, 1096, 86, "", 22, TextC, TextAnchor.UpperLeft, false, "t_problem");

            var steps = ScrollList(work, "Steps", 24, 150, 1112, 290, "steps", 64, 8);
            var sb = Btn(steps, "Pick", 0, 0, 1100, 64, "", "pick_step", Kind.Normal, 21, "can_step", "st_text");
            sb.gameObject.AddComponent<BindImage>().colorKey = "st_color";
            var sl = sb.transform.Find("Label").GetComponent<Text>(); sl.alignment = TextAnchor.MiddleLeft;
            ((RectTransform)sl.transform).offsetMin = new Vector2(20, 0);

            Txt(work, "Stage", 32, 452, 1096, 40, "", 23, TextC, TextAnchor.MiddleLeft, true, "t_stage");

            var exArea = Full(work, "ExplainArea");
            Show(exArea, "stage_explain", false, false);
            var ex = ScrollList(exArea.transform, "Explains", 24, 500, 1112, 260, "explains", 78, 8);
            var eb = Btn(ex, "Pick", 0, 0, 1100, 78, "", "pick_explain", Kind.Normal, 20, "can_explain", "ex_text");
            eb.gameObject.AddComponent<BindImage>().colorKey = "ex_color";
            var el = eb.transform.Find("Label").GetComponent<Text>(); el.alignment = TextAnchor.MiddleLeft;
            ((RectTransform)el.transform).offsetMin = new Vector2(20, 0);

            var ckArea = Full(work, "CheckArea");
            Show(ckArea, "stage_check", false, false);
            Txt(ckArea.transform, "Question", 32, 500, 1096, 40, "", 22, TextC, TextAnchor.MiddleLeft, false, "t_check");
            var ck = ScrollList(ckArea.transform, "Checks", 24, 548, 1112, 220, "checks", 64, 8);
            var cb = Btn(ck, "Pick", 0, 0, 1100, 64, "", "pick_check", Kind.Normal, 21, "can_check", "ck_text");
            cb.gameObject.AddComponent<BindImage>().colorKey = "ck_color";

            var fb = Full(work, "Feedback");
            Show(fb, "stage_feedback", false, false);
            Txt(fb.transform, "Text", 32, 790, 820, 120, "", 20, TextC, TextAnchor.UpperLeft, false, "t_feedback");
            Btn(fb.transform, "Btn_Next", 880, 840, 248, 64, "다음 세트", "next", Kind.Primary, 22);

            JobIntro(screen.transform, "t", "t_title", "t_howto", "t_info");
            JobResult(screen.transform, "r_sets", "세트");
            screen.SetActive(false);
            if (gr != null) { Undo.RecordObject(gr, "tutor"); gr.tutor = game; }
            Undo.RegisterCreatedObjectUndo(screen, "Tutor screen");
            return true;
        }
    }
}
