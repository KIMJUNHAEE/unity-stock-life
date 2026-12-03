using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace StockGame.EditorTools
{
    /// <summary>배달·과외·공사장 알바 화면 (하루 플레이 상세 설계 3장). 이미 있으면 다시 만들지 않는다.</summary>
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
            Btn(intro, "Btn_Back", 516, 520, 440, 64, "돌아가기", "back", Kind.Normal, 22);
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

        static Image SpriteImg(Transform parent, string name, Sprite sp, float x, float y, float w, float h, Color fallback)
        {
            var img = Node(parent, name, x, y, w, h).AddComponent<Image>();
            img.sprite = sp; img.color = sp != null ? Color.white : fallback; img.preserveAspect = true; img.raycastTarget = false;
            return img;
        }

        /// <summary>공사장 일용직: 옆에서 본 공사장 길. 배경 → 자재 더미·작업 지점 → 서하(짐 포대) → 조작 패널.</summary>
        public static bool AddConstructionScreen(Transform ui, GameRoot gr, ConstructionJobCfg cfg)
        {
            if (ui == null || FindDeep(ui, "Screen_Construction") != null) return false;
            var screen = Full(ui, "Screen_Construction");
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
            var game = screen.AddComponent<ConstructionGame>();

            var playing = Full(screen.transform, "Playing");
            Show(playing, "playing", false, false);
            var site = Full(playing.transform, "Site");
            SpriteImg(site.transform, "Pile", cfg.pile, 30, 752, 280, 240, new Color(0.93f, 0.88f, 0.78f));
            SpriteImg(site.transform, "Platform", cfg.platform, 1556, 812, 340, 180, new Color(0.85f, 0.75f, 0.6f));
            var pileTag = Box(site.transform, "PileTag", 50, 1000, 240, 40, new Color(1, 1, 1, 0.88f), true, 2f);
            Txt(pileTag.transform, "Text", 0, 0, 240, 40, "자재 더미", 20, TextC, TextAnchor.MiddleCenter, true);
            var platTag = Box(site.transform, "PlatformTag", 1576, 1000, 300, 40, new Color(1, 1, 1, 0.88f), true, 2f);
            Txt(platTag.transform, "Text", 0, 0, 300, 40, "작업 지점", 20, TextC, TextAnchor.MiddleCenter, true);
            Txt(site.transform, "Delivered", 1556, 760, 340, 48, "0포대", 30, TextC, TextAnchor.MiddleCenter, true, "c_delivered").gameObject.AddComponent<Outline>().effectColor = new Color(1, 1, 1, 0.95f);

            // 서하: 발 아래 가운데를 기준점으로 길 위를 움직인다
            var worker = New("Worker", site.transform);
            var wrt = (RectTransform)worker.transform;
            wrt.anchorMin = wrt.anchorMax = new Vector2(0, 1);
            wrt.pivot = new Vector2(0.5f, 0f);
            wrt.sizeDelta = new Vector2(253, 380);
            wrt.anchoredPosition = new Vector2(game.pathLeft, -game.groundY);
            var wi = worker.AddComponent<Image>();
            wi.sprite = cfg.worker; wi.color = cfg.worker != null ? Color.white : new Color(0.98f, 0.85f, 0.4f); wi.preserveAspect = true; wi.raycastTarget = false;
            System.Func<string, float, GameObject> bag = (n, bottom) =>
            {
                var go = New(n, worker.transform);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.sizeDelta = new Vector2(124, 52);
                rt.anchoredPosition = new Vector2(-30, bottom);
                var im = go.AddComponent<Image>();
                im.sprite = cfg.bag; im.color = cfg.bag != null ? Color.white : new Color(0.95f, 0.92f, 0.82f); im.preserveAspect = true; im.raycastTarget = false;
                go.SetActive(false);
                return go;
            };
            game.worker = wrt; game.workerImage = wi;
            game.bag2 = bag("Bag2", 330);
            game.bag3 = bag("Bag3", 372);
            var puff = SpriteImg(site.transform, "Puff", cfg.puff, 0, 0, 120, 98, new Color(1, 1, 1, 0.9f));
            var prt = puff.rectTransform; prt.pivot = new Vector2(0.5f, 0.5f);
            puff.gameObject.SetActive(false);
            game.puff = prt;

            JobTopBar(playing.transform, "c_time", "c_time_frac", "c_time_color", "c_stats");
            var ctl = Panel(playing.transform, "Controls", 420, 112, 1080, 196).transform;
            Txt(ctl, "Hint", 24, 12, 1032, 34, "", 21, TextC, TextAnchor.MiddleLeft, true, "c_hint");
            Txt(ctl, "StaminaText", 24, 52, 300, 30, "현장 체력", 19, Dim, TextAnchor.MiddleLeft, false, "c_stamina");
            Bar(ctl, "StaminaBar", 330, 60, 726, 16, "c_stamina_frac", P("mint"), "c_stamina_color");

            var loads = Full(ctl, "Loads");
            Show(loads, "at_pile", false, false);
            for (int i = 1; i <= 3; i++)
                Btn(loads.transform, "Btn_Load" + i, 24 + (i - 1) * 348, 96, 336, 82, i + "포대", "load" + i, i == 1 ? Kind.Normal : Kind.Normal, 19, "can_load" + i, "load_label" + i);

            var wob = Full(ctl, "Wobble");
            Show(wob, "wobble", false, false);
            var track = Box(wob.transform, "Track", 24, 108, 760, 52, P("button", new Color(0.9f, 0.92f, 0.96f)), true, 3f);
            var zone = New("Zone", track.transform);
            Stretch(zone, 0, 0, 0, 0);
            AddImage(zone, P("mint", new Color(0.55f, 0.85f, 0.7f)), true, 3f);
            var marker = New("Marker", track.transform);
            var mrt = (RectTransform)marker.transform;
            mrt.anchorMin = new Vector2(0.5f, 0); mrt.anchorMax = new Vector2(0.5f, 1);
            mrt.pivot = new Vector2(0.5f, 0.5f);
            mrt.sizeDelta = new Vector2(12, 14);
            AddImage(marker, P("text", new Color(0.2f, 0.25f, 0.33f)), true, 4f);
            game.wobbleZone = (RectTransform)zone.transform;
            game.wobbleMarker = mrt;
            Btn(wob.transform, "Btn_Hold", 808, 100, 248, 68, "버티기! (Space)", "hold", Kind.Primary, 23);

            JobIntro(screen.transform, "c", "c_title", "c_howto", "c_info");
            JobResult(screen.transform, "r_bags", "자재");
            screen.SetActive(false);
            if (gr != null) { Undo.RecordObject(gr, "construction"); gr.construction = game; }
            Undo.RegisterCreatedObjectUndo(screen, "Construction screen");
            return true;
        }

        /// <summary>예전 알바 안내 화면의 "다른 알바 고르기" 버튼 이름을 근무표 방식에 맞게 바꾼다.</summary>
        public static bool RenameJobBackButtons(Transform ui)
        {
            bool changed = false;
            if (ui == null) return false;
            foreach (var t in ui.GetComponentsInChildren<Text>(true))
                if (t.text == "다른 알바 고르기") { Undo.RecordObject(t, "label"); t.text = "돌아가기"; changed = true; }
            return changed;
        }

        /// <summary>주간 근무표: 집 정보 패널의 「근무표」 버튼, 7칸 근무표 창, 아침 알바 버튼 문구.</summary>
        public static bool AddWeeklySchedule(Transform home)
        {
            if (home == null) return false;
            bool changed = false;
            var ip = FindDeep(home, "InfoPanel");
            var jobLabel = ip != null ? FindDeep(ip, "Buttons_Morning/Btn_Job/Label") : null;
            if (jobLabel != null)
            {
                var bt = jobLabel.GetComponent<BindText>();
                if (bt == null) { bt = Undo.AddComponent<BindText>(jobLabel.gameObject); changed = true; }
                if (bt.key != "job_label") { Undo.RecordObject(bt, "bind"); bt.key = "job_label"; changed = true; }
            }
            if (FindDeep(home, "Schedule") != null) return LayoutSchedule(FindDeep(home, "Schedule/Panel")) | changed;
            if (ip != null) Btn(ip, "Btn_Schedule", 322, 26, 130, 40, "근무표", "open_schedule", Kind.Normal, 19);

            var root = Full(home, "Schedule");
            var dim = AddImage(root, new Color(0.1f, 0.12f, 0.18f, 0.38f), false);
            dim.raycastTarget = true;
            Show(root, "schedule_open", false, false);
            var panel = Panel(root.transform, "Panel", 210, 170, 1500, 720).transform;
            Txt(panel, "Title", 40, 26, 1240, 46, "이번 주 근무표", 30, TextC, TextAnchor.MiddleLeft, true, "sch_title");
            Btn(panel, "Btn_Close", 1340, 26, 120, 48, "닫기", "close_schedule", Kind.Normal, 20);
            Txt(panel, "Note", 40, 82, 1420, 34, "", 19, Dim, TextAnchor.MiddleLeft, false, "sch_note");
            const float cw = 188, gap = 17, top = 140, ch = 540;
            for (int i = 0; i < 7; i++)
            {
                float x = 40 + i * (cw + gap);
                var ring = Box(panel, "Today_" + i, x - 5, top - 5, cw + 10, ch + 10, P("accent"), true, 2f);
                ring.gameObject.AddComponent<ThemeColor>().colorKey = "accent";
                Show(ring.gameObject, "sch_today:" + i);
                var card = Box(panel, "Day_" + i, x, top, cw, ch, P("panel_alt", new Color(0.95f, 0.97f, 0.99f)), true, 2f);
                card.gameObject.AddComponent<BindImage>().colorKey = "sch_color:" + i;
                var ct = card.transform;
                Txt(ct, "Day", 14, 14, cw - 28, 32, "1일차", 20, TextC, TextAnchor.MiddleLeft, true, "sch_day:" + i);
                Txt(ct, "Jobs", 14, 66, cw - 28, 170, "편의점", 25, TextC, TextAnchor.UpperLeft, true, "sch_jobs:" + i);
                Txt(ct, "Info", 14, 250, cw - 28, 96, "", 17, Dim, TextAnchor.UpperLeft, false, "sch_info:" + i);
                Txt(ct, "State", 14, ch - 64, cw - 28, 48, "", 19, P("accent_dark", TextC), TextAnchor.MiddleLeft, true, "sch_state:" + i);
            }
            LayoutSchedule(panel);
            Undo.RegisterCreatedObjectUndo(root, "Weekly schedule");
            return true;
        }

        /// <summary>근무표 창 배치: 7칸 카드 높이 360, 창은 화면 가운데.</summary>
        static bool LayoutSchedule(Transform panel)
        {
            if (panel == null) return false;
            const float cw = 188, gap = 17, top = 140, ch = 360;
            var d0 = FindDeep(panel, "Day_0") as RectTransform;
            if (d0 != null && Mathf.Approximately(d0.sizeDelta.y, ch)) return false;
            At(panel, 210, 260, 1500, top + ch + 40);
            At(panel.parent.Find(panel.name + "_Shadow"), 210, 265, 1500, top + ch + 40);
            for (int i = 0; i < 7; i++)
            {
                float x = 40 + i * (cw + gap);
                At(FindDeep(panel, "Today_" + i), x - 5, top - 5, cw + 10, ch + 10);
                var card = FindDeep(panel, "Day_" + i);
                At(card, x, top, cw, ch);
                At(FindDeep(card, "Day"), 14, 14, cw - 28, 32);
                At(FindDeep(card, "Jobs"), 14, 62, cw - 28, 112);
                At(FindDeep(card, "Info"), 14, 186, cw - 28, 80);
                At(FindDeep(card, "State"), 14, ch - 58, cw - 28, 44);
            }
            return true;
        }
    }
}
