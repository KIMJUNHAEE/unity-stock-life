using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace StockGame.EditorTools
{
    /// <summary>
    /// 하루 플레이 상세 설계(2026-12-03) UI 정비: 집 정보 패널(행복도·식사·생활 행동), 방 배치(새 배경·바닥 기준 가구 배치),
    /// 장중 정지 화면, 편의점 화면(계산대 앞면·타이머 막대·결제 안내). 이미 적용된 부분은 다시 바꾸지 않는다.
    /// </summary>
    public static partial class UIBuilder
    {
        static void At(Transform t, float x, float y, float w = -1, float h = -1)
        {
            if (t == null) return;
            var rt = (RectTransform)t;
            Undo.RecordObject(rt, "layout");
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            if (w >= 0 && h >= 0) rt.sizeDelta = new Vector2(w, h);
        }

        // ───────────────────────── 집 정보 패널 ─────────────────────────

        public static bool ReworkHomePanel(Transform home)
        {
            if (home == null) return false;
            var ip = FindDeep(home, "InfoPanel");
            if (ip == null || FindDeep(ip, "Happiness") != null) return false;

            Txt(ip, "Happiness", 28, 330, 424, 28, "행복도  65 · 평상", 20, TextC, TextAnchor.MiddleLeft, false, "happiness_text");
            Bar(ip, "HappinessBar", 28, 362, 424, 14, "happiness", P("mint"), "happiness_color");
            At(FindDeep(ip, "Goal"), 28, 392);

            foreach (var g in new[] { "Buttons_Morning", "Buttons_Evening", "Buttons_Night" })
                At(FindDeep(ip, g), 28, 486, 424, 238);
            var morning = FindDeep(ip, "Buttons_Morning");
            int i = 0;
            foreach (var b in new[] { "Btn_Job", "Btn_Skip", "Btn_Computer", "Btn_Meet" }) At(FindDeep(morning, b), 0, 62 * i++, 424, 52);

            var evening = FindDeep(ip, "Buttons_Evening");
            At(FindDeep(evening, "Btn_Computer"), 0, 0, 424, 52);
            Btn(evening, "Btn_Food", 0, 62, 424, 52, "식사하기", "open_food", Kind.Normal, 21, null, "food_label");
            At(FindDeep(evening, "Btn_End"), 0, 124, 424, 52);

            var night = FindDeep(ip, "Buttons_Night");
            At(FindDeep(night, "Btn_Sleep"), 0, 0, 424, 52);
            Btn(night, "Btn_Food", 0, 62, 424, 52, "식사하기", "open_food", Kind.Normal, 21, null, "food_label");
            Btn(night, "Btn_Life", 0, 124, 424, 52, "생활 행동", "open_life", Kind.Normal, 21, null, "life_label");
            At(FindDeep(night, "Btn_Computer"), 0, 186, 424, 52);

            var shop = FindDeep(ip, "Btn_Shop");
            At(shop, 28, 734, 424, 52);
            if (shop != null && shop.GetComponent<BindShow>() == null) Show(shop.gameObject, "shop_allowed");
            At(FindDeep(ip, "Guide"), 28, 796, 424, 124);
            At(FindDeep(ip, "Btn_SaveTitle"), 28, 934, 424, 46);

            // 식사·생활 행동 패널
            var care = Full(home, "Care");
            Show(care, "care_open", false, false);
            var dim = AddImage(care, P("dim", new Color(0.17f, 0.23f, 0.32f, 0.4f)), false);
            dim.raycastTarget = true;
            var cp = Panel(care.transform, "Panel", 360, 150, 1200, 780).transform;
            Txt(cp, "Title", 36, 24, 800, 44, "오늘의 식사", 28, TextC, TextAnchor.MiddleLeft, true, "care_title");
            Btn(cp, "Btn_Close", 1040, 22, 124, 48, "닫기", "close_care");
            Txt(cp, "Note", 36, 76, 1128, 30, "", 18, Dim, TextAnchor.MiddleLeft, false, "care_note");
            var row = ScrollList(cp, "Items", 24, 120, 1152, 636, "care_items", 120, 12);
            AddImage(row.gameObject, P("panel_alt"));
            Txt(row, "Name", 24, 14, 700, 34, "간단한 집밥", 24, TextC, TextAnchor.MiddleLeft, true, "ci_name");
            Txt(row, "Effect", 24, 50, 820, 28, "컨디션 +18 · 행복도 +2", 19, P("accent_dark", TextC), TextAnchor.MiddleLeft, false, "ci_effect");
            Txt(row, "Desc", 24, 80, 820, 28, "", 17, Dim, TextAnchor.MiddleLeft, false, "ci_desc");
            Txt(row, "Price", 760, 14, 180, 34, "6,000원", 22, TextC, TextAnchor.MiddleRight, true, "ci_price");
            Btn(row, "Btn_Use", 960, 32, 168, 56, "고르기", "ci_use", Kind.Primary, 21, "ci_can");
            Undo.RegisterCreatedObjectUndo(care, "Care panel");
            return true;
        }

        // ───────────────────────── 방 배치 ─────────────────────────

        /// <summary>
        /// 새 방 배경(침대·문이 그려진 배경)으로 바꾸고, 가구 슬롯·서하를 바닥 기준점에 맞춰 놓는다.
        /// 이름표는 마우스를 올릴 때만 보인다.
        /// </summary>
        public static bool ReworkRoom(Transform home, Sprite day)
        {
            var room = FindDeep(home, "Room");
            if (room == null || day == null) return false;
            var art = FindDeep(room, "MvpBackground/Art");
            if (art == null) return false;
            var artImg = art.GetComponent<Image>();
            var bind = art.GetComponent<BindImage>();
            if (bind != null && bind.spriteKey == "room_bg") return false;

            var fit = art.GetComponent<AspectRatioFitter>();
            if (fit != null) Undo.DestroyObjectImmediate(fit);
            Undo.RecordObject(artImg, "room bg");
            artImg.sprite = day;
            artImg.preserveAspect = false;
            float scale = 1080f / day.rect.height;
            At(art, -10, 0, day.rect.width * scale, 1080);
            if (bind == null) bind = Undo.AddComponent<BindImage>(art.gameObject);
            bind.spriteKey = "room_bg";

            foreach (var n in new[] { "Door", "Bed", "Wall", "Floor", "Window" })
            {
                var t = FindDeep(room, n);
                if (t != null) { Undo.RecordObject(t.gameObject, "hide"); t.gameObject.SetActive(false); }
            }
            var tint = FindDeep(room, "NightTint");
            if (tint != null) { var ti = tint.GetComponent<Graphic>(); if (ti != null) { Undo.RecordObject(ti, "tint"); var c = ti.color; c.a = 0; ti.color = c; } }

            Fit(room, "Slot_desk", 420, 890, 250);
            Fit(room, "Slot_pc", 430, 646, 120);
            Fit(room, "Slot_light", 290, 648, 150);
            Fit(room, "Slot_deco", 565, 648, 115);
            Fit(room, "Slot_chair", 470, 975, 300);
            var seoha = Fit(room, "Seoha", 830, 1022, 570);
            if (seoha != null)
            {
                var spr = seoha.GetComponent<Image>().sprite;
                seoha.contentRect = ContentRectOf(spr);
            }

            // 그리는 순서: 책상 → 컴퓨터·조명·소품 → 의자 → 서하
            int idx = FindDeep(room, "MvpBackground").GetSiblingIndex() + 1;
            foreach (var n in new[] { "Slot_desk", "Slot_pc", "Slot_light", "Slot_deco", "Slot_chair", "NightTint", "Seoha", "Bubble" })
            {
                var t = FindDeep(room, n);
                if (t != null) t.SetSiblingIndex(idx++);
            }
            At(FindDeep(room, "Bubble"), 900, 380, 460, 90);

            Hot(room, "Hot_Computer", 220, 470, 440, 430);
            Hot(room, "Hot_Bed", 560, 560, 560, 320);
            Hot(room, "Hot_Door", 1145, 200, 230, 650);
            return true;
        }

        static PropFit Fit(Transform room, string name, float x, float y, float h)
        {
            var t = FindDeep(room, name);
            if (t == null) return null;
            var pf = t.GetComponent<PropFit>();
            if (pf == null) pf = Undo.AddComponent<PropFit>(t.gameObject);
            pf.foot = new Vector2(x, y);
            pf.height = h;
            var img = t.GetComponent<Image>();
            if (img != null && img.sprite != null) pf.Apply(img.sprite);
            return pf;
        }

        static void Hot(Transform room, string name, float x, float y, float w, float h)
        {
            var t = FindDeep(room, name);
            if (t == null) return;
            At(t, x, y, w, h);
            var img = t.GetComponent<Image>();
            if (img != null) { Undo.RecordObject(img, "hot"); img.color = new Color(1, 1, 1, 0); }
            var chip = FindDeep(t, "Chip");
            if (chip != null)
            {
                At(chip, (w - 160) / 2f, 12);
                var hr = t.GetComponent<HoverReveal>() ?? Undo.AddComponent<HoverReveal>(t.gameObject);
                hr.target = chip.gameObject;
            }
        }

        /// <summary>그림의 투명 여백을 뺀 내용 영역 (UV, 왼쪽 아래 원점). 원본 PNG 를 직접 읽는다.</summary>
        public static Rect ContentRectOf(Sprite s)
        {
            if (s == null) return new Rect(0, 0, 1, 1);
            string path = AssetDatabase.GetAssetPath(s.texture);
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return new Rect(0, 0, 1, 1);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!tex.LoadImage(System.IO.File.ReadAllBytes(path))) return new Rect(0, 0, 1, 1);
                var px = tex.GetPixels32();
                int w = tex.width, h = tex.height, minX = w, minY = h, maxX = -1, maxY = -1;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (px[y * w + x].a > 16)
                        {
                            if (x < minX) minX = x; if (x > maxX) maxX = x;
                            if (y < minY) minY = y; if (y > maxY) maxY = y;
                        }
                if (maxX < 0) return new Rect(0, 0, 1, 1);
                return Rect.MinMaxRect((float)minX / w, (float)minY / h, (float)(maxX + 1) / w, (float)(maxY + 1) / h);
            }
            finally { Object.DestroyImmediate(tex); }
        }

        // ───────────────────────── 장중 정지 화면 ─────────────────────────

        /// <summary>수동 정지·포커스 이탈 때 차트·시세·글·알림을 모두 가리는 불투명 화면 (재개·저장 후 집으로).</summary>
        public static bool AddPauseCover(Transform desktop)
        {
            if (desktop == null || FindDeep(desktop, "PauseCover") != null) return false;
            var cover = Full(desktop, "PauseCover");
            Show(cover, "paused_cover", false, false);
            var bg = AddImage(cover, P("panel", new Color(0.96f, 0.96f, 0.99f)), false);
            var c = bg.color; c.a = 1f; bg.color = c;
            bg.raycastTarget = true;
            Txt(cover.transform, "Title", 460, 360, 1000, 70, "일시정지", 44, TextC, TextAnchor.MiddleCenter, true);
            Txt(cover.transform, "Body", 460, 440, 1000, 64, "시장과 정보 화면을 가렸어요. 재개하면 보던 화면과 배속으로 돌아가요.", 22, Dim, TextAnchor.MiddleCenter);
            Btn(cover.transform, "Btn_Resume", 520, 540, 280, 64, "▶ 재개", "resume", Kind.Primary, 24);
            Btn(cover.transform, "Btn_Settings", 820, 540, 280, 64, "시스템 설정", "pause_settings", Kind.Normal, 22);
            Btn(cover.transform, "Btn_SaveHome", 1120, 540, 280, 64, "저장 후 집으로", "pause_save_home", Kind.Normal, 22);
            // 오버레이(회복·메뉴·안내)보다 아래, 나머지 화면보다 위
            int idx = cover.transform.GetSiblingIndex();
            for (int i = 0; i < desktop.childCount; i++)
                if (desktop.GetChild(i).name.StartsWith("Overlay_")) { idx = i; break; }
            cover.transform.SetSiblingIndex(idx);
            Undo.RegisterCreatedObjectUndo(cover, "Pause cover");
            return true;
        }

        /// <summary>준비 단계: 컴퓨터 상단 막대의 「오늘 거래 시작」 버튼 (하루 플레이 상세 설계 1장).</summary>
        public static bool AddStartTradingButton(Transform desktop)
        {
            var bar = FindDeep(desktop, "TopBar");
            if (bar == null || FindDeep(bar, "Btn_StartTrading") != null) return false;
            var b = Btn(bar, "Btn_StartTrading", 730, 7, 330, 36, "▶ 오늘 거래 시작 (21:00 개장)", "start_trading", Kind.Primary, 18);
            Show(b.gameObject, "can_start_trading");
            Undo.RegisterCreatedObjectUndo(b.gameObject, "start trading");
            return true;
        }

        /// <summary>2026-12-04 보강: 정지 화면 설정 버튼, 장중 집 안내, 컴퓨터 버튼 문구, 장중 식사 버튼 숨김.</summary>
        public static bool PolishDailyFlow(Transform desktop, Transform home)
        {
            bool changed = false;
            var cover = FindDeep(desktop, "PauseCover");
            if (cover != null && FindDeep(cover, "Btn_Settings") == null)
            {
                At(FindDeep(cover, "Btn_Resume"), 520, 540, 280, 64);
                Btn(cover, "Btn_Settings", 820, 540, 280, 64, "시스템 설정", "pause_settings", Kind.Normal, 22);
                At(FindDeep(cover, "Btn_SaveHome"), 1120, 540, 280, 64);
                changed = true;
            }
            var room = FindDeep(home, "Room");
            if (room != null && FindDeep(room, "MarketNotice") == null)
            {
                var box = Box(room, "MarketNotice", 300, 28, 780, 118, new Color(1, 1, 1, 0.94f), true, 2f);
                box.raycastTarget = false;
                Show(box.gameObject, "market_paused_home");
                Txt(box.transform, "Title", 28, 14, 724, 36, "장이 열려 있어요 · 집에 있는 동안 시장은 멈춰 있어요", 22, TextC, TextAnchor.MiddleLeft, true);
                Txt(box.transform, "Body", 28, 54, 724, 52, "컴퓨터로 돌아가 계속하거나, 「오늘 거래 마치고 결산」으로 결산할 수 있어요. 보유 주식은 자동으로 팔지 않고 다음 날로 이어져요.", 18, Dim, TextAnchor.UpperLeft);
                changed = true;
            }
            var ip = FindDeep(home, "InfoPanel");
            if (ip != null)
            {
                foreach (var g in new[] { "Buttons_Morning", "Buttons_Evening", "Buttons_Night" })
                {
                    var lab = FindDeep(ip, g + "/Btn_Computer/Label");
                    if (lab == null) continue;
                    var bt = lab.GetComponent<BindText>();
                    if (bt == null) { bt = Undo.AddComponent<BindText>(lab.gameObject); changed = true; }
                    if (bt.key != "computer_label") { bt.key = "computer_label"; changed = true; }
                }
                var food = FindDeep(ip, "Buttons_Evening/Btn_Food");
                if (food != null && food.GetComponent<BindShow>() == null) { Show(food.gameObject, "food_allowed"); changed = true; }
                // 장 중 귀가 시 식사 버튼이 숨으면 가운데가 비지 않도록 결산 버튼을 바로 아래에 둔다
                var endBtn = FindDeep(ip, "Buttons_Evening/Btn_End") as RectTransform;
                if (endBtn != null && food != null && endBtn.anchoredPosition.y < (food as RectTransform).anchoredPosition.y)
                {
                    At(endBtn, 0, 62, 424, 52);
                    At(food, 0, 124, 424, 52);
                    changed = true;
                }
                var noticeBody = FindDeep(home, "Room/MarketNotice/Body");
                var nbt = noticeBody != null ? noticeBody.GetComponent<Text>() : null;
                if (nbt != null && nbt.text.Contains("오늘 거래 끝내기")) { Undo.RecordObject(nbt, "notice"); nbt.text = nbt.text.Replace("「오늘 거래 끝내기」로", "「오늘 거래 마치고 결산」으로"); changed = true; }
            }
            if (desktop != null)
                foreach (var t in desktop.GetComponentsInChildren<Text>(true))
                    if (t.text.Contains("GameConfig.asset")) { Undo.DestroyObjectImmediate(t.gameObject); changed = true; }
            return changed;
        }

        // ───────────────────────── 편의점 ─────────────────────────

        public static bool ReworkJobScreen(Transform job, Sprite counterFront)
        {
            if (job == null) return false;
            var play = FindDeep(job, "Playing");
            if (play == null || FindDeep(play, "CounterFront") != null) return false;

            // 타이머·인내심 막대: 둥근 채움 + 남은 비율만큼 길이 (스프라이트 없는 Filled 는 길이가 안 바뀌던 문제)
            foreach (var path in new[] { "TopBar/TimeBar/Fill", "Customer/Patience/Fill" })
            {
                var f = FindDeep(play, path);
                var fi = f != null ? f.GetComponent<Image>() : null;
                if (fi == null) continue;
                Undo.RecordObject(fi, "fill");
                fi.sprite = rounded; fi.type = Image.Type.Sliced; fi.pixelsPerUnitMultiplier = 4f;
            }
            var timeFill = FindDeep(play, "TopBar/TimeBar/Fill");
            if (timeFill != null && timeFill.GetComponent<BindImage>() == null) Undo.AddComponent<BindImage>(timeFill.gameObject).colorKey = "time_color";
            var track = FindDeep(play, "TopBar/TimeBar");
            if (track != null) { var ti = track.GetComponent<Image>(); Undo.RecordObject(ti, "track"); ti.color = P("grid", new Color(0.86f, 0.88f, 0.93f)); At(track, 330, 26, 760, 18); }
            var stats = FindDeep(play, "TopBar/Stats");
            At(stats, 1120, 0, 520, 70);
            Btn(FindDeep(play, "TopBar"), "Btn_Quit", 1664, 13, 152, 44, "그만두기", "quit", Kind.Normal, 18);

            // 손님은 계산대 뒤에 선다
            var cust = FindDeep(play, "Customer");
            At(FindDeep(cust, "Image"), 80, 20, 460, 700);
            At(FindDeep(cust, "Speech"), 530, 80, 560, 110);
            At(FindDeep(cust, "CustomerName"), 530, 196, 320, 32);
            At(FindDeep(cust, "Patience"), 860, 207, 230, 10);
            var nameImg = FindDeep(cust, "CustomerName") != null ? FindDeep(cust, "CustomerName").GetComponent<Image>() : null;
            if (nameImg != null) { Undo.RecordObject(nameImg, "name"); nameImg.sprite = rounded; nameImg.type = Image.Type.Sliced; nameImg.pixelsPerUnitMultiplier = 3f; nameImg.color = new Color(1, 1, 1, 0.92f); }
            var nameText = FindDeep(cust, "CustomerName/Text") != null ? FindDeep(cust, "CustomerName/Text").GetComponent<Text>() : null;
            if (nameText != null) { Undo.RecordObject(nameText, "name"); nameText.alignment = TextAnchor.MiddleCenter; nameText.fontSize = 19; nameText.color = TextC; }

            if (counterFront != null)
            {
                var go = Node(play, "CounterFront", 0, 1080 - 1260f * counterFront.rect.height / counterFront.rect.width, 1260, 1260f * counterFront.rect.height / counterFront.rect.width);
                var img = go.AddComponent<Image>();
                img.sprite = counterFront; img.preserveAspect = false; img.raycastTarget = false;
                go.transform.SetSiblingIndex(cust.GetSiblingIndex() + 1);
                Undo.RegisterCreatedObjectUndo(go, "Counter front");
                var old = FindDeep(job, "Counter");
                if (old != null) { Undo.RecordObject(old.gameObject, "hide"); old.gameObject.SetActive(false); }
            }
            At(FindDeep(play, "Flash"), 650, 420, 560, 60);
            At(FindDeep(play, "ScanHint"), 650, 492, 560, 30);

            // 결제 단계: 손님이 말한 결제 방법을 POS 에 그대로 보여 준다
            var payLabel = FindDeep(play, "POS/PayLabel");
            if (payLabel != null)
            {
                var bt = payLabel.GetComponent<BindText>() ?? Undo.AddComponent<BindText>(payLabel.gameObject);
                bt.key = "pay_hint";
            }
            // 안내 문구가 길어져 두 줄 허용
            var intro = FindDeep(job, "Intro");
            At(FindDeep(intro, "Info2"), 40, 336, 720, 60);
            At(FindDeep(intro, "Overdue"), 40, 404, 720, 30);
            var note = FindDeep(job, "Result/Note");
            if (note != null)
            {
                var bt = note.GetComponent<BindText>() ?? Undo.AddComponent<BindText>(note.gameObject);
                bt.key = "r_note";
            }
            return true;
        }
    }
}
