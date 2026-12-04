using System;
using System.Collections.Generic;
using UnityEngine;

namespace StockGame
{
    public enum ScreenId { Title, Home, Job, Desktop, Settlement, Story, Cutscene, Delivery, Tutor, Construction, Office, Cafe, Warehouse }

    public class ModalButton
    {
        public string Label;
        public Action OnClick;
        public bool Primary;
        public ModalButton(string label, bool primary, Action onClick) { Label = label; Primary = primary; OnClick = onClick; }
    }

    public class Modal
    {
        public string Title;
        public string Body;
        public List<ModalButton> Buttons = new List<ModalButton>();
    }

    /// <summary>
    /// 씬의 "GameRoot" 오브젝트. 화면 전환, 모달·알림, 캐릭터 반응, 단축키, 설정 반영을 맡는다.
    /// 화면 오브젝트 연결은 StockGame ▸ UI 만들기가 자동으로 해 준다.
    /// </summary>
    public class GameRoot : MonoBehaviour
    {
        public static GameRoot I;

        [Header("화면 (자동 연결)")]
        public TitleScreen title;
        public HomeScreen home;
        public JobScreen job;
        public DeliveryGame delivery;
        public TutorGame tutor;
        public ConstructionGame construction;
        public OfficeGame office;
        public CafeGame cafe;
        public WarehouseGame warehouse;
        public DesktopScreen desktop;
        public SettlementScreen settlement;
        public StoryScreen story;
        public CutscenePlayer cutscene;
        [Header("겹치는 층")]
        public ModalLayer modalLayer;
        public ToastLayer toastLayer;
        public DebugPanel debugPanel;
        public InfoOverlay infoOverlay;

        public ScreenId Screen = ScreenId.Title;
        readonly List<Modal> modals = new List<Modal>();
        public readonly List<KeyValuePair<string, float>> Toasts = new List<KeyValuePair<string, float>>();

        public string BubbleText;
        public string BubbleExpression = "normal";
        public float BubbleTimer;
        float lastBubbleTime = -999;
        readonly System.Random uiRng = new System.Random();

        public float BlinkTimer;
        public float BlinkDuration;

        ConfigStore store;
        bool configReady;
        bool configDirty;

        public ConfigStore Store { get { return store; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void CheckScene()
        {
            if (FindAnyObjectByType<GameRoot>() == null)
                Debug.LogError("[StockGame] 씬에 GameRoot 가 없습니다. Assets/Scenes/Main.unity 를 열거나 메뉴 StockGame ▸ UI 만들기를 실행하세요.");
        }

        void Awake()
        {
            I = this;
            useGUILayout = false;
            Application.targetFrameRate = 60;
            ContentPaths.Resolve();

            store = new ConfigStore();
            store.Register("companies", "data/companies.json");
            store.Register("events", "data/events.json");
            store.Register("news", "data/news.json");
            store.Register("posts", "data/community_posts.json");
            store.Register("comments", "data/community_comments.json");
            store.Register("story", "data/story_milestones.json");
            Cfg.Store = store;
            store.Reloaded += OnConfigReloaded;
            store.LoadAll();
            InjectGameConfig();
            configReady = true;
            GameConfig.Changed += OnGameConfigChanged;

            var game = new Game();
            Game.I = game;
            game.LoadMeta();
            game.OnToast += Toast;
            game.OnReaction += OnReaction;
            game.OnBlink += d => { BlinkDuration = d; BlinkTimer = d; game.LogBlinkStart(d, MarketSpeed()); };
            Game.PlayLogEnabled = true;   // 직접 플레이 일별 기록 (GameConfig ▸ 개발 ▸ 직접 플레이 일별 기록)
            if (GetComponent<SoundManager>() == null) gameObject.AddComponent<SoundManager>();

            if (GameConfig.Instance == null) Toast("Assets/Resources/GameConfig.asset 이 없습니다. StockGame ▸ 설정 에셋 만들기를 실행하세요.");
            foreach (var err in store.Errors()) Toast("[데이터 오류] " + err);
        }

        void Start()
        {
            if (debugPanel != null) debugPanel.gameObject.SetActive(false);
            if (infoOverlay != null) infoOverlay.gameObject.SetActive(false);
            Go(ScreenId.Title);
        }

        void OnDestroy() { GameConfig.Changed -= OnGameConfigChanged; }

        void OnGameConfigChanged() { configDirty = true; Game.ResetConfigHash(); }

        void InjectGameConfig()
        {
            var cfg = GameConfig.Instance;
            if (cfg == null) return;
            foreach (var kv in cfg.Trees()) store.Inject(kv.Key, kv.Value);
            store.BumpVersion(new List<string>());
        }

        void OnConfigReloaded(List<string> changed)
        {
            if (changed.Count > 0 && configReady) Toast("데이터 다시 불러옴: " + string.Join(", ", changed.ToArray()));
        }

        public void ReloadAll()
        {
            store.LoadAll();
            InjectGameConfig();
            var errs = store.Errors();
            if (errs.Count == 0) Toast("설정과 데이터를 다시 불러왔습니다 (F5)");
            else foreach (var e in errs) Toast("[데이터 오류] " + e);
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (configDirty) { configDirty = false; InjectGameConfig(); }
            float poll = Cfg.F("balance", "dev.hot_reload_poll_seconds", 1f);
            if (poll > 0) store.Poll(dt, poll);

            for (int i = Toasts.Count - 1; i >= 0; i--)
            {
                var t = Toasts[i];
                Toasts[i] = new KeyValuePair<string, float>(t.Key, t.Value - dt);
                if (Toasts[i].Value <= 0) Toasts.RemoveAt(i);
            }
            if (BubbleTimer > 0) BubbleTimer -= dt;
            if (BlinkTimer > 0) { BlinkTimer -= dt; if (BlinkTimer <= 0) Game.I.LogBlinkEnd(); }

            var g = Game.I;
            if (g.S != null && desktop != null)
            {
                bool clear = Screen == ScreenId.Desktop && modals.Count == 0 && !g.UserPaused;
                g.LogRealtime(dt, Screen == ScreenId.Desktop, clear && desktop.Overlay == null && desktop.StockInFront,
                    clear && desktop.Overlay == null && desktop.BrowserInFront, g.UserPaused && g.MarketOpenNow() && g.S.Today.TradingStarted);
            }
            if (g.S != null && MarketShouldRun()) g.Advance(dt, MarketSpeed());
            if (g.S != null && Screen != ScreenId.Title) g.CheckGuideProgress();

            if (modalLayer != null && modalLayer.gameObject.activeSelf != (modals.Count > 0)) modalLayer.gameObject.SetActive(modals.Count > 0);
        }

        /// <summary>시장 시계가 흐르는 조건: 증권 앱이 앞에 있고, 모달·안내가 없고, 일시정지가 아닐 때.</summary>
        /// <summary>
        /// 시장이 흐르는가. 증권 앱이 앞이면 배속대로, 브라우저(뉴스·커뮤니티)가 앞이면 감속해서 계속 흐른다(사용자 확정 규칙).
        /// 그 밖의 앱·바탕화면·메뉴·회복 창·모달·수동 정지에서는 멈춘다 (규칙 미정 부분은 기존 정지 유지).
        /// </summary>
        public bool MarketShouldRun()
        {
            return MarketSpeed() > 0;
        }

        /// <summary>지금 시장 진행 배율. 0 이면 정지.</summary>
        public float MarketSpeed()
        {
            var g = Game.I;
            if (g == null || g.S == null || desktop == null) return 0;
            if (Screen != ScreenId.Desktop || modals.Count > 0) return 0;
            if (g.UserPaused || !g.MarketOpenNow() || !g.S.Today.TradingStarted) return 0;   // 준비 단계: 「오늘 거래 시작」 전에는 정지
            if (desktop.Overlay == "condition") return BrowseSpeed;     // 식사·회복 품목 선택창
            if (desktop.Overlay != null) return 0;                       // 첫 안내·메뉴
            if (desktop.StockInFront) return desktop.Speed;
            if (desktop.BrowserInFront) return BrowseSpeed;
            return 1f;   // 바탕화면·금융·앨범·설정·투자일지: 기본 1배속 (앱 전환을 시장 정지 수단으로 쓰지 못하게)
        }

        /// <summary>정보 탐색 중 배율 (GameConfig ▸ 시장 ▸ 정보 탐색 중 시장 속도).</summary>
        public static float BrowseSpeed { get { return Mathf.Clamp01(Cfg.F("balance", "market.browse_speed", 0.35f)); } }

        public bool BrowsingSlowly { get { return desktop != null && (desktop.BrowserInFront || desktop.Overlay == "condition") && MarketSpeed() > 0; } }

        /// <summary>창이 포커스를 잃으면 장중 시장을 멈춘다 (정보 차단 화면으로 가려짐).</summary>
        void OnApplicationFocus(bool focus)
        {
            var g = Game.I;
            if (!focus && g != null && g.S != null && g.MarketOpenNow() && g.S.Today.TradingStarted) g.UserPaused = true;
        }

        // ───────────────────────── 화면 ─────────────────────────

        /// <summary>알바 결과 「확인」 뒤: 조건이 맞으면 퇴근 장면(SCN_JOB)을 보여 주고 집(저녁 준비)으로.</summary>
        public void AfterJob()
        {
            var scene = Game.I != null ? Game.I.PrepareJobSnap() : null;
            if (scene == null || cutscene == null) { Go(ScreenId.Home); return; }
            Go(ScreenId.Cutscene);
            cutscene.Play(scene, false, () => Go(ScreenId.Home));
        }

        public void Go(ScreenId id)
        {
            Screen = id;
            Set(title, id == ScreenId.Title);
            Set(home, id == ScreenId.Home);
            Set(job, id == ScreenId.Job);
            Set(delivery, id == ScreenId.Delivery);
            Set(tutor, id == ScreenId.Tutor);
            Set(construction, id == ScreenId.Construction);
            Set(office, id == ScreenId.Office);
            Set(cafe, id == ScreenId.Cafe);
            Set(warehouse, id == ScreenId.Warehouse);
            Set(desktop, id == ScreenId.Desktop);
            Set(settlement, id == ScreenId.Settlement);
            Set(story, id == ScreenId.Story);
            Set(cutscene, id == ScreenId.Cutscene);
            SoundManager.Bgm(SoundManager.BgmFor(id));
            if (id == ScreenId.Desktop && desktop != null) desktop.OnEnter();
            if (id == ScreenId.Home && home != null) home.OnEnter();
        }

        static bool TypingInField()
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            var go = es != null ? es.currentSelectedGameObject : null;
            var input = go != null ? go.GetComponent<UnityEngine.UI.InputField>() : null;
            return input != null && input.isFocused;
        }

        static void Set(Component c, bool on) { if (c != null && c.gameObject.activeSelf != on) c.gameObject.SetActive(on); }

        void OnGUI()
        {
            var e = Event.current;
            if (e == null || e.type != EventType.KeyDown) return;
            if (TypingInField()) return;   // 투자일지 메모 등 입력 중에는 단축키를 쓰지 않는다
            switch (e.keyCode)
            {
                case KeyCode.F5: ReloadAll(); e.Use(); break;
                case KeyCode.F1: if (infoOverlay != null) infoOverlay.gameObject.SetActive(!infoOverlay.gameObject.activeSelf); e.Use(); break;
                case KeyCode.F12:
                    if (debugPanel != null && Cfg.B("balance", "dev.debug_panel", true)) debugPanel.gameObject.SetActive(!debugPanel.gameObject.activeSelf);
                    e.Use();
                    break;
                case KeyCode.Escape:
                    if (modals.Count > 0) { modals.RemoveAt(modals.Count - 1); SoundManager.Play("ui_close"); e.Use(); }
                    else if (infoOverlay != null && infoOverlay.gameObject.activeSelf) { infoOverlay.gameObject.SetActive(false); e.Use(); }
                    break;
                case KeyCode.Space:
                    if (Screen == ScreenId.Desktop && modals.Count == 0 && Game.I.S != null) { Game.I.UserPaused = !Game.I.UserPaused; e.Use(); }
                    else if (Screen == ScreenId.Cutscene && cutscene != null) { cutscene.Advance(); e.Use(); }
                    else if (Screen == ScreenId.Construction && construction != null && modals.Count == 0) { construction.Hold(); e.Use(); }
                    break;
                case KeyCode.Alpha1: case KeyCode.Keypad1:
                case KeyCode.Alpha2: case KeyCode.Keypad2:
                case KeyCode.Alpha3: case KeyCode.Keypad3:
                    if (Screen == ScreenId.Construction && construction != null && modals.Count == 0)
                    {
                        int n = e.keyCode == KeyCode.Alpha1 || e.keyCode == KeyCode.Keypad1 ? 1 : (e.keyCode == KeyCode.Alpha2 || e.keyCode == KeyCode.Keypad2 ? 2 : 3);
                        construction.ChooseLoad(n);
                        e.Use();
                    }
                    break;
                case KeyCode.Return:
                    if (Screen == ScreenId.Cutscene && cutscene != null) { cutscene.Advance(); e.Use(); }
                    break;
            }
        }

        // ───────────────────────── 모달 ─────────────────────────

        public bool HasModal { get { return modals.Count > 0; } }
        public Modal TopModal { get { return modals.Count > 0 ? modals[modals.Count - 1] : null; } }

        public Modal ShowModal(string titleText, string body, params ModalButton[] buttons)
        {
            var m = new Modal { Title = titleText, Body = body };
            m.Buttons.AddRange(buttons);
            if (m.Buttons.Count == 0) m.Buttons.Add(new ModalButton("확인", true, null));
            modals.Add(m);
            SoundManager.Play("ui_open");
            if (modalLayer != null) modalLayer.gameObject.SetActive(true);
            return m;
        }

        public void Confirm(string titleText, string body, string yes, Action onYes, string no = "취소")
        {
            ShowModal(titleText, body, new ModalButton(no, false, null), new ModalButton(yes, true, onYes));
        }

        public void ClickModal(int index)
        {
            var m = TopModal;
            if (m == null || index < 0 || index >= m.Buttons.Count) return;
            modals.Remove(m);
            var b = m.Buttons[index];
            if (!b.Primary && m.Buttons.Count > 1) SoundManager.Play("ui_close");
            if (b.OnClick != null) b.OnClick();
        }

        public void CloseAllModals() { modals.Clear(); }

        // ───────────────────────── 알림·반응 ─────────────────────────

        /// <summary>규칙 함수가 돌려준 실패 사유를 알리고 「허용되지 않는 입력」 소리를 낸다. 실패였으면 참.</summary>
        public bool Fail(string err)
        {
            if (string.IsNullOrEmpty(err)) return false;
            Toast(err);
            SoundManager.Play("ui_invalid");
            return true;
        }

        public void Toast(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return;
            var cfg = GameConfig.Instance;
            Toasts.Add(new KeyValuePair<string, float>(msg, cfg != null ? cfg.theme.toastSeconds : 3.5f));
            if (Toasts.Count > 5) Toasts.RemoveAt(0);
        }

        void OnReaction(string trigger)
        {
            if (!Game.I.Settings.Reactions) return;
            var cfg = GameConfig.Instance;
            if (cfg == null) return;
            ReactionCfg r = null;
            foreach (var x in cfg.dialogue.reactions) if (x.key == trigger) r = x;
            if (r == null || r.lines.Count == 0) return;
            bool priority = cfg.dialogue.settings.priorityTriggers.Contains(trigger);
            if (!priority && Time.realtimeSinceStartup - lastBubbleTime < cfg.dialogue.settings.minIntervalSeconds) return;
            var line = r.lines[uiRng.Next(r.lines.Count)];
            Say(line.text, line.expression);
        }

        public void Say(string text, string expression)
        {
            BubbleText = text;
            BubbleExpression = string.IsNullOrEmpty(expression) ? "normal" : expression;
            var cfg = GameConfig.Instance;
            BubbleTimer = cfg != null ? cfg.dialogue.settings.bubbleSeconds : 3.5f;
            lastBubbleTime = Time.realtimeSinceStartup;
        }

        public bool BubbleVisible { get { return BubbleTimer > 0 && !string.IsNullOrEmpty(BubbleText); } }

        public string CurrentExpression()
        {
            if (BubbleTimer > 0) return BubbleExpression;
            var g = Game.I;
            if (g == null || g.S == null) return "normal";
            if (g.StageIndex() >= 2) return "tired";
            // 행복도 표정: 높으면 웃는 얼굴, 낮으면 시무룩 (일상 감정 표현)
            if (g.S.Happiness >= 75) return "happy";
            if (g.S.Happiness < 25) return "sad";
            return "normal";
        }
    }
}
