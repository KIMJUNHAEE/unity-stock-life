using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace StockGame.EditorTools
{
    /// <summary>
    /// 기획서 0.14 의 다음 적용 항목을 지금 씬과 설정 에셋에 더한다 (배치는 유지, 이미 있으면 건너뜀).
    /// 첫날 할 일 · 첫 결산 반응 · 첫 일상 장면 · 아침 만남 · 결산 복기 · 연장 거래 설정.
    /// </summary>
    public static class MvpPlayUpdate
    {
        public const string DailySceneId = "CS_daily_first_night";
        public const string MeetingSceneId = "MT_manager_first_visit";
        public const string MeetingId = "manager_first_visit";
        public const string FirstGoalA = "SL_first_goal_a";
        public const string FirstGoalB = "SL_first_goal_b";

        [MenuItem("StockGame/화면 수정/진행 기능 추가 (첫날 안내·복기·만남·연장)", false, 91)]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new System.InvalidOperationException("플레이를 멈춘 뒤 실행하세요.");
            var ui = GameObject.Find("UI");
            if (ui == null) throw new System.InvalidOperationException("Assets/Scenes/Main.unity 를 열고 실행하세요.");

            var cfg = ConfigImporter.EnsureAsset();
            Undo.RecordObject(cfg, "Progress content");
            var log = new List<string>();
            if (EnsureContent(cfg, log)) { EditorUtility.SetDirty(cfg); AssetDatabase.SaveAssetIfDirty(cfg); }

            var t = ui.transform;
            UIBuilder.PrepareForUpdate();
            if (UIBuilder.AddHomeProgress(t.Find("Screen_Home"))) log.Add("집: 만남 버튼·휴식 문구·오늘 할 일");
            if (UIBuilder.AddDesktopGuide(t.Find("Screen_Desktop"))) log.Add("바탕화면: 오늘 할 일");
            if (UIBuilder.AddSettlementReview(t.Find("Screen_Settlement"))) log.Add("결산: 복기 버튼·복기 화면");
            if (UIBuilder.StyleJobCounter(t.Find("Screen_Job"))) log.Add("편의점: 카운터 판 정리");
            if (UIBuilder.AddCutsceneScreen(t.Find("Screen_Cutscene"))) log.Add("컷신: 그림 속 화면 합성(차트·기사)");
            if (UIBuilder.AddJournalApp(t.Find("Screen_Desktop"))) log.Add("컴퓨터: 투자일지 앱");
            if (BindSiteLogos(t.Find("Screen_Desktop"))) log.Add("브라우저: 사이트 로고 연결");
            if (UIBuilder.ReworkHomePanel(t.Find("Screen_Home"))) log.Add("집: 행복도·식사·생활 행동");
            if (UIBuilder.ReworkRoom(t.Find("Screen_Home"), cfg.shop.roomDay)) log.Add("집: 방 배경·가구 바닥 기준 배치");
            if (UIBuilder.AddPauseCover(t.Find("Screen_Desktop"))) log.Add("컴퓨터: 장중 정지 화면");
            if (UIBuilder.AddStartTradingButton(t.Find("Screen_Desktop"))) log.Add("컴퓨터: 오늘 거래 시작 버튼");
            if (UIBuilder.PolishDailyFlow(t.Find("Screen_Desktop"), t.Find("Screen_Home"))) log.Add("하루 흐름 보강: 정지 화면 설정·장중 집 안내");
            if (UIBuilder.ReworkJobScreen(t.Find("Screen_Job"), AssetDatabase.LoadAssetAtPath<Sprite>(CounterFrontPath))) log.Add("편의점: 계산대·타이머·결제 안내");
            var gr = Object.FindFirstObjectByType<GameRoot>();
            if (UIBuilder.AddDeliveryScreen(t, gr, cfg.job.delivery)) log.Add("알바: 배달 화면");
            if (UIBuilder.AddTutorScreen(t, gr, cfg.job.tutor)) log.Add("알바: 과외 화면");
            if (UIBuilder.AddConstructionScreen(t, gr, cfg.job.construction)) log.Add("알바: 공사장 일용직 화면");
            if (UIBuilder.RenameJobBackButtons(t)) log.Add("알바 안내: 돌아가기 버튼");
            if (UIBuilder.AddWeeklySchedule(t.Find("Screen_Home"))) log.Add("집: 근무표 버튼");
            if (UIBuilder.AddWeeklyPlanner(t.Find("Screen_Home"))) log.Add("집: 주간 구인표 (매일 두 후보·미리 고르기)");
            if (UIBuilder.AddOfficeScreen(t, gr, cfg.job.office)) log.Add("알바: 사무보조 화면");
            if (UIBuilder.AddCafeScreen(t, gr, cfg.job.cafe)) log.Add("알바: 카페 화면");
            if (UIBuilder.AddWarehouseScreen(t, gr, cfg.job.warehouse)) log.Add("알바: 물류센터 화면");
            var settingsApp = t.GetComponentsInChildren<SettingsApp>(true);
            if (settingsApp.Length > 0 && UIBuilder.AddSoundSettings(settingsApp[0].transform.Find("Options"))) log.Add("설정: 소리 볼륨·음소거");
            var jobLabel = t.Find("Screen_Home") != null ? FindChildDeep(t.Find("Screen_Home"), "Btn_Job/Label") : null;
            var jl = jobLabel != null ? jobLabel.GetComponent<UnityEngine.UI.Text>() : null;
            if (jl != null && jl.text.StartsWith("편의점 출근")) { Undo.RecordObject(jl, "label"); jl.text = "아침 알바 하러 가기"; }

            GameConfig.NotifyChanged();
            EditorSceneManager.MarkSceneDirty(ui.scene);
            EditorSceneManager.SaveScene(ui.scene);
            Debug.Log("[StockGame] 진행 기능 추가 완료" + (log.Count > 0 ? ": " + string.Join(" / ", log.ToArray()) : " (이미 모두 있음)"));
        }

        static LineCfg L(string speaker, string text, string expression = null) { return new LineCfg { speaker = speaker, text = text, expression = expression }; }

        static StatCond C(string stat, CompareOp op, double value) { return new StatCond { stat = stat, op = op, value = value }; }

        /// <summary>설정 에셋에 새 반응·장면·만남이 없으면 넣는다. 사용자가 고친 기존 항목은 건드리지 않는다.</summary>
        public static bool EnsureContent(GameConfig cfg, List<string> log)
        {
            bool changed = false;
            var d = cfg.dialogue;
            changed |= Reaction(d, "first_settle_no_trade", log,
                L("서하", "오늘은 지켜보기만 했어. 그것도 내가 고른 거야.", "normal"),
                L("서하", "사지 않은 날도 기록은 남아. 내일은 조금 더 보일 거야.", "focus"));
            changed |= Reaction(d, "first_settle_loss", log,
                L("서하", "첫날부터 줄었네… 그래도 내일 아침 근무로 다시 시작할 수 있어.", "sad"),
                L("서하", "아프지만, 어디서 샀는지는 기억해 두자. 내일 또 출근하고.", "sad"));
            changed |= Reaction(d, "first_settle_profit", log,
                L("서하", "벌긴 했는데… 운이었을지도 몰라. 왜 샀는지 적어 두자.", "happy"),
                L("서하", "첫날 플러스. 들뜨지 말고, 수수료까지 다시 보기.", "happy"));
            changed |= Reaction(d, "first_settle_flat", log,
                L("서하", "본전이네. 수수료가 생각보다 크구나.", "focus"));

            var cs = cfg.cutscenes;
            Sprite nightBg = null;
            foreach (var s in cs.scenes) if (s != null && s.useCharacterLayer && s.image != null) { nightBg = s.image; break; }
            if (nightBg == null) nightBg = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Backgrounds/bg_story_room_night_v001.png");
            var storeBg = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Backgrounds/bg_store_morning_v001.png");

            if (cfg.Scene(DailySceneId) == null)
            {
                var sc = new SceneCfg
                {
                    id = DailySceneId, title = "첫날의 끝", category = "일상", priority = 40, repeatable = false,
                    image = nightBg, useCharacterLayer = true,
                    hint = "처음으로 하루를 마친 밤", conditionText = "첫 결산을 마친 밤 (투자 결과와 상관없음)",
                    lines = new List<LineCfg>
                    {
                        L("서하", "첫날이 끝났다. 알바하고, 차트 보고… 생각보다 하루가 길었어.", "tired"),
                        L("", "책상 위에는 오늘 받은 영수증과, 아직 그대로인 10억이라는 숫자."),
                        L("서하", "숫자는 그대로인데, 오늘 한 일은 하나씩 남아 있네.", "normal"),
                        L("서하", "무엇을 봤는지, 왜 그렇게 했는지. 내일은 그걸 기억하면서 해 보자.", "focus"),
                        L("서하", "…일단 씻고 자자. 내일도, 다녀오겠습니다.", "happy")
                    }
                };
                sc.conditions.mode = MatchMode.All;
                sc.conditions.items.Add(C("nights_played", CompareOp.Equal, 1));
                cs.scenes.Add(sc);
                log.Add("장면: " + sc.title);
                changed = true;
            }
            if (cfg.Scene(MeetingSceneId) == null)
            {
                var sc = new SceneCfg
                {
                    id = MeetingSceneId, title = "점장님의 아침", category = "만남", priority = 0, repeatable = false,
                    image = storeBg, useCharacterLayer = false,
                    hint = "근무 없는 아침, 편의점 앞에서", conditionText = "3일차 이후 아침에 출근 대신 만남을 고르면",
                    lines = new List<LineCfg>
                    {
                        L("", "근무가 없는 아침. 편의점 앞을 지나는데 유리문이 열린다."),
                        L("문채린", "서하 씨, 오늘 쉬는 날이죠? 얼굴 보러 잠깐 나왔어요."),
                        L("서하", "점장님… 네, 오늘은 출근 안 하는 날이라서요.", "surprised"),
                        L("문채린", "요즘 밤에 뭘 그렇게 열심히 봐요? 출근할 때마다 눈이 빨개요."),
                        L("서하", "아, 그게… 공부 비슷한 거예요.", "tired"),
                        L("문채린", "뭘 하든 밥은 챙겨 먹어요. 끼니 거르면 계산도 틀려요. 가게에서도, 다른 데서도."),
                        L("서하", "…네. 명심할게요.", "happy"),
                        L("문채린", "다음 근무 때 봐요. 늦지 말고.")
                    }
                };
                cs.scenes.Add(sc);
                log.Add("장면: " + sc.title);
                changed = true;
            }
            // config JSON 에서 다시 가져온 뒤에는 그림 칸이 비어 밤 방 배경이 들어갈 수 있으니 만남 장면 배경을 바로잡는다.
            var meetScene = cfg.Scene(MeetingSceneId);
            if (meetScene != null && storeBg != null && (meetScene.image == null || meetScene.image == nightBg || meetScene.useCharacterLayer))
            {
                meetScene.image = storeBg;
                meetScene.useCharacterLayer = false;
                changed = true;
            }
            // 생활 성장 1구간(STORY_01_first_goal) 선택 후 장면. 조건이 비어 있어 밤 컷신 후보로 뽑히지 않고, 선택지 scene_id 로만 재생된다.
            changed |= EnsureStoryScene(cs, log, FirstGoalA, "이 정도는 나한테", "작은 생활 개선을 고른 밤",
                L("", "지금 방에서 바꾸고 싶은 걸 하나 떠올려 본다. 매일 앉는 이 자리부터."),
                L("서하", "이 정도는 나한테 써도 되겠지. 내일도 여기 앉을 거니까.", "happy"));
            changed |= EnsureStoryScene(cs, log, FirstGoalB, "조금 뒤에 사는 거야", "다음 목표를 위한 준비를 고른 밤",
                L("", "구매 창을 닫고, 마음에 든 가구 사진을 목표 메모 옆에 남겨 둔다."),
                L("서하", "안 사는 게 아니라, 조금 뒤에 사는 거야.", "happy"));
            changed |= ApplySceneCgs(cfg, log);
            changed |= EnsureNewsScreenOverlay(cfg, log);
            changed |= EnsureJournalApp(cfg, log);
            changed |= EnsureSceneTuning(cfg, log);
            changed |= EnsureSiteLogos(cfg, log);
            changed |= EnsureDailyPlay(cfg, log);
            changed |= EnsurePartTimeJobs(cfg, log);
            changed |= EnsureSevenJobs(cfg, log);
            changed |= EnsureSoundSlots(cfg, log);
            changed |= EnsureHappinessContent(cfg, log);
            changed |= EnsureBrowseTutorial(cfg, log);
            changed |= UpgradeLineImage(cfg, FirstGoalB, "cg_first_goal_b_sticker_v001", "cg_first_goal_b_sticker_v002", log);
            bool hasMeeting = false;
            foreach (var m in cs.meetings) if (m != null && m.id == MeetingId) hasMeeting = true;
            if (!hasMeeting)
            {
                cs.meetings.Add(new MeetingCfg
                {
                    id = MeetingId, enabled = true, buttonLabel = "점장님 만나러 가기 (근무 없음)",
                    sceneId = MeetingSceneId, minDay = 3, requiresSeenScene = DailySceneId
                });
                log.Add("아침 만남: 점장님");
                changed = true;
            }
            return changed;
        }

        const string CgFolder = "Assets/Art/Cutscenes/";
        const string NightBgPath = "Assets/Art/Backgrounds/bg_story_room_night_v001.png";

        /// <summary>전용 CG를 줄별로 붙일 장면. 파일명(확장자 제외)을 대사 줄 순서대로, null 은 앞 줄 그림을 이어 씀.</summary>
        // docs/분기별 스토리 및 일러스트 기획.md 의 1차 CG 묶음(G01 첫 수익·G03 첫 상환·G04 뉴스 손실·G05 첫 생활 선택)과 대출 장면.
        // 첫날의 끝은 공용 밤 방 + 기존 6표정, 점장 만남(G06)은 조연 외형 확정 뒤 단계라 연결하지 않는다(그림은 보관 후보).
        static readonly KeyValuePair<string, string[]>[] SceneCgs =
        {
            new KeyValuePair<string, string[]>("CS_first_profit", new[]
            {
                "cg_first_night_desk_surprised_v001", "cg_first_profit_g01_v001", "cg_first_profit_g01_small_joy_v001"
            }),
            new KeyValuePair<string, string[]>("CS_news_was_true", new[]
            {
                "cg_news_was_true_g04_v001", null, "cg_news_was_true_g04_sad_v001"
            }),
            new KeyValuePair<string, string[]>("CS_first_repay", new[] { "cg_first_repay_g03_v001", "cg_first_repay_g03_small_joy_v001" }),
            new KeyValuePair<string, string[]>("CS_first_loan", new[] { "cg_first_loan_hesitate_v001", "cg_first_loan_focus_v001" }),
            new KeyValuePair<string, string[]>(FirstGoalA, new[] { "cg_first_goal_a_edge_v001", "cg_first_goal_a_lean_v001" }),
            new KeyValuePair<string, string[]>(FirstGoalB, new[] { "cg_first_goal_b_memo_v001", "cg_first_goal_b_sticker_v002" }),
        };

        /// <summary>
        /// 전용 CG가 있는 장면에 줄별 그림을 연결한다. 파일이 하나라도 없으면 그 장면은 건너뛴다.
        /// 장면 그림이 비었거나 공용 밤 방 배경일 때만 바꾸고(입상 레이어 끔), 줄 그림은 빈 칸만 채운다. 사용자가 넣은 그림은 유지.
        /// </summary>
        public static bool ApplySceneCgs(GameConfig cfg, List<string> log)
        {
            bool changed = false;
            var nightBg = AssetDatabase.LoadAssetAtPath<Sprite>(NightBgPath);
            var storeBgDefault = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Backgrounds/bg_store_morning_v001.png");
            foreach (var entry in SceneCgs)
            {
                var sc = cfg.Scene(entry.Key);
                if (sc == null) continue;
                var sprites = new Sprite[entry.Value.Length];
                bool missing = false;
                for (int i = 0; i < sprites.Length; i++)
                {
                    if (entry.Value[i] == null) continue;
                    sprites[i] = AssetDatabase.LoadAssetAtPath<Sprite>(CgFolder + entry.Value[i] + ".png");
                    if (sprites[i] == null) missing = true;
                }
                if (missing || sprites.Length == 0 || sprites[0] == null) continue;
                bool sceneChanged = false;
                // 공용 배경(밤 방·편의점 아침)일 때만 전용 CG로 바꾼다.
                if (sc.image == null || sc.image == nightBg || sc.image == storeBgDefault)
                {
                    sc.image = sprites[0];
                    sc.useCharacterLayer = false;
                    sceneChanged = true;
                }
                if (sc.useCharacterLayer) continue;
                Sprite carry = sprites[0];
                for (int i = 0; i < sc.lines.Count; i++)
                {
                    var line = sc.lines[i];
                    if (line == null) continue;
                    if (i < sprites.Length && sprites[i] != null) carry = sprites[i];
                    if (line.image == null) { line.image = carry; sceneChanged = true; }
                    else carry = line.image;
                }
                if (sceneChanged) { log.Add("전용 CG 연결: " + sc.title); changed = true; }
            }
            return changed;
        }

        /// <summary>G04 뉴스 손실 CG 의 빈 화면 위치(ART-0067·0068 에서 측정)에 차트·기사 합성을 켠다. 직접 바꾼 영역은 유지.</summary>
        static bool EnsureNewsScreenOverlay(GameConfig cfg, List<string> log)
        {
            var sc = cfg.Scene("CS_news_was_true");
            var g04 = AssetDatabase.LoadAssetAtPath<Sprite>(CgFolder + "cg_news_was_true_g04_v001.png");
            if (sc == null || g04 == null || sc.image != g04 || sc.screenOverlay) return false;
            sc.screenOverlay = true;
            sc.screenRect = new Rect(0.598f, 0.395f, 0.332f, 0.36f);
            log.Add("화면 합성: " + sc.title);
            return true;
        }

        /// <summary>
        /// 7일 점검(2026-12-03)에서 찾은 문제 보정.
        /// · 첫날의 끝: 첫날 밤에만 열리는 필수 일상 장면인데 다른 신규 장면에 대표 재생을 빼앗기면 다시 볼 수 없다.
        ///   기획서의 대표 장면 순서(서사 진행에 필요한 장면 → 큰 사건 → 일반 반응)에 맞춰 최우선으로 둔다.
        /// · 다음 집에서는: 시작 현금 300만 원 변경 뒤 '순자금 300만 원' 임시 조건이 첫날부터 충족된다.
        ///   시작 자금을 뺀 생활 진척액 300만 원으로 바꾼다 (값은 여전히 임시).
        /// </summary>
        static bool EnsureSceneTuning(GameConfig cfg, List<string> log)
        {
            bool changed = false;
            var daily = cfg.Scene(DailySceneId);
            if (daily != null && daily.priority < 100) { daily.priority = 100; log.Add("첫날의 끝: 대표 재생 최우선"); changed = true; }
            var home = cfg.Scene("CS_next_home");
            if (home != null)
                foreach (var c in home.conditions.items)
                    if (c.stat == "net_financial_assets_excluding_starting_debt")
                    {
                        c.stat = "life_progress";
                        home.conditionText = "밤 종료 시 생활 진척액 3,000,000원 이상 (이사 목표 임시값)";
                        log.Add("다음 집에서는: 조건을 생활 진척액으로");
                        changed = true;
                    }
            return changed;
        }

        const string RoomDayPath = "Assets/Art/Backgrounds/bg_home_stage01_day_v002.png";
        const string RoomNightPath = "Assets/Art/Backgrounds/bg_home_stage01_night_v002.png";
        const string CounterFrontPath = "Assets/Art/Props/Store/prop_store_counter_front_v001.png";

        /// <summary>
        /// 하루 플레이 상세 설계(2026-12-03): 음식 품목(비상식·집밥·배달), 편의점 결제 대사·보너스 규칙,
        /// 방 배경과 가구 그림 내용 영역·방에서 보일 높이. 사용자가 이미 고친 값은 덮지 않는다.
        /// </summary>
        static bool EnsureDailyPlay(GameConfig cfg, List<string> log)
        {
            bool changed = false;
            var items = cfg.balance.condition.items;
            System.Func<string, RecoveryItemCfg> find = k => items.Find(x => x != null && x.key == k);
            if (find("home_basic") == null)
            {
                items.Insert(0, new RecoveryItemCfg { key = "home_basic", name = "집의 비상식", price = 0, restore = 8, limitPerNight = 1, isMeal = true, description = "집에 늘 있는 간단한 먹거리. 무료, 하루 식사로 인정." });
                items.Insert(1, new RecoveryItemCfg { key = "home_cooked", name = "간단한 집밥", price = 6000, restore = 18, limitPerNight = 1, isMeal = true, happiness = 2, description = "밥과 반찬 몇 가지." });
                var meal = find("meal");
                if (meal != null) { meal.name = "따뜻한 식사"; meal.isMeal = true; meal.happiness = 4; meal.description = "크게 회복하고 한동안 소모가 줄어요."; }
                items.Insert(meal != null ? items.IndexOf(meal) + 1 : 2, new RecoveryItemCfg { key = "delivery_fav", name = "좋아하는 배달 음식", price = 14000, restore = 25, limitPerNight = 1, isMeal = true, happiness = 8, reduceDrainTicks = 60, reduceDrainMult = 0.6f, description = "오늘은 먹고 싶은 걸로." });
                var snack = find("snack");
                if (snack != null) { snack.happiness = 1; snack.happinessFirstOnly = true; snack.description = "소량 즉시 회복. 식사로 치지 않아요."; }
                var drink = find("energy_drink");
                if (drink != null) drink.description = "잠시 컨디션 감소를 막아요. 연속으로 마실수록 효과가 줄고, 식사로 치지 않아요.";
                log.Add("음식: 비상식·집밥·배달, 식사 인정 표시");
                changed = true;
            }

            var job = cfg.job;
            foreach (var p in job.payments)
            {
                if (p == null) continue;
                int k = p.lines.IndexOf("이걸로 계산해 주세요.");
                if (k >= 0) { p.lines[k] = "카드로 계산해 주세요."; changed = true; log.Add("편의점: 카드 대사 명확화"); }
                if (p.id == "mobile" && p.label == "간편결제") { p.label = "간편결제 (폰·바코드)"; changed = true; }
                if (p.id == "card" && p.label == "카드") { p.label = "카드 결제"; changed = true; }
                if (p.id == "cash" && p.label == "현금") { p.label = "현금 결제"; changed = true; }
            }
            if (job.perfectMinCustomers == 3) { job.perfectMinCustomers = 1; changed = true; }

            if (cfg.shop.roomDay == null)
            {
                cfg.shop.roomDay = AssetDatabase.LoadAssetAtPath<Sprite>(RoomDayPath);
                if (cfg.shop.roomDay != null) { changed = true; log.Add("방: 새 낮 배경"); }
            }
            if (cfg.shop.roomNight == null)
            {
                cfg.shop.roomNight = AssetDatabase.LoadAssetAtPath<Sprite>(RoomNightPath);
                if (cfg.shop.roomNight != null) { changed = true; log.Add("방: 새 밤 배경"); }
            }

            // 가구: 그림 내용 영역과 방에서 보일 높이 (실제 크기 비율에 맞춘 시작값)
            var heights = new Dictionary<string, float>
            {
                { "desk_old", 250 }, { "desk_wood", 262 }, { "desk_l", 270 },
                { "pc_old_laptop", 88 }, { "pc_monitor", 150 }, { "pc_dual", 165 },
                { "chair_cushion", 300 }, { "chair_ergonomic", 345 },
                { "light_stand", 150 }, { "light_mood", 175 },
                { "deco_plant", 115 }, { "deco_plush", 95 },
            };
            foreach (var it in cfg.shop.items)
            {
                if (it == null || it.image == null) continue;
                if (it.contentMin == Vector2.zero && it.contentMax == Vector2.one)
                {
                    var r = UIBuilder.ContentRectOf(it.image);
                    it.contentMin = r.min; it.contentMax = r.max;
                    changed = true;
                }
                float h;
                if (it.roomHeight <= 0 && heights.TryGetValue(it.id, out h)) { it.roomHeight = h; changed = true; }
            }

            // 가구 가격: 하루 플레이 상세 설계 4장 대응표 (화분 3만·스탠드 8만·좋은 의자 25만·새 책상 60만·모니터 세트 120만).
            // 이전 기본값 그대로일 때만 바꾼다. 무드등은 표에 없어 스탠드보다 비싼 임시값.
            var prices = new Dictionary<string, long[]>
            {
                { "deco_plant", new long[] { 15000, 30000 } }, { "light_stand", new long[] { 25000, 80000 } },
                { "light_mood", new long[] { 70000, 150000 } }, { "chair_ergonomic", new long[] { 260000, 250000 } },
                { "desk_l", new long[] { 320000, 600000 } }, { "pc_dual", new long[] { 450000, 1200000 } },
            };
            foreach (var it in cfg.shop.items)
            {
                long[] pr;
                if (it != null && prices.TryGetValue(it.id, out pr) && it.price == pr[0]) { it.price = pr[1]; changed = true; }
            }
            return changed;
        }

        static Transform FindChildDeep(Transform root, string path)
        {
            var direct = root.Find(path);
            if (direct != null) return direct;
            foreach (Transform c in root) { var r = FindChildDeep(c, path); if (r != null) return r; }
            return null;
        }

        /// <summary>
        /// 배달·과외 알바 (하루 플레이 상세 설계 3장): config/job.json 의 delivery·tutor 값(과외 문제 목록 포함)을 처음 한 번 가져오고,
        /// 지도 아이콘(ART-0085)·지도 바탕(ART-0086)·과외 배경(ART-0087)·수강생(기존 백소은 손님 그림)을 연결한다.
        /// </summary>
        static bool EnsurePartTimeJobs(GameConfig cfg, List<string> log)
        {
            bool changed = false;
            if (cfg.job.tutor.problems.Count == 0)
            {
                string path = System.IO.Path.Combine(System.IO.Directory.GetParent(Application.dataPath).FullName, "config/job.json");
                if (System.IO.File.Exists(path))
                {
                    var tree = MiniJson.Parse(System.IO.File.ReadAllText(path));
                    var d = J.Get(tree, "delivery"); if (d != null) ConfigTree.Fill(cfg.job.delivery, d);
                    var tt = J.Get(tree, "tutor"); if (tt != null) ConfigTree.Fill(cfg.job.tutor, tt);
                    if (cfg.job.tutor.problems.Count > 0) { log.Add("알바: 배달·과외 설정과 과외 문제 " + cfg.job.tutor.problems.Count + "개"); changed = true; }
                }
            }
            var dc = cfg.job.delivery;
            System.Func<Sprite, string, Sprite> load = (cur, p) => cur != null ? cur : AssetDatabase.LoadAssetAtPath<Sprite>(p);
            const string dir = "Assets/Art/Jobs/Delivery/";
            var before = new Object[] { dc.ground, dc.store, dc.apartment, dc.office, dc.house, dc.rider, dc.cone, cfg.job.tutor.background, cfg.job.tutor.student };
            dc.ground = load(dc.ground, dir + "bg_delivery_ground_v001.png");
            dc.store = load(dc.store, dir + "icon_delivery_store_v001.png");
            dc.apartment = load(dc.apartment, dir + "icon_delivery_apartment_v001.png");
            dc.office = load(dc.office, dir + "icon_delivery_office_v001.png");
            dc.house = load(dc.house, dir + "icon_delivery_house_v001.png");
            dc.rider = load(dc.rider, dir + "icon_delivery_rider_v001.png");
            dc.cone = load(dc.cone, dir + "icon_delivery_cone_v001.png");
            cfg.job.tutor.background = load(cfg.job.tutor.background, "Assets/Art/Backgrounds/bg_tutor_room_v001.png");
            cfg.job.tutor.student = load(cfg.job.tutor.student, "Assets/Art/Characters/Customers/chr_baek_soeun_customer_v001.png");
            var after = new Object[] { dc.ground, dc.store, dc.apartment, dc.office, dc.house, dc.rider, dc.cone, cfg.job.tutor.background, cfg.job.tutor.student };
            for (int i = 0; i < before.Length; i++) if (before[i] != after[i]) { changed = true; }
            // 공사장 일용직 (ART-0088~0091)
            var cc = cfg.job.construction;
            const string cdir = "Assets/Art/Jobs/Construction/";
            var cb = new Object[] { cc.background, cc.pile, cc.bag, cc.platform, cc.worker, cc.workerEmpty, cc.puff };
            cc.background = load(cc.background, cdir + "bg_construction_site_v001.png");
            cc.pile = load(cc.pile, cdir + "icon_construction_pile_v001.png");
            cc.bag = load(cc.bag, cdir + "icon_construction_bag_v001.png");
            cc.platform = load(cc.platform, cdir + "icon_construction_platform_v001.png");
            cc.worker = load(cc.worker, cdir + "chr_yoon_seoha_construction_carry_v001.png");
            cc.workerEmpty = load(cc.workerEmpty, cdir + "chr_yoon_seoha_construction_walk_v001.png");
            cc.puff = load(cc.puff, cdir + "icon_construction_puff_v001.png");
            var ca = new Object[] { cc.background, cc.pile, cc.bag, cc.platform, cc.worker, cc.workerEmpty, cc.puff };
            for (int i = 0; i < cb.Length; i++) if (cb[i] != ca[i]) { changed = true; }
            // 근무표 방식에서는 완료 횟수 해금을 쓰지 않는다 (설정 에셋의 예전 값 정리)
            if (cfg.job.delivery.unlockJobsDone != 0 || cfg.job.tutor.unlockJobsDone != 0) { cfg.job.delivery.unlockJobsDone = 0; cfg.job.tutor.unlockJobsDone = 0; changed = true; }
            return changed;
        }

        /// <summary>브라우저 즐겨찾기 타일의 사이트 로고 (ART-0080·0081).</summary>
        static bool EnsureSiteLogos(GameConfig cfg, List<string> log)
        {
            bool changed = false;
            var s = cfg.names.sites;
            if (s.news.logo == null) { s.news.logo = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/Sites/ui_site_news_logo_v001.png"); if (s.news.logo != null) { log.Add("로고: 뉴스 사이트"); changed = true; } }
            if (s.community.logo == null) { s.community.logo = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/Sites/ui_site_community_logo_v001.png"); if (s.community.logo != null) { log.Add("로고: 커뮤니티"); changed = true; } }
            return changed;
        }

        /// <summary>이미 만든 씬의 즐겨찾기 타일 로고 자리에 스프라이트 연결을 붙인다.</summary>
        static bool BindSiteLogos(Transform desktop)
        {
            if (desktop == null) return false;
            bool changed = false;
            foreach (var tr in desktop.GetComponentsInChildren<Transform>(true))
            {
                string key = tr.name == "Tile_News" ? "news_logo" : tr.name == "Tile_Community" ? "comm_logo" : null;
                if (key == null) continue;
                var logo = tr.Find("Logo");
                if (logo == null) continue;
                var b = logo.GetComponent<BindImage>();
                if (b != null && b.spriteKey == key) continue;
                if (b == null) b = logo.gameObject.AddComponent<BindImage>();
                b.spriteKey = key;
                var img = logo.GetComponent<UnityEngine.UI.Image>();
                if (img != null) { img.type = UnityEngine.UI.Image.Type.Simple; img.preserveAspect = true; }
                var ph = logo.Find("Placeholder");
                b.placeholder = ph != null ? ph.gameObject : null;
                changed = true;
            }
            return changed;
        }

        /// <summary>앱 목록에 투자일지(이름·아이콘)를 더한다. 아이콘 파일이 생기면 빈 아이콘 칸만 채운다.</summary>
        static bool EnsureJournalApp(GameConfig cfg, List<string> log)
        {
            bool changed = false;
            var app = cfg.App("journal");
            if (app == null) { app = new AppCfg { key = "journal", name = "투자일지" }; cfg.theme.apps.Add(app); log.Add("앱: 투자일지"); changed = true; }
            if (app.icon == null)
            {
                var icon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/Icons/ui_icon_journal_v001.png");
                if (icon != null) { app.icon = icon; changed = true; }
            }
            return changed;
        }

        /// <summary>브라우저 첫 안내에 "읽는 동안에도 시장이 느리게 흐른다"를 더한다 (감속 열람 규칙).</summary>
        static bool EnsureBrowseTutorial(GameConfig cfg, List<string> log)
        {
            foreach (var t in cfg.dialogue.tutorial)
            {
                if (t.key != "browser") continue;
                foreach (var l in t.lines) if (l.text != null && l.text.Contains("느리게")) return false;
                t.lines.Add(L("", "글을 읽는 동안에도 시장은 멈추지 않고 느리게 흘러가. 주문은 증권 앱으로 돌아가서 해.", "normal"));
                log.Add("안내: 브라우저 감속 진행");
                return true;
            }
            return false;
        }

        /// <summary>보관으로 돌린 그림이 줄에 남아 있으면 새 버전으로 바꾼다.</summary>
        static bool UpgradeLineImage(GameConfig cfg, string sceneId, string oldFile, string newFile, List<string> log)
        {
            var sc = cfg.Scene(sceneId);
            var oldS = AssetDatabase.LoadAssetAtPath<Sprite>(CgFolder + oldFile + ".png");
            var newS = AssetDatabase.LoadAssetAtPath<Sprite>(CgFolder + newFile + ".png");
            if (sc == null || oldS == null || newS == null) return false;
            bool changed = false;
            foreach (var l in sc.lines) if (l != null && l.image == oldS) { l.image = newS; changed = true; }
            if (changed) log.Add("그림 교체: " + sc.title);
            return changed;
        }

        static bool EnsureStoryScene(CutsceneConfig cs, List<string> log, string id, string title, string conditionText, params LineCfg[] lines)
        {
            foreach (var s in cs.scenes) if (s != null && s.id == id) return false;
            cs.scenes.Add(new SceneCfg
            {
                id = id, title = title, category = "생활", priority = 0, repeatable = false, countsForCollection = false,
                hint = conditionText, conditionText = conditionText + " (생활 성장 선택지에서 재생)",
                lines = new List<LineCfg>(lines)
            });
            log.Add("생활 선택 장면: " + title);
            return true;
        }

        static LineCfg L(string text, string expr) { return new LineCfg { speaker = "서하", text = text, expression = expr }; }

        /// <summary>
        /// 행복도 대사·밤 장면 (하루 플레이 상세 설계 2장). 장면은 기존 방(밤) 배경 + 서하 입상으로 짧게 연출하고,
        /// 필수 스토리보다 먼저 재생하지 않도록 우선순위를 낮게 둔다. 호감도·연애 조건은 쓰지 않는다.
        /// </summary>
        static bool EnsureHappinessContent(GameConfig cfg, List<string> log)
        {
            bool changed = false;
            var d = cfg.dialogue;
            changed |= Reaction(d, "life_walk", log, L("밤공기 좋다. 머리가 좀 맑아졌어.", "happy"), L("동네 한 바퀴만 돌았는데 기분이 다르네.", "normal"));
            changed |= Reaction(d, "life_rest", log, L("음악 틀어 놓고 잠깐 누워 있자.", "normal"), L("아무것도 안 하는 시간도 필요해.", "happy"));
            changed |= Reaction(d, "life_hobby", log, L("오늘은 나를 위해 조금 썼어. 후회 안 해.", "happy"), L("좋아하는 걸 하니까 시간이 금방 가네.", "happy"));
            changed |= Reaction(d, "morning_low_happiness", log, L("…일어나기 싫다. 그래도 밥부터 챙겨 먹자.", "sad"), L("요즘 좀 지쳤나 봐. 오늘은 천천히 가자.", "tired"));
            changed |= Reaction(d, "morning_high_happiness", log, L("잘 잤다! 오늘도 해 보자.", "happy"), L("기분 좋은 아침이야.", "happy"));
            changed |= Reaction(d, "use_home_basic", log, L("간단하지만 배는 채웠어.", "normal"));
            changed |= Reaction(d, "use_home_cooked", log, L("밥이랑 반찬 몇 가지. 이 정도면 충분해.", "happy"));
            changed |= Reaction(d, "use_delivery_fav", log, L("오늘은 먹고 싶은 걸로! 이건 사치 아니야.", "happy"));

            var cs = cfg.cutscenes;
            System.Func<string, bool> has = id => cs.scenes.Exists(s => s != null && s.id == id);
            var bg = cfg.shop.roomNight != null ? cfg.shop.roomNight : cfg.shop.roomDay;
            if (!has("CS_small_happiness"))
            {
                var sc = new SceneCfg
                {
                    id = "CS_small_happiness", title = "소소한 행복", category = "생활", priority = 18, repeatable = true, countsForCollection = true,
                    image = bg, useCharacterLayer = true,
                    hint = "밥을 챙기고, 하루를 마무리하는 시간도 가져 보자.",
                    conditionText = "밤 행복도 80 이상 · 식사 완료 · 생활 행동 완료",
                    lines = new List<LineCfg>
                    {
                        L("밥도 먹었고, 산책도 했고… 오늘은 좀 괜찮은 하루였어.", "happy"),
                        L("빚은 그대로인데, 이상하게 마음이 가벼워.", "normal"),
                        L("이런 날이 조금씩 늘어나면 좋겠다.", "happy"),
                    }
                };
                sc.conditions.items.Add(C("happiness", CompareOp.GreaterOrEqual, 80));
                sc.conditions.items.Add(C("meal_done_today", CompareOp.Equal, 1));
                sc.conditions.items.Add(C("life_action_done_today", CompareOp.Equal, 1));
                cs.scenes.Add(sc);
                log.Add("밤 장면: 소소한 행복");
                changed = true;
            }
            if (!has("CS_dinner_again"))
            {
                var sc = new SceneCfg
                {
                    id = "CS_dinner_again", title = "다시 챙긴 저녁", category = "생활", priority = 22, repeatable = true, countsForCollection = true,
                    image = bg, useCharacterLayer = true,
                    hint = "기운 없는 날에도 저녁 한 끼부터.",
                    conditionText = "아침 행복도 30 미만 → 밤 40 이상 회복 · 식사 완료",
                    lines = new List<LineCfg>
                    {
                        L("아침엔 아무것도 하기 싫었는데.", "tired"),
                        L("따뜻한 거 먹으니까 조금 살 것 같아.", "normal"),
                        L("내일도 이렇게 하나씩 챙기자.", "happy"),
                    }
                };
                sc.conditions.items.Add(C("happiness_morning", CompareOp.Less, 30));
                sc.conditions.items.Add(C("happiness", CompareOp.GreaterOrEqual, 40));
                sc.conditions.items.Add(C("meal_done_today", CompareOp.Equal, 1));
                cs.scenes.Add(sc);
                log.Add("밤 장면: 다시 챙긴 저녁");
                changed = true;
            }
            return changed;
        }

        static Sprite FindSprite(string nameStart)
        {
            foreach (var guid in AssetDatabase.FindAssets(nameStart + " t:Sprite"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path).StartsWith(nameStart)) return AssetDatabase.LoadAssetAtPath<Sprite>(path);
            }
            return null;
        }

        /// <summary>알바 7종: 카페 재료·메뉴, 새 알바 그림, 퇴근 장면(SCN_JOB) 대사와 갤러리 장면.</summary>
        /// <summary>사운드 기획 SND-001~022 예약 슬롯. 음원은 넣지 않는다 (파일 선정·권리 확인 전). 있는 슬롯은 건드리지 않는다.</summary>
        static bool EnsureSoundSlots(GameConfig cfg, List<string> log)
        {
            if (cfg.sound == null) cfg.sound = new SoundConfig();
            string[,] defs =
            {
                { "SND-001", "bgm_home", "1", "0.08", "집·저녁 준비·생활 배경음 (결산 전 집 화면 포함)" },
                { "SND-002", "bgm_job", "1", "0.08", "알바 7종 공용 배경음" },
                { "SND-003", "bgm_market", "1", "0.08", "장중·결산·밤 장면 배경음, 낮게" },
                { "SND-004", "ui_click", "0", "0.06", "일반 버튼 선택" },
                { "SND-005", "ui_open", "0", "0.12", "앱·패널·확인 창 열기" },
                { "SND-006", "ui_close", "0", "0.12", "닫기·취소" },
                { "SND-007", "ui_invalid", "0", "0.25", "허용되지 않는 입력 (실패 사유 알림과 함께)" },
                { "SND-008", "ui_success", "0", "0.15", "행동·과제 성공, 알바 공용" },
                { "SND-009", "job_wrong", "0", "0.25", "알바 오답·누락" },
                { "SND-010", "feed_new", "0", "2.5", "새 공개 글 알림, 간격 안의 글은 묶어서 한 번" },
                { "SND-011", "unlock", "0", "1.0", "가구 구매·새 장면·테마 해금" },
                { "SND-012", "job_store_scan", "0", "0.05", "편의점 바코드 스캔" },
                { "SND-013", "job_construction_warn", "0", "0.3", "공사장 휘청임 막대가 나타날 때" },
                { "SND-014", "job_delivery_arrive", "0", "0.3", "배달 목적지 처리" },
                { "SND-015", "job_tutor_submit", "0", "0.3", "과외 확인 문제 정답 제출" },
                { "SND-016", "job_cafe_ingredient", "0", "0.05", "카페 재료 넣기" },
                { "SND-017", "job_office_submit", "0", "0.2", "사무보조 문서 정확히 제출" },
                { "SND-018", "job_warehouse_drop", "0", "0.08", "물류센터 상자를 맞는 구역에" },
                { "SND-019", "trade_buy", "0", "0.15", "매수 체결 확정 뒤" },
                { "SND-020", "trade_sell", "0", "0.15", "매도 체결 확정 뒤 (손익과 무관한 같은 톤)" },
                { "SND-021", "market_open", "0", "1.0", "오늘 거래 시작 확정" },
                { "SND-022", "market_close", "0", "1.0", "장 마감·조기 종료 결산 확정 (하루 1회)" },
            };
            int added = 0;
            for (int i = 0; i < defs.GetLength(0); i++)
            {
                bool has = false;
                foreach (var sl in cfg.sound.slots) if (sl != null && sl.id == defs[i, 0]) has = true;
                if (has) continue;
                cfg.sound.slots.Add(new SoundSlotCfg
                {
                    id = defs[i, 0], key = defs[i, 1], bgm = defs[i, 2] == "1", clip = null, volume = 1f,
                    minInterval = float.Parse(defs[i, 3], System.Globalization.CultureInfo.InvariantCulture), note = defs[i, 4]
                });
                added++;
            }
            if (added > 0) log.Add("사운드: SND 예약 슬롯 " + added + "종 (음원 없음)");
            return added > 0;
        }

        static bool EnsureSevenJobs(GameConfig cfg, List<string> log)
        {
            bool changed = false;
            var sch = cfg.job.schedule;
            if (sch.note != null && sch.note.StartsWith("미리 정해진 이번 주 아침 알바예요"))
            {
                sch.note = "날마다 두 알바 중 하나를 미리 골라 둘 수 있어요. 아침에 근무를 시작하기 전까지는 바꿀 수 있고, 쉬는 건 언제든 가능해요.";
                log.Add("근무표 안내 문구"); changed = true;
            }
            var cafe = cfg.job.cafe;
            if (cafe.ingredients.Count == 0)
            {
                System.Action<string, string, string> ing = (id, name, color) => cafe.ingredients.Add(new CafeIngredientCfg { id = id, name = name, color = color });
                ing("ice", "얼음", "#E3F4FF"); ing("milk", "우유", "#FFFFFF"); ing("shot", "에스프레소 샷", "#F1E2D3");
                ing("strawberry", "딸기 베이스", "#FFE0E6"); ing("choco", "초코 소스", "#EBDCCF"); ing("cream", "휘핑 토핑", "#FFF8EE");
                ing("matcha", "말차 가루", "#E2F2D9");
                log.Add("카페: 재료 7종"); changed = true;
            }
            if (cafe.menus.Count == 0)
            {
                System.Action<string, string, string, bool, string[]> menu = (id, name, color, iced, steps) =>
                    cafe.menus.Add(new CafeMenuCfg { id = id, name = name, color = color, iced = iced, steps = new List<string>(steps) });
                menu("ice_latte", "아이스 라테", "#E3F4FF", true, new[] { "ice", "milk", "shot" });
                menu("strawberry_latte", "딸기 라테", "#FFE6EC", true, new[] { "strawberry", "milk", "cream" });
                menu("hot_choco", "핫 초코", "#F1E4D8", false, new[] { "choco", "milk", "cream" });
                menu("iced_matcha", "아이스 말차", "#E6F4DE", true, new[] { "ice", "matcha", "milk" });
                log.Add("카페: 메뉴 4종"); changed = true;
            }
            System.Func<Sprite, string, Sprite> load = (cur, p) => cur != null ? cur : AssetDatabase.LoadAssetAtPath<Sprite>(p);
            var oc = cfg.job.office; var wc = cfg.job.warehouse;
            var before = new List<Object> { oc.background, cafe.background, cafe.icedCup, cafe.hotCup, wc.background, wc.conveyor, wc.box, wc.cart, wc.sparkle };
            foreach (var i in cafe.ingredients) before.Add(i.icon);
            oc.background = load(oc.background, "Assets/Art/Jobs/Office/bg_office_desk_v001.png");
            cafe.background = load(cafe.background, "Assets/Art/Jobs/Cafe/bg_cafe_counter_v001.png");
            cafe.icedCup = load(cafe.icedCup, "Assets/Art/Jobs/Cafe/icon_cafe_iced_cup_v001.png");
            cafe.hotCup = load(cafe.hotCup, "Assets/Art/Jobs/Cafe/icon_cafe_mug_v001.png");
            foreach (var i in cafe.ingredients) i.icon = load(i.icon, "Assets/Art/Jobs/Cafe/icon_cafe_" + i.id + "_v001.png");
            wc.background = load(wc.background, "Assets/Art/Jobs/Warehouse/bg_warehouse_v001.png");
            wc.conveyor = load(wc.conveyor, "Assets/Art/Jobs/Warehouse/icon_warehouse_conveyor_v001.png");
            wc.box = load(wc.box, "Assets/Art/Jobs/Warehouse/icon_warehouse_box_v001.png");
            wc.cart = load(wc.cart, "Assets/Art/Jobs/Warehouse/icon_warehouse_cart_v001.png");
            wc.sparkle = load(wc.sparkle, "Assets/Art/Jobs/Warehouse/icon_warehouse_sparkle_v001.png");
            var after = new List<Object> { oc.background, cafe.background, cafe.icedCup, cafe.hotCup, wc.background, wc.conveyor, wc.box, wc.cart, wc.sparkle };
            foreach (var i in cafe.ingredients) after.Add(i.icon);
            for (int i = 0; i < before.Count; i++) if (before[i] != after[i]) { changed = true; }

            // 퇴근 장면 (분기별 스토리 및 일러스트 기획 SCN_JOB). 전용 포즈(P18~P24)가 나오기 전까지는 알바 배경 + 입상으로 연출한다.
            var snaps = cfg.job.snaps;
            System.Action<string, string, string, string, string, string, string> snap = (kind, id, normal, perform, tired, mistake, mkind) =>
            {
                if (snaps.Exists(x => x != null && x.kind == kind)) return;
                snaps.Add(new JobSnapCfg { kind = kind, sceneId = id, lineNormal = normal, linePerform = perform, lineTired = tired, lineMistake = mistake, mistakeKind = mkind });
                log.Add("퇴근 장면 대사: " + kind); changed = true;
            };
            snap("store", "SCN_JOB_STORE", "근무 끝. 오늘 번 건 집에서 차분히 확인하자.", "오늘 꽤 잘 정리했네. 내 예산도 이렇게 맞아 주면 좋겠다.", "손님한테 쓰던 밝은 목소리도 잠깐 퇴근.", "다음엔 결제 방법부터 한 번 더.", "payment");
            snap("construction", "SCN_JOB_CONSTRUCTION", "오늘 몫은 여기까지. 저녁은 앉아서 시작하자.", "옮긴 만큼 쌓이는 건, 바로 보여서 좋네.", "짐은 내려놨는데 어깨는 아직 근무 중이네.", "다음엔 내가 버틸 만큼만 들자.", "drop");
            snap("delivery", "SCN_JOB_DELIVERY", "이제 내 목적지는 집.", "오늘 익힌 길은 다음에도 기억해 둬야지.", "앉아서 보는 화면이 이렇게 반가울 줄이야.", "다음엔 그 갈림길부터 다시 보자.", "late");
            snap("tutor", "SCN_JOB_TUTOR", "설명했던 건 정리 끝. 내 생각도 한 줄 남겨 볼까.", "오늘은 설명이 잘 통했네. 내 선택도 말로 설명할 수 있으면 좋겠다.", "말은 많이 했으니까, 이제는 잠깐 조용히.", "나도 다시 읽으니까 보이네.", "wrong");
            snap("cafe", "SCN_JOB_CAFE", "여기는 순서를 맞추면 완성이네. 집에 가면 내 순서를 정해 보자.", "손이 좀 익었네. 내일도 이 느낌 기억해 두자.", "컵은 반듯하게. 어깨는 조금 느슨하게.", "순서 하나가 달랐구나. 다음엔 완성 전에 확인.", "wrong");
            snap("office", "SCN_JOB_OFFICE", "오늘 문서는 여기까지. 내 예산도 한 번 확인하고.", "같은지 다른지 확인하는 건 자신 있지.", "작은 글씨는 잠깐 쉬었다 보자.", "한 번 더 봤으면 보였겠다. 내일은 제출 전에.", "wrong");
            snap("warehouse", "SCN_JOB_WAREHOUSE", "오늘 물건은 정리 끝. 이제 내 시간도 정리하자.", "하나씩 끝나는 게 보여서 좋네.", "장갑부터 내려놓고, 잠깐 손에 힘 빼기.", "다음엔 라벨을 먼저 보고 움직이자.", "missort");

            var cs = cfg.cutscenes;
            var store = FindSprite("bg_store");
            var room = cfg.shop.roomDay;
            var bgOf = new Dictionary<string, Sprite>
            {
                { "store", store }, { "construction", cfg.job.construction.background }, { "delivery", room },
                { "tutor", cfg.job.tutor.background }, { "cafe", cafe.background }, { "office", oc.background }, { "warehouse", wc.background },
            };
            var titles = new Dictionary<string, string>
            {
                { "store", "거스름돈은 자신 있는데" }, { "construction", "안전모를 내려놓는 저녁" }, { "delivery", "마지막 목적지는 집" },
                { "tutor", "남의 풀이, 내 메모" }, { "cafe", "레시피는 순서대로" }, { "office", "숫자를 고치던 손" }, { "warehouse", "오늘의 마지막 분류" },
            };
            foreach (var sc in snaps)
            {
                if (sc == null || string.IsNullOrEmpty(sc.sceneId)) continue;
                var scene = cs.scenes.Find(x => x != null && x.id == sc.sceneId);
                if (scene == null)
                {
                    string title; titles.TryGetValue(sc.kind, out title);
                    scene = new SceneCfg
                    {
                        id = sc.sceneId, title = title ?? sc.sceneId, category = "알바 일상", priority = 0, repeatable = true, countsForCollection = true,
                        useCharacterLayer = true, hint = "이 알바를 끝까지 마쳐 보자.", conditionText = "해당 알바를 끝까지 마친 날 (첫 완료는 항상, 이후 2일 간격)",
                        lines = new List<LineCfg> { L(sc.lineNormal, "normal") },
                    };
                    cs.scenes.Add(scene);
                    log.Add("갤러리: 알바 일상 " + sc.sceneId); changed = true;
                }
                Sprite bg;
                if (scene.image == null && bgOf.TryGetValue(sc.kind, out bg) && bg != null) { scene.image = bg; changed = true; }
                if (sc.kind == "construction" && scene.characterOverride == null && cfg.job.construction.workerEmpty != null) { scene.characterOverride = cfg.job.construction.workerEmpty; changed = true; }
            }
            return changed;
        }

        static bool Reaction(DialogueConfig d, string key, List<string> log, params LineCfg[] lines)
        {
            foreach (var r in d.reactions) if (r != null && r.key == key) return false;
            d.reactions.Add(new ReactionCfg { key = key, lines = new List<LineCfg>(lines) });
            log.Add("반응: " + key);
            return true;
        }
    }
}
