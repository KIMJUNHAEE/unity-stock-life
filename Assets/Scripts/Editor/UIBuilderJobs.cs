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
            if (ip != null && FindDeep(ip, "Btn_Schedule") == null) { Btn(ip, "Btn_Schedule", 322, 26, 130, 40, "근무표", "open_schedule", Kind.Normal, 19); changed = true; }
            // 근무표 창은 AddWeeklyPlanner 가 만든다 (매일 두 후보 판)
            return changed;
        }

        // ───────────────────────── 알바 7종: 사무보조·카페·물류센터 ─────────────────────────

        static GameObject JobScreenBase(Transform ui, string name, Sprite background)
        {
            var screen = Full(ui, name);
            var bg = AddImage(screen, P("bg", new Color(0.95f, 0.96f, 0.99f)), false);
            bg.raycastTarget = true;
            if (background != null)
            {
                var art = Full(screen.transform, "Background");
                var ai = art.AddComponent<Image>();
                ai.sprite = background; ai.raycastTarget = false;
                var fit = art.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = background.rect.width / background.rect.height;
            }
            return screen;
        }

        static Button CardButton(Transform parent, string name, float x, float y, float w, float h, string action, string enableKey, string colorKey)
        {
            var b = Btn(parent, name, x, y, w, h, "", action, Kind.Normal, 18, enableKey);
            b.gameObject.AddComponent<BindImage>().colorKey = colorKey;
            return b;
        }

        static void Bound(Image img, string spriteKey)
        {
            var bi = img.gameObject.AddComponent<BindImage>();
            bi.spriteKey = spriteKey;
            bi.hideWhenEmpty = true;
            img.preserveAspect = true;
        }

        /// <summary>사무보조: 원본·입력본 두 장의 서류와 제출·이상 없음 버튼.</summary>
        public static bool AddOfficeScreen(Transform ui, GameRoot gr, OfficeJobCfg cfg)
        {
            if (ui == null || FindDeep(ui, "Screen_Office") != null) return false;
            var screen = JobScreenBase(ui, "Screen_Office", cfg.background);
            var game = screen.AddComponent<OfficeGame>();
            var playing = Full(screen.transform, "Playing");
            Show(playing, "playing", false, false);
            JobTopBar(playing.transform, "o_time", "o_time_frac", "o_time_color", "o_stats");
            var head = Panel(playing.transform, "Head", 150, 112, 1620, 60).transform;
            Txt(head, "Doc", 24, 0, 260, 60, "문서 1 / 7", 24, TextC, TextAnchor.MiddleLeft, true, "o_doc");
            Txt(head, "Hint", 290, 0, 1310, 60, "", 21, TextC, TextAnchor.MiddleLeft, false, "o_hint");

            var left = Panel(playing.transform, "Original", 150, 196, 760, 560).transform;
            Txt(left, "Title", 30, 18, 700, 50, "원본", 28, TextC, TextAnchor.MiddleLeft, true);
            var right = Panel(playing.transform, "Input", 1010, 196, 760, 560).transform;
            Txt(right, "Title", 30, 18, 700, 50, "입력본  ·  원본과 다른 칸을 누르세요", 26, TextC, TextAnchor.MiddleLeft, true);
            for (int i = 0; i < 4; i++)
            {
                float y = 88 + i * 112;
                Txt(left, "Label_" + i, 30, y, 140, 96, "항목", 22, Dim, TextAnchor.MiddleLeft, true, "o_label:" + i);
                var lv = Box(left, "Row_" + i, 170, y, 560, 96, new Color(1, 1, 1, 0.9f), true, 2f);
                Txt(lv.transform, "Value", 20, 0, 520, 96, "", 30, TextC, TextAnchor.MiddleLeft, true, "o_orig:" + i);
                Txt(right, "Label_" + i, 30, y, 140, 96, "항목", 22, Dim, TextAnchor.MiddleLeft, true, "o_label:" + i);
                var rb = CardButton(right, "Row_" + i, 170, y, 560, 96, "mark" + i, "can_submit", "o_row_color:" + i);
                Txt(rb.transform, "Value", 20, 0, 520, 96, "", 30, TextC, TextAnchor.MiddleLeft, true, "o_in:" + i);
            }
            Btn(playing.transform, "Btn_Clean", 560, 790, 380, 80, "이상 없음", "clean", Kind.Normal, 26, "can_submit");
            Btn(playing.transform, "Btn_Submit", 980, 790, 380, 80, "제출", "submit", Kind.Primary, 26, "can_submit");

            JobIntro(screen.transform, "o", "o_title", "o_howto", "o_info");
            JobResult(screen.transform, "r_docs", "문서");
            screen.SetActive(false);
            if (gr != null) { Undo.RecordObject(gr, "office"); gr.office = game; }
            Undo.RegisterCreatedObjectUndo(screen, "Office screen");
            return true;
        }

        /// <summary>카페: 주문 카드·제조 칸 3개·레시피판·재료 버튼.</summary>
        public static bool AddCafeScreen(Transform ui, GameRoot gr, CafeJobCfg cfg)
        {
            if (ui == null || FindDeep(ui, "Screen_Cafe") != null) return false;
            var screen = JobScreenBase(ui, "Screen_Cafe", cfg.background);
            var game = screen.AddComponent<CafeGame>();
            var playing = Full(screen.transform, "Playing");
            Show(playing, "playing", false, false);
            JobTopBar(playing.transform, "f_time", "f_time_frac", "f_time_color", "f_stats");

            var order = Panel(playing.transform, "Order", 80, 120, 560, 380).transform;
            var tint = Box(order, "Tint", 16, 16, 528, 348, Color.white, true, 2f);
            tint.gameObject.AddComponent<BindImage>().colorKey = "f_order_bg";
            Txt(order, "Head", 30, 26, 500, 34, "지금 주문", 20, Dim, TextAnchor.MiddleLeft, true, "f_order_count");
            var cup = Node(order, "Cup", 30, 80, 190, 250).AddComponent<Image>();
            cup.raycastTarget = false; Bound(cup, "f_order_cup");
            Txt(order, "Name", 236, 96, 300, 70, "메뉴", 36, TextC, TextAnchor.MiddleLeft, true, "f_order_name");
            Txt(order, "Kind", 236, 170, 300, 40, "", 20, Dim, TextAnchor.MiddleLeft, false, "f_order");
            Txt(order, "TimeLabel", 236, 236, 300, 30, "제시간 남은 정도", 17, Dim, TextAnchor.MiddleLeft);
            Bar(order, "OrderBar", 236, 272, 280, 16, "f_order_frac", P("mint"), "f_order_color");

            var recipe = Panel(playing.transform, "Recipe", 1460, 120, 400, 540).transform;
            Txt(recipe, "Title", 24, 18, 352, 44, "레시피 (순서대로)", 24, TextC, TextAnchor.MiddleLeft, true);
            for (int i = 0; i < 4; i++) Txt(recipe, "Menu_" + i, 24, 76 + i * 114, 352, 104, "", 20, TextC, TextAnchor.UpperLeft, false, "f_recipe:" + i);

            for (int i = 0; i < 3; i++)
            {
                float x = 690 + i * 250;
                var slot = Box(playing.transform, "Slot_" + i, x, 140, 220, 280, new Color(0.96f, 0.97f, 0.99f), true, 3f);
                slot.gameObject.AddComponent<BindImage>().colorKey = "f_slot_color:" + i;
                var icon = Node(slot.transform, "Icon", 30, 24, 160, 170).AddComponent<Image>();
                icon.raycastTarget = false; Bound(icon, "f_slot_icon:" + i);
                Show(icon.gameObject, "f_slot_has:" + i);
                Txt(slot.transform, "Name", 0, 210, 220, 56, "", 22, TextC, TextAnchor.MiddleCenter, true, "f_slot:" + i);
                if (i < 2) Txt(playing.transform, "Arrow_" + i, x + 222, 250, 28, 60, "→", 30, TextC, TextAnchor.MiddleCenter, true);
            }
            Btn(playing.transform, "Btn_Undo", 690, 450, 340, 72, "되돌리기", "undo", Kind.Normal, 24, "can_undo");
            Btn(playing.transform, "Btn_Make", 1050, 450, 380, 72, "완성!", "make", Kind.Primary, 26, "can_make");
            var hint = Panel(playing.transform, "HintBox", 80, 560, 1350, 64).transform;
            Txt(hint, "Hint", 24, 0, 1300, 64, "", 22, TextC, TextAnchor.MiddleLeft, true, "f_hint");

            var ings = Panel(playing.transform, "Ingredients", 80, 690, 1780, 330).transform;
            int n = Mathf.Max(7, cfg.ingredients != null ? cfg.ingredients.Count : 7);
            float w = (1780 - 40 - (n - 1) * 16) / (float)n;
            for (int i = 0; i < n; i++)
            {
                var b = CardButton(ings, "Ing_" + i, 20 + i * (w + 16), 30, w, 270, "ing" + i, "can_pick", "f_ing_color:" + i);
                Show(b.gameObject, "f_ing_has:" + i);
                var icon = Node(b.transform, "Icon", 20, 18, w - 40, 170).AddComponent<Image>();
                icon.raycastTarget = false; Bound(icon, "f_ing_icon:" + i);
                Txt(b.transform, "Name", 0, 200, w, 56, "", 22, TextC, TextAnchor.MiddleCenter, true, "f_ing:" + i);
            }

            JobIntro(screen.transform, "f", "f_title", "f_howto", "f_info");
            JobResult(screen.transform, "r_cups", "음료");
            screen.SetActive(false);
            if (gr != null) { Undo.RecordObject(gr, "cafe"); gr.cafe = game; }
            Undo.RegisterCreatedObjectUndo(screen, "Cafe screen");
            return true;
        }

        /// <summary>물류센터: 가운데 컨베이어, 아래 A·B·C 수레, 상자는 실행 중에 만들어 끌어서 놓는다.</summary>
        public static bool AddWarehouseScreen(Transform ui, GameRoot gr, WarehouseJobCfg cfg)
        {
            if (ui == null) return false;
            var existing = FindDeep(ui, "Screen_Warehouse");
            if (existing != null)
            {
                // 상자가 컨베이어 위에 얹혀 보이도록 출발·끝 높이 보정
                bool moved = false;
                foreach (var n in new[] { "BeltStart", "BeltEnd" })
                {
                    var rt = existing.Find("Playing/BoxLayer/" + n) as RectTransform;
                    if (rt != null && Mathf.Abs(rt.anchoredPosition.y + 338) > 0.5f) { Undo.RecordObject(rt, "belt"); rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, -338); moved = true; }
                }
                return moved;
            }
            var screen = JobScreenBase(ui, "Screen_Warehouse", cfg.background);
            var game = screen.AddComponent<WarehouseGame>();
            var playing = Full(screen.transform, "Playing");
            Show(playing, "playing", false, false);
            var hint = Panel(playing.transform, "HintBox", 80, 112, 1760, 60).transform;
            Txt(hint, "Hint", 24, 0, 1710, 60, "", 22, TextC, TextAnchor.MiddleLeft, true, "w_hint");

            for (int k = 0; k < 2; k++)
            {
                var belt = Node(playing.transform, "Conveyor_" + k, 60 + k * 900, 372, 900, 192).AddComponent<Image>();
                belt.sprite = cfg.conveyor; belt.color = cfg.conveyor != null ? Color.white : new Color(0.7f, 0.74f, 0.8f); belt.raycastTarget = false;
                belt.preserveAspect = cfg.conveyor != null;
            }

            var carts = new RectTransform[3];
            for (int i = 0; i < 3; i++)
            {
                float x = 200 + i * 560;
                var cart = Node(playing.transform, "Cart_" + i, x, 600, 400, 420);
                carts[i] = (RectTransform)cart.transform;
                var ci = Node(cart.transform, "Image", 20, 110, 360, 300).AddComponent<Image>();
                ci.sprite = cfg.cart; ci.preserveAspect = true; ci.raycastTarget = false;
                ci.color = cfg.cart != null ? Color.white : new Color(0.85f, 0.87f, 0.9f);
                var tag = Box(cart.transform, "Tag", 60, 20, 280, 80, Color.white, true, 3f);
                tag.gameObject.AddComponent<BindImage>().colorKey = "w_zone_color:" + i;
                Txt(tag.transform, "Text", 0, 0, 280, 80, "A 구역", 34, TextC, TextAnchor.MiddleCenter, true, "w_zone:" + i);
            }

            var layer = Full(playing.transform, "BoxLayer");
            var lrt = (RectTransform)layer.transform;
            var start = Node(layer.transform, "BeltStart", 120, 333, 10, 10);
            var end = Node(layer.transform, "BeltEnd", 1790, 333, 10, 10);
            var tpl = Node(layer.transform, "BoxTemplate", 0, 0, 150, 150);
            var trt = (RectTransform)tpl.transform; trt.pivot = new Vector2(0.5f, 0.5f);
            var timg = tpl.AddComponent<Image>();
            timg.sprite = cfg.box; timg.preserveAspect = true; timg.raycastTarget = true;
            timg.color = cfg.box != null ? Color.white : new Color(0.83f, 0.68f, 0.5f);
            var sticker = Box(tpl.transform, "Sticker", 30, 70, 90, 56, Color.white, true, 2f);
            var label = Txt(tpl.transform, "Label", 0, 70, 150, 56, "A", 28, TextC, TextAnchor.MiddleCenter, true);
            tpl.AddComponent<WarehouseBox>();
            tpl.SetActive(false);
            ((RectTransform)start.transform).pivot = new Vector2(0.5f, 0.5f);
            ((RectTransform)end.transform).pivot = new Vector2(0.5f, 0.5f);
            game.boxLayer = lrt; game.carts = carts; game.beltStart = (RectTransform)start.transform; game.beltEnd = (RectTransform)end.transform; game.boxTemplate = tpl;

            JobTopBar(playing.transform, "w_time", "w_time_frac", "w_time_color", "w_stats");
            JobIntro(screen.transform, "w", "w_title", "w_howto", "w_info");
            JobResult(screen.transform, "r_boxes", "상자");
            screen.SetActive(false);
            if (gr != null) { Undo.RecordObject(gr, "warehouse"); gr.warehouse = game; }
            Undo.RegisterCreatedObjectUndo(screen, "Warehouse screen");
            return true;
        }

        /// <summary>
        /// 주간 구인표 창 2판: 날마다 두 후보 카드(미리 고르기), 이번 주 수입 계획 합계.
        /// 예전 창(카드 안에 알바 이름 한 줄)이 있으면 지우고 다시 만든다.
        /// </summary>
        public static bool AddWeeklyPlanner(Transform home)
        {
            if (home == null) return false;
            var old = FindDeep(home, "Schedule");
            if (old != null && FindDeep(old, "Day_0/Opt_0") != null) return false;
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            var root = Full(home, "Schedule");
            var dim = AddImage(root, new Color(0.1f, 0.12f, 0.18f, 0.38f), false);
            dim.raycastTarget = true;
            Show(root, "schedule_open", false, false);
            var panel = Panel(root.transform, "Panel", 120, 150, 1680, 780).transform;
            Txt(panel, "Title", 40, 24, 1300, 46, "이번 주 근무표", 30, TextC, TextAnchor.MiddleLeft, true, "sch_title");
            Btn(panel, "Btn_Close", 1520, 24, 120, 48, "닫기", "close_schedule", Kind.Normal, 20);
            Txt(panel, "Note", 40, 80, 1600, 30, "", 18, Dim, TextAnchor.MiddleLeft, false, "sch_note");
            Txt(panel, "Total", 40, 114, 1600, 32, "", 19, P("accent_dark", TextC), TextAnchor.MiddleLeft, true, "sch_total");
            const float cw = 214, gap = 14, top = 166, ch = 580;
            float x0 = (1680 - (7 * cw + 6 * gap)) / 2f;
            for (int i = 0; i < 7; i++)
            {
                float x = x0 + i * (cw + gap);
                var ring = Box(panel, "Today_" + i, x - 5, top - 5, cw + 10, ch + 10, P("accent"), true, 2f);
                ring.gameObject.AddComponent<ThemeColor>().colorKey = "accent";
                Show(ring.gameObject, "sch_today:" + i);
                var card = Box(panel, "Day_" + i, x, top, cw, ch, new Color(0.97f, 0.97f, 0.99f), true, 2f);
                card.gameObject.AddComponent<BindImage>().colorKey = "sch_color:" + i;
                var ct = card.transform;
                Txt(ct, "Day", 14, 10, cw - 28, 34, "1일차", 20, TextC, TextAnchor.MiddleLeft, true, "sch_day:" + i);
                for (int j = 0; j < 2; j++)
                {
                    var b = CardButton(ct, "Opt_" + j, 10, 54 + j * 236, cw - 20, 222, "sch_pick:" + i + ":" + j, "sch_opt_can:" + i + ":" + j, "sch_opt_color:" + i + ":" + j);
                    Show(b.gameObject, "sch_opt_has:" + i + ":" + j);
                    var bt = b.transform;
                    Txt(bt, "Name", 12, 14, cw - 44, 70, "알바", 22, TextC, TextAnchor.UpperLeft, true, "sch_opt:" + i + ":" + j);
                    Txt(bt, "Info", 12, 104, cw - 44, 104, "", 16, Dim, TextAnchor.UpperLeft, false, "sch_opt_info:" + i + ":" + j);
                }
                Txt(ct, "State", 14, ch - 54, cw - 28, 44, "", 18, P("accent_dark", TextC), TextAnchor.MiddleLeft, true, "sch_state:" + i);
            }
            Undo.RegisterCreatedObjectUndo(root, "Weekly planner");
            return true;
        }
    }
}
