using System;
using System.Collections.Generic;
using UnityEngine;

namespace StockGame
{
    /// <summary>
    /// 게임 수치·문구·이미지 설정 에셋. Assets/Resources/GameConfig.asset 을 클릭하면 Inspector 에서 고칠 수 있다.
    /// 플레이 중에 바꿔도 바로 반영된다. (플레이 중 바꾼 값도 에셋에 남는다)
    /// </summary>
    [CreateAssetMenu(fileName = "GameConfig", menuName = "StockGame/Game Config")]
    public class GameConfig : ScriptableObject
    {
        [Label("경제·시장·대출·컨디션")] public BalanceConfig balance = new BalanceConfig();
        [Label("편의점 알바")] public JobConfig job = new JobConfig();
        [Label("밤 컷신")] public CutsceneConfig cutscenes = new CutsceneConfig();
        [Label("서하 대사·튜토리얼")] public DialogueConfig dialogue = new DialogueConfig();
        [Label("가구 카탈로그")] public ShopConfig shop = new ShopConfig();
        [Label("테마·색·앱")] public ThemeConfig theme = new ThemeConfig();
        [Label("가상 사이트·닉네임")] public NamesConfig names = new NamesConfig();
        [Label("사운드 (SND 예약 슬롯)")] public SoundConfig sound = new SoundConfig();

        public static event Action Changed;
        static GameConfig instance;

        public static GameConfig Instance
        {
            get
            {
                if (instance == null) instance = Resources.Load<GameConfig>("GameConfig");
                return instance;
            }
        }

        void OnValidate()
        {
            if (Changed != null) Changed();
        }

        public static void NotifyChanged() { if (Changed != null) Changed(); }

        /// <summary>규칙 코드(Cfg)가 읽는 트리로 섹션별 변환.</summary>
        public Dictionary<string, object> Trees()
        {
            return new Dictionary<string, object>
            {
                { "balance", ConfigTree.ToTree(balance) },
                { "job", ConfigTree.ToTree(job) },
                { "cutscenes", ConfigTree.ToTree(cutscenes) },
                { "dialogue", ConfigTree.ToTree(dialogue) },
                { "shop", ConfigTree.ToTree(shop) },
                { "theme", ConfigTree.ToTree(theme) },
                { "names", ConfigTree.ToTree(names) },
            };
        }

        // ── UI 편의 조회 ──
        public Sprite PortraitOf(string expression)
        {
            foreach (var e in dialogue.expressions) if (e.key == expression && e.portrait != null) return e.portrait;
            foreach (var e in dialogue.expressions) if (e.key == "normal") return e.portrait;
            return null;
        }

        public Sprite StandingOf(string expression)
        {
            foreach (var e in dialogue.expressions) if (e.key == expression && e.standing != null) return e.standing;
            foreach (var e in dialogue.expressions) if (e.key == "normal") return e.standing;
            return null;
        }

        public ShopItemCfg ShopItem(string id)
        {
            foreach (var i in shop.items) if (i.id == id) return i;
            return null;
        }

        public SceneCfg Scene(string id)
        {
            if (id == null) return null;
            if (cutscenes.defaultScene != null && cutscenes.defaultScene.id == id) return cutscenes.defaultScene;
            foreach (var s in cutscenes.scenes) if (s.id == id) return s;
            return null;
        }

        public ThemeCfg Theme(string key)
        {
            foreach (var t in theme.themes) if (t.key == key) return t;
            return null;
        }

        public AppCfg App(string key)
        {
            foreach (var a in theme.apps) if (a.key == key) return a;
            return null;
        }
    }

    // ───────────────────────── 조건식 ─────────────────────────

    public enum CompareOp { GreaterOrEqual, Greater, LessOrEqual, Less, Equal, NotEqual }
    public enum MatchMode { All, Any }

    [Serializable]
    public class StatCond
    {
        [StatName, Label("값 이름 (stat)")] public string stat = "trades_today";
        [Label("비교")] public CompareOp op = CompareOp.GreaterOrEqual;
        [Label("기준값")] public double value = 1;

        public static string OpText(CompareOp op)
        {
            switch (op)
            {
                case CompareOp.Greater: return ">";
                case CompareOp.LessOrEqual: return "<=";
                case CompareOp.Less: return "<";
                case CompareOp.Equal: return "==";
                case CompareOp.NotEqual: return "!=";
            }
            return ">=";
        }

        public static CompareOp ParseOp(string s)
        {
            switch (s)
            {
                case ">": return CompareOp.Greater;
                case "<=": return CompareOp.LessOrEqual;
                case "<": return CompareOp.Less;
                case "==": return CompareOp.Equal;
                case "!=": return CompareOp.NotEqual;
            }
            return CompareOp.GreaterOrEqual;
        }
    }

    /// <summary>조건 목록. 비어 있으면 "조건 없음"(null)으로 변환된다.</summary>
    [Serializable]
    public class ConditionSet : IConfigTree
    {
        [Label("모두 만족 / 하나라도")] public MatchMode mode = MatchMode.All;
        [Label("조건")] public List<StatCond> items = new List<StatCond>();

        public int Count() { return items == null ? 0 : items.Count; }

        public object ToTree()
        {
            if (items == null || items.Count == 0) return null;
            var list = new List<object>();
            foreach (var c in items)
                list.Add(new Dictionary<string, object> { { "stat", c.stat }, { "op", StatCond.OpText(c.op) }, { "value", c.value } });
            return new Dictionary<string, object> { { mode == MatchMode.Any ? "any" : "all", list } };
        }

        public void FromTree(object tree)
        {
            items = new List<StatCond>();
            mode = MatchMode.All;
            var d = tree as Dictionary<string, object>;
            if (d == null) return;
            List<object> list = null;
            if (d.ContainsKey("all")) list = J.A(d, "all");
            else if (d.ContainsKey("any")) { list = J.A(d, "any"); mode = MatchMode.Any; }
            else if (d.ContainsKey("stat")) list = new List<object> { d };
            if (list == null) return;
            foreach (var o in list)
                items.Add(new StatCond { stat = J.S(o, "stat", ""), op = StatCond.ParseOp(J.S(o, "op", ">=")), value = J.D(o, "value", 0) });
        }
    }

    // ───────────────────────── 경제·시장 ─────────────────────────

    [Serializable]
    public class BalanceConfig
    {
        public RunCfg run = new RunCfg();
        [Label("경제")] public EconomyCfg economy = new EconomyCfg();
        [Label("시작 부채")] public DebtCfg debt = new DebtCfg();
        [Label("매매")] public TradingCfg trading = new TradingCfg();
        [Label("시장")] public MarketCfg market = new MarketCfg();
        [Label("사건 배정")] public EventsCfg events = new EventsCfg();
        [AsDict, Label("사건 결과별 확률·영향", "weight 0 = 나오지 않음. impact 는 로그 수익 (0.1 ≈ +10%)")] public List<EventOutcomeCfg> eventOutcomes = new List<EventOutcomeCfg>();
        [Label("뉴스·커뮤니티 글 수")] public FeedCfg feed = new FeedCfg();
        [Label("추가 투자 대출")] public LoanCfg loan = new LoanCfg();
        [Label("컨디션")] public ConditionCfg condition = new ConditionCfg();
        [Label("행복도", "하루 플레이 상세 설계 2장. 가격·정보·체결·주문·급여에는 영향 없음")] public HappinessCfg happiness = new HappinessCfg();
        [Label("개발 옵션")] public DevCfg dev = new DevCfg();
    }

    [Serializable] public class RunCfg { [Label("고정 시드", "0 = 매번 다른 시장")] public long fixedSeed; }
    [Serializable] public class EconomyCfg { [Label("시작 현금", "새 게임부터")] public long startingCash = 3000000; }
    [Serializable] public class DebtCfg
    {
        [Label("시작 부채 금액", "새 게임부터")] public long startingDebt = 300000000;
        [Label("상환 버튼 금액")] public List<long> repayOptions = new List<long> { 10000, 50000, 100000 };
    }
    [Serializable] public class TradingCfg
    {
        [Label("수수료율", "0.001 = 0.1%")] public float feeRate = 0.001f;
        [Label("최소 수수료")] public long minFee;
        [Label("매도 세금률")] public float sellTaxRate;
    }

    [Serializable] public class CompanyOverride
    {
        [Label("회사 id")] public string key;
        [Label("시작가 (0 = 무작위)")] public float initialPrice;
        [Label("변동성 배율")] public float volatilityMult = 1;
    }

    [Serializable] public class MarketCfg
    {
        [Label("거래 가능 종목 id", "data/companies.json 의 id. 새 게임부터")] public List<string> tradableCompanyIds = new List<string>();
        [Label("종목 수 (목록이 비었을 때)")] public int tradableCompanyCount = 3;
        [Label("장 시작 시각 (분)", "1260 = 21:00")] public int sessionStartMinute = 1260;
        [Label("하루 장 길이 (분)", "새 게임부터")] public int sessionLengthTicks = 180;
        [Label("캔들 내부 단계 수", "새 게임부터")] public int substepsPerTick = 5;
        [Label("시장 1분 = 실제 몇 초", "작을수록 빠름"), Range(0.05f, 10f)] public float secondsPerTick = 1.2f;
        [Label("배속 버튼")] public List<float> speedOptions = new List<float> { 1, 2, 4 };
        [Label("정보 탐색 중 시장 속도", "브라우저가 앞에 있을 때 기본 1배속 대비 배율 (배속 버튼과 곱하지 않음). 0 = 정지. 확정 규칙은 감속 진행, 배율은 시험값 (기획서: 25~50% 비교)"), Range(0f, 1f)] public float browseSpeed = 0.35f;
        [Label("선택형 연장 거래 (분)", "0 = 연장 없음. 새 게임부터")] public int extensionTicks = 60;
        [Label("연장 제안 시점 (기본 마감 몇 분 전)")] public int extensionOfferBeforeTicks = 10;
        [Label("시작가 범위")] public Vector2 initialPriceRange = new Vector2(1000, 8000);
        [AsDict, Label("종목별 설정")] public List<CompanyOverride> companyOverrides = new List<CompanyOverride>();
        [Label("회차별 변동성 차이")] public float volatilityRunSpread = 0.25f;
        [Label("가격 출렁임 (1분)"), Range(0f, 0.03f)] public float baseVolatilityPerTick = 0.004f;
        [Label("시장 전체 흐름 세기"), Range(0f, 0.01f)] public float marketFactorVolPerTick = 0.0015f;
        [Label("제자리로 돌아오는 힘"), Range(0f, 0.1f)] public float meanReversionPerTick = 0.01f;
        [Label("기본 상승/하락 경향")] public float driftPerTick;
        [Label("관심 집중 시 출렁임 증가")] public float attentionVolBoost = 0.35f;
        [Label("기본 거래량")] public float baseVolumePerTick = 4000;
        [Label("가격 변동 → 거래량")] public float volumeReturnSensitivity = 60;
        [Label("최저 가격")] public float minPrice = 100;
        [Label("호가 단위표", "x = 이 가격 미만, y = 단위")] public List<Vector2> tickSizes = new List<Vector2>();
    }

    [Serializable] public class EventsCfg
    {
        [Label("하루 사건 수 최소")] public int perDayMin = 1;
        [Label("하루 사건 수 최대")] public int perDayMax = 2;
        [Label("공식 발표 시점 (장 시작 후 분)")] public Vector2 officialOffsetTicks = new Vector2(20, 165);
        [Label("소문이 먼저 돌 확률"), Range(0, 1)] public float rumorChance = 0.65f;
        [Label("소문 → 발표 간격 (분)")] public Vector2 rumorLeadTicks = new Vector2(25, 200);
        [Label("소문 없을 때 미리 반영 구간 (분)")] public Vector2 leakWindowTicks = new Vector2(5, 25);
        [Label("발표 → 후속 기사 (분)")] public Vector2 followUpDelayTicks = new Vector2(20, 90);
        [Label("소문 있을 때 선반영 비율")] public Vector2 pricedInWithRumor = new Vector2(0.35f, 0.85f);
        [Label("소문 없을 때 선반영 비율")] public Vector2 pricedInWithoutRumor = new Vector2(0f, 0.4f);
        [Label("소문 기대감 확률"), Range(0, 1)] public float rumorHypeChance = 0.6f;
        [Label("소문 기대감 크기")] public Vector2 rumorHype = new Vector2(0.01f, 0.06f);
        [Label("호재 후 차익 실현 되돌림")] public Vector2 sellTheNewsRatio = new Vector2(0f, 0.6f);
        [Label("발표 순간 반영 비율")] public Vector2 officialJumpShare = new Vector2(0.4f, 0.8f);
        [Label("사건 크기 → 관심도")] public float attentionPerImpact = 12;
        [Label("같은 회사 사건 최소 간격 (분)")] public int minGapBetweenCompanyEvents = 10;
    }

    public enum Tone { positive, neutral, negative }

    [Serializable] public class EventOutcomeCfg
    {
        [Label("결과 id")] public string key;
        [Label("성격")] public Tone tone = Tone.neutral;
        [Label("배정 가중치"), Range(0, 3)] public float weight = 1;
        [Label("가격 영향 범위")] public Vector2 impact = new Vector2(-0.03f, 0.03f);
    }

    [Serializable] public class FeedCfg
    {
        [Label("사건당 소문 글 최소")] public int rumorPostsPerEventMin = 1;
        [Label("사건당 소문 글 최대")] public int rumorPostsPerEventMax = 2;
        [Label("하루 일반 글 최소")] public int generalPostsPerDayMin = 4;
        [Label("하루 일반 글 최대")] public int generalPostsPerDayMax = 7;
        [Label("글당 일반 댓글 최소")] public int generalCommentsPerPostMin = 1;
        [Label("글당 일반 댓글 최대")] public int generalCommentsPerPostMax = 3;
        [Label("게시글 조회수 범위")] public Vector2 postViews = new Vector2(30, 1500);
        [Label("기사 조회수 범위")] public Vector2 newsViews = new Vector2(300, 8000);
    }

    [Serializable] public class LoanCfg
    {
        [Label("대출 사용")] public bool enabled = true;
        [Label("대출 한도")] public long limit = 500000;
        [Label("빌릴 금액 버튼")] public List<long> amountOptions = new List<long> { 100000, 300000, 500000 };
        [Label("상환 버튼 금액")] public List<long> repayOptions = new List<long> { 10000, 50000, 100000 };
        [Label("하루 이자율", "0.01 = 1%")] public float dailyInterestRate = 0.01f;
        [Label("하루 이자 상한")] public long dailyInterestCap = 10000;
        [Label("누적 이자 상한")] public long maxAccumulatedInterest = 100000;
        [Label("만기 (일)")] public int termDays = 5;
        [Label("거래 시작 전에만 대출")] public bool onlyBeforeTradingStarts = true;
        [Label("이 현금 미만일 때만 대출", "0 = 제한 없음")] public long cashThreshold = 150000;
        [Label("연체 시 알바 수입 상환 비율"), Range(0, 1)] public float overdueJobIncomeRatio = 0.3f;
    }

    [Serializable] public class StageCfg : IConfigTree
    {
        [Label("단계 이름")] public string name = "양호";
        [Label("이 값 이상이면 이 단계")] public float min = 70;
        [Label("가장자리 흐림"), Range(0, 1)] public float vignette;
        [Label("눈 감김 있음")] public bool hasBlink;
        [Label("눈 감김 간격 (분)")] public Vector2 blinkIntervalTicks = new Vector2(18, 30);
        [Label("눈 감김 길이 (초)")] public Vector2 blinkDurationSeconds = new Vector2(0.5f, 1f);
        [Label("안내 문구"), TextArea] public string effectText = "";

        public object ToTree()
        {
            var d = new Dictionary<string, object>
            {
                { "name", name }, { "min", (double)min }, { "vignette", (double)vignette }, { "effect_text", effectText }
            };
            if (hasBlink)
                d["blink"] = new Dictionary<string, object>
                {
                    { "interval_ticks", ConfigTree.ToTree(blinkIntervalTicks) },
                    { "duration_seconds", ConfigTree.ToTree(blinkDurationSeconds) }
                };
            return d;
        }

        public void FromTree(object tree)
        {
            name = J.S(tree, "name", name);
            min = (float)J.D(tree, "min", min);
            vignette = (float)J.D(tree, "vignette", 0);
            effectText = J.S(tree, "effect_text", "");
            var b = J.Get(tree, "blink");
            hasBlink = b != null;
            if (hasBlink)
            {
                double a, c;
                J.Range(b, "interval_ticks", 18, 30, out a, out c); blinkIntervalTicks = new Vector2((float)a, (float)c);
                J.Range(b, "duration_seconds", 0.5, 1, out a, out c); blinkDurationSeconds = new Vector2((float)a, (float)c);
            }
        }
    }

    [Serializable] public class RecoveryItemCfg
    {
        [Label("항목 id", "snack / meal / energy_drink")] public string key;
        [Label("이름")] public string name;
        [Label("가격")] public long price;
        [Label("즉시 회복량")] public float restore;
        [Label("하룻밤 사용 제한")] public int limitPerNight = 3;
        [Label("설명")] public string description;
        [Label("소모 감소 지속 (분)")] public int reduceDrainTicks;
        [Label("소모 배율 (감소 중)")] public float reduceDrainMult = 1;
        [Label("소모 정지 (분)")] public int suppressDrainTicks;
        [Label("연속 사용 효과 감소", "1 = 감소 없음")] public float repeatDecay = 1;
        [Label("하루 기본 식사로 인정", "하루 한 종류만. 간식·음료는 끔")] public bool isMeal;
        [Label("행복도 변화")] public float happiness;
        [Label("행복도는 첫 사용만")] public bool happinessFirstOnly;
    }

    [Serializable] public class HappinessTierCfg
    {
        [Label("당일 최대 손실률 하한", "0.05 = 5%")] public float minRatio;
        [Label("누적 차감")] public float total;
    }

    [Serializable] public class LifeActionCfg
    {
        [Label("행동 id")] public string key;
        [Label("이름")] public string name;
        [Label("비용")] public long price;
        [Label("컨디션 회복")] public float condition;
        [Label("행복도")] public float happiness;
        [Label("설명")] public string description;
    }

    [Serializable] public class HappinessCfg
    {
        [Label("새 회차 행복도")] public float startValue = 65;
        [Label("최대 행복도")] public float maxValue = 100;
        [Label("하루 감소 상한")] public float dailyNegativeCap = 30;
        [Label("하루 기준 자금 하한 (원)")] public long baseFloor = 60000;
        [Label("투자 손실 구간", "낮은 손실률부터. 새 구간에 닿을 때 누적 차감의 차이만 적용")]
        public List<HappinessTierCfg> lossTiers = new List<HappinessTierCfg>
        {
            new HappinessTierCfg { minRatio = 0.01f, total = 2 },
            new HappinessTierCfg { minRatio = 0.03f, total = 5 },
            new HappinessTierCfg { minRatio = 0.05f, total = 9 },
            new HappinessTierCfg { minRatio = 0.10f, total = 15 },
            new HappinessTierCfg { minRatio = 0.20f, total = 22 },
        };
        [Label("수익 보너스 기준 (B 대비)")] public float profitRatio = 0.01f;
        [Label("수익 보너스")] public float profitBonus = 4;
        [Label("아침 휴식")] public float restBonus = 6;
        [Label("결식")] public float missedMeal = 6;
        [Label("연속 결식 기준 (일)")] public int missedMealStreakDays = 3;
        [Label("연속 결식 추가")] public float missedMealStreakExtra = 4;
        [Label("컨디션 0 도달")] public float conditionEmpty = 3;
        [Label("연장 거래")] public float extension = 2;
        [Label("처음 산 가구 (하루 1회)")] public float firstFurniture = 6;
        [AsDict, Label("마감 후 생활 행동 (하루 1회)")]
        public List<LifeActionCfg> lifeActions = new List<LifeActionCfg>
        {
            new LifeActionCfg { key = "walk", name = "동네 산책", price = 0, condition = 5, happiness = 4, description = "밤공기를 마시며 한 바퀴." },
            new LifeActionCfg { key = "rest", name = "집에서 가벼운 휴식", price = 0, condition = 10, happiness = 3, description = "음악을 틀고 잠깐 누워 있기." },
            new LifeActionCfg { key = "hobby", name = "취미 시간", price = 12000, condition = 0, happiness = 8, description = "좋아하는 일에 조금 써 보기." },
        };
    }

    [Serializable] public class ConditionCfg
    {
        [Label("시작 컨디션")] public float startValue = 100;
        [Label("최대 컨디션")] public float maxValue = 100;
        [Label("시장 1분당 소모"), Range(0, 2)] public float drainPerTick = 0.3f;
        [Label("연장 거래 1분당 소모"), Range(0, 2)] public float extensionDrainPerTick = 0.45f;
        [Label("수면 후 컨디션")] public float sleepRestore = 100;
        [Label("첫 눈 감김까지 (분)")] public int firstBlinkDelayTicks = 6;
        [Label("눈 감고 뜨는 속도")] public float blinkCloseFraction = 0.18f;
        [Label("컨디션 단계", "위에서부터 큰 값 순서")] public List<StageCfg> stages = new List<StageCfg>();
        [AsDict, Label("회복 수단")] public List<RecoveryItemCfg> items = new List<RecoveryItemCfg>();
    }

    [Serializable] public class DevCfg
    {
        [Label("data 파일 변경 확인 간격 (초)")] public float hotReloadPollSeconds = 1;
        [Label("F12 디버그 패널 허용", "출시 빌드에서는 끄기")] public bool debugPanel = true;
        [Label("직접 플레이 일별 기록 남기기", "잠자리에 들 때 playlogs 폴더에 하루 기록 저장 (EV-MANUAL-7D-001용). 출시 빌드에서는 끄기")] public bool playLog = true;
    }

    // ───────────────────────── 알바 ─────────────────────────

    [Serializable] public class JobItemCfg
    {
        [Label("상품 이름")] public string name;
        [Label("가격")] public long price = 1000;
        [Label("카드 색")] public Color color = Color.white;
        [Label("이미지")] public Sprite image;
        [Label("바코드 표시")] public string barcode;
    }

    [Serializable] public class PaymentCfg
    {
        [Label("id", "cash 이면 거스름돈 단계")] public string id = "card";
        [Label("버튼 이름")] public string label = "카드";
        [Label("손님 대사")] public List<string> lines = new List<string>();
    }

    [Serializable] public class CustomerCfg
    {
        [Label("손님 이름")] public string name;
        [Label("이미지")] public Sprite image;
    }

    [Serializable] public class JobLinesCfg
    {
        [Label("손님 인사")] public List<string> greetings = new List<string>();
        [Label("응대 성공")] public List<string> thanks = new List<string>();
        [Label("결제 방법 틀림")] public List<string> wrongPayment = new List<string>();
        [Label("거스름돈 틀림")] public List<string> wrongChange = new List<string>();
        [Label("손님이 떠남")] public List<string> customerLeft = new List<string>();
    }

    [Serializable] public class DeliveryJobCfg
    {
        [Label("이름")] public string name = "배달";
        [Label("설명")] public string description = "작은 동네 지도에서 길을 골라 주문을 마감 전에 배달해요.";
        [Label("방법 안내"), TextArea(2, 5)] public string howto = "갈림길에서 다음 교차로를 눌러 이동해요. 가게(편의점 아이콘)를 지나면 새 주문을 싣고, 목적지에 닿으면 실은 주문을 배달해요. 공사 구간은 느리니 돌아갈지 고르세요. 끝까지 근무하면 기본급은 보장돼요.";
        [Label("해금 일차")] public int unlockDay = 3;
        [Label("해금에 필요한 알바 완료 횟수", "주간 근무표에서는 쓰지 않음")] public int unlockJobsDone = 0;
        [Label("제한 시간 (초)")] public float durationSeconds = 75;
        [Label("기본급")] public long basePay = 45000;
        [Label("정시 배송 보너스")] public long onTimeBonus = 10000;
        [Label("지연 배송 보너스")] public long lateBonus = 5000;
        [Label("보너스 상한")] public long bonusCap = 60000;
        [Label("컨디션 소모")] public float conditionCost = 20;
        [Label("도로 한 칸 이동 (초)")] public float segmentSeconds = 1.6f;
        [Label("공사 구간 이동 (초)")] public float slowSegmentSeconds = 3.8f;
        [Label("공사 구간 수")] public int obstacleCount = 3;
        [Label("주문 등장 시각 (초, 최대 6건)")] public List<float> orderSpawnTimes = new List<float> { 0, 0, 0, 16, 30, 44 };
        [Label("주문 마감 (등장 후 초, 최소~최대)")] public Vector2 orderDeadline = new Vector2(22, 32);
        [Label("지도 바탕")] public Sprite ground;
        [Label("가게 아이콘")] public Sprite store;
        [Label("목적지: 아파트")] public Sprite apartment;
        [Label("목적지: 사무실")] public Sprite office;
        [Label("목적지: 주택")] public Sprite house;
        [Label("배달원")] public Sprite rider;
        [Label("공사 표시")] public Sprite cone;
    }

    [Serializable] public class TutorProblemCfg
    {
        [Label("id")] public string id;
        [Label("주제")] public string topic;
        [Label("규칙·문제"), TextArea(2, 4)] public string problem;
        [Label("수강생 풀이 (줄마다)")] public List<string> steps = new List<string>();
        [Label("틀린 줄 (0부터)")] public int wrongStep;
        [Label("설명 카드 3개 (첫 번째가 정답, 화면에서는 섞음)")] public List<string> explanations = new List<string>();
        [Label("확인 문제")] public string check;
        [Label("확인 보기 3개 (첫 번째가 정답, 화면에서는 섞음)")] public List<string> checkChoices = new List<string>();
        [Label("한 줄 해설")] public string hint;
    }

    [Serializable] public class ConstructionJobCfg
    {
        [Label("이름")] public string name = "공사장 일용직";
        [Label("설명")] public string description = "자재를 지고 공사장 길을 날라요. 많이 질수록 많이 벌지만 휘청이기 쉬워요.";
        [Label("방법 안내"), TextArea(2, 5)] public string howto = "자재 더미에서 몇 포대를 질지 고르면 작업 지점까지 걸어가요. 2포대 이상이면 중간에 휘청이는데, 왕복하는 표시가 초록 구간에 들어올 때 「버티기」(Space)를 누르세요. 놓치면 짐을 떨어뜨려요. 현장 체력이 모자라면 자재 더미에서 잠깐 숨을 골라요. 끝까지 근무하면 기본급은 보장돼요.";
        [Label("해금 일차")] public int unlockDay = 2;
        [Label("제한 시간 (초)")] public float durationSeconds = 75;
        [Label("기본급")] public long basePay = 70000;
        [Label("포대당 보너스")] public long bagBonus = 2500;
        [Label("보너스 상한")] public long bonusCap = 45000;
        [Label("컨디션 소모")] public float conditionCost = 28;
        [Label("이동 시간 (초, 1·2·3포대)")] public List<float> walkSeconds = new List<float> { 3.0f, 4.0f, 5.2f };
        [Label("빈손 복귀 (초)")] public float returnSeconds = 1.6f;
        [Label("현장 체력 최대")] public float staminaMax = 100;
        [Label("현장 체력 소모 (1·2·3포대)")] public List<float> staminaCost = new List<float> { 15, 36, 45 };
        [Label("쉬는 동안 초당 회복")] public float staminaRegen = 9;
        [Label("휘청임 횟수 (1·2·3포대)")] public List<int> wobbleCount = new List<int> { 0, 1, 2 };
        [Label("버티기 초록 구간 폭 (1·2·3포대)")] public List<float> wobbleZone = new List<float> { 0.34f, 0.26f, 0.18f };
        [Label("표시가 한 번 지나가는 시간 (초)")] public float wobbleSweepSeconds = 0.9f;
        [Label("놓치기 전 지나가는 횟수")] public int wobbleMaxSweeps = 3;
        [Label("떨어뜨린 뒤 멈춤 (초)")] public float dropStunSeconds = 1.2f;
        [Label("배경")] public Sprite background;
        [Label("자재 더미")] public Sprite pile;
        [Label("포대 하나")] public Sprite bag;
        [Label("작업 지점")] public Sprite platform;
        [Label("일하는 서하 (짐을 진 모습)")] public Sprite worker;
        [Label("일하는 서하 (빈손)")] public Sprite workerEmpty;
        [Label("먼지·땀 효과")] public Sprite puff;
    }

    [Serializable] public class OfficeJobCfg
    {
        [Label("이름")] public string name = "사무보조";
        [Label("설명")] public string description = "원본과 입력 문서를 비교해 틀린 칸을 찾아요.";
        [Label("방법 안내"), TextArea(2, 5)] public string howto = "왼쪽 원본과 오른쪽 입력본을 비교해요. 오른쪽에서 원본과 다른 칸을 눌러 표시한 뒤 「제출」, 모두 같으면 「이상 없음」을 누르세요. 한 문서의 틀린 칸은 최대 2개예요. 끝까지 근무하면 기본급은 보장돼요.";
        [Label("해금 일차")] public int unlockDay = 2;
        [Label("제한 시간 (초)")] public float durationSeconds = 60;
        [Label("기본급")] public long basePay = 40000;
        [Label("정확한 문서당 보너스")] public long docBonus = 5000;
        [Label("보너스 상한")] public long bonusCap = 35000;
        [Label("컨디션 소모")] public float conditionCost = 5;
        [Label("문서 수")] public int docCount = 7;
        [Label("이상 없는 문서 최소 수")] public int cleanDocsMin = 2;
        [Label("제출 뒤 정답 표시 (초)")] public float feedbackSeconds = 0.9f;
        [Label("배경")] public Sprite background;
    }

    [Serializable] public class CafeIngredientCfg
    {
        [Label("id")] public string id;
        [Label("이름")] public string name;
        [Label("색 (#RRGGBB)")] public string color = "#FFFFFF";
        [Label("그림")] public Sprite icon;
    }

    [Serializable] public class CafeMenuCfg
    {
        [Label("id")] public string id;
        [Label("이름")] public string name;
        [Label("색 (#RRGGBB)")] public string color = "#FFFFFF";
        [Label("차가운 음료")] public bool iced = true;
        [Label("제조 순서 (재료 id 3개)")] public List<string> steps = new List<string>();
    }

    [Serializable] public class CafeJobCfg
    {
        [Label("이름")] public string name = "카페";
        [Label("설명")] public string description = "주문에 맞는 재료를 순서대로 골라 음료를 만들어요.";
        [Label("방법 안내"), TextArea(2, 5)] public string howto = "위쪽 주문을 보고 아래 재료를 레시피 순서대로 3개 고른 뒤 「완성」을 누르세요. 레시피는 오른쪽에 늘 보여요. 순서가 다르면 그 잔의 보너스는 없지만 기본급은 그대로예요.";
        [Label("해금 일차")] public int unlockDay = 3;
        [Label("제한 시간 (초)")] public float durationSeconds = 75;
        [Label("기본급")] public long basePay = 55000;
        [Label("정시·정확 보너스")] public long onTimeBonus = 5000;
        [Label("늦었지만 정확 보너스")] public long lateBonus = 2500;
        [Label("보너스 상한")] public long bonusCap = 45000;
        [Label("컨디션 소모")] public float conditionCost = 14;
        [Label("최대 주문 수")] public int maxOrders = 9;
        [Label("주문 정시 기준 (초)")] public float orderOnTimeSeconds = 7.5f;
        [Label("틀린 뒤 피드백 (초)")] public float wrongFeedbackSeconds = 0.5f;
        [Label("맞힌 뒤 다음 주문까지 (초)")] public float rightFeedbackSeconds = 0.35f;
        [Label("재료")] public List<CafeIngredientCfg> ingredients = new List<CafeIngredientCfg>();
        [Label("메뉴")] public List<CafeMenuCfg> menus = new List<CafeMenuCfg>();
        [Label("배경")] public Sprite background;
        [Label("아이스 컵")] public Sprite icedCup;
        [Label("머그")] public Sprite hotCup;
    }

    [Serializable] public class WarehouseJobCfg
    {
        [Label("이름")] public string name = "물류센터";
        [Label("설명")] public string description = "컨베이어 위 상자를 A·B·C 구역으로 끌어다 분류해요.";
        [Label("방법 안내"), TextArea(2, 5)] public string howto = "왼쪽에서 들어오는 상자를 끌어서 상자에 적힌 글자·색과 같은 구역 수레에 놓으세요. 끝까지 지나가거나 다른 구역에 넣은 상자는 보너스가 없어요. 처음 10초는 천천히 움직여요.";
        [Label("해금 일차")] public int unlockDay = 4;
        [Label("제한 시간 (초)")] public float durationSeconds = 75;
        [Label("기본급")] public long basePay = 60000;
        [Label("상자당 보너스")] public long boxBonus = 2000;
        [Label("보너스 상한")] public long bonusCap = 50000;
        [Label("컨디션 소모")] public float conditionCost = 23;
        [Label("최대 상자 수")] public int maxBoxes = 25;
        [Label("첫 상자 (초)")] public float firstBoxSeconds = 2f;
        [Label("상자 간격 (초)")] public float spawnInterval = 2.5f;
        [Label("느린 구간 (초)")] public float slowSeconds = 10f;
        [Label("느린 구간 속도 배율")] public float slowSpeedMult = 0.6f;
        [Label("컨베이어 끝까지 (초)")] public float travelSeconds = 9f;
        [Label("동시에 움직이는 최대 상자")] public int maxOnBelt = 4;
        [Label("배경")] public Sprite background;
        [Label("컨베이어")] public Sprite conveyor;
        [Label("상자")] public Sprite box;
        [Label("수레")] public Sprite cart;
        [Label("반짝임")] public Sprite sparkle;
    }

    [Serializable] public class JobSnapCfg
    {
        [Label("알바 id")] public string kind;
        [Label("장면 id", "컷신 목록의 알바 일상 장면")] public string sceneId;
        [Label("평상 대사"), TextArea(1, 3)] public string lineNormal;
        [Label("성과 대사"), TextArea(1, 3)] public string linePerform;
        [Label("피로 대사"), TextArea(1, 3)] public string lineTired;
        [Label("실수 대사 (실수 기록이 있을 때)"), TextArea(1, 3)] public string lineMistake;
        [Label("실수 종류", "이 종류의 실수 기록이 있을 때만 실수 대사")] public string mistakeKind;
    }

    [Serializable] public class JobScheduleCfg
    {
        [Label("한 주 일수")] public int weekDays = 7;
        [Label("한 주의 고르는 날 수", "그날은 두 알바 중 하나")] public int choiceDaysPerWeek = 2;
        [Label("같은 알바 최대 연속 일수")] public int maxSameStreak = 2;
        [Label("1일차 고정 알바")] public string firstDayKind = "store";
        [Label("근무표 제목", "배정 주체가 정해지면 바꾼다")] public string title = "이번 주 근무표";
        [Label("근무표 안내"), TextArea(1, 3)] public string note = "날마다 두 알바 중 하나를 미리 골라 둘 수 있어요. 아침에 근무를 시작하기 전까지는 바꿀 수 있고, 쉬는 건 언제든 가능해요.";
        [Label("매일 두 후보 방식", "알바 7종 및 주간 선택 설계 3장. 끄면 예전 방식(주 2일만 선택)")] public bool dailyPair = true;
        [Label("저소모 기준 (컨디션 소모 이하)")] public float lowCostMax = 14;
        [Label("고소모 기준 (컨디션 소모 이상)")] public float highCostMin = 20;
        [Label("같은 알바 한 주 최대 제안 수")] public int maxOffersPerWeek = 3;
    }

    [Serializable] public class TutorJobCfg
    {
        [Label("이름")] public string name = "과외";
        [Label("설명")] public string description = "성인 수강생의 풀이에서 틀린 줄을 찾고 설명해요.";
        [Label("방법 안내"), TextArea(2, 5)] public string howto = "수강생 풀이에서 틀린 줄을 고르고, 맞는 설명 카드를 고른 뒤 확인 문제를 풀어요. 설명과 확인 문제를 모두 맞히면 세트 보너스를 받아요. 틀리면 한 줄 해설을 보고 다음 세트로 넘어가요.";
        [Label("해금 일차")] public int unlockDay = 5;
        [Label("해금에 필요한 알바 완료 횟수", "주간 근무표에서는 쓰지 않음")] public int unlockJobsDone = 0;
        [Label("제한 시간 (초)")] public float durationSeconds = 90;
        [Label("기본급")] public long basePay = 50000;
        [Label("세트 보너스")] public long setBonus = 10000;
        [Label("보너스 상한")] public long bonusCap = 50000;
        [Label("컨디션 소모")] public float conditionCost = 8;
        [Label("한 근무 최대 세트")] public int maxSets = 5;
        [Label("수강생 그림")] public Sprite student;
        [Label("배경")] public Sprite background;
        [Label("문제 목록")] public List<TutorProblemCfg> problems = new List<TutorProblemCfg>();
    }

    [Serializable] public class JobConfig
    {
        [Label("설명 문구"), TextArea(2, 5)] public string howto = "";
        [Label("근무 시간 (초)"), Range(10, 300)] public float durationSeconds = 75;
        [Label("기본급")] public long basePay = 60000;
        [Label("손님당 보너스")] public long bonusPerCustomer = 3000;
        [Label("실수당 보너스 감소")] public long mistakePenalty = 1500;
        [Label("무실수 보너스")] public long perfectBonus = 5000;
        [Label("무실수 보너스 최소 손님")] public int perfectMinCustomers = 1;
        [Label("근무 보너스 상한", "기본급은 깎지 않음")] public long bonusCap = 30000;
        [Label("오답 뒤 입력 잠금 (초)")] public float wrongInputLockSeconds = 0.6f;
        [Label("배달 알바", "하루 플레이 상세 설계 3장")] public DeliveryJobCfg delivery = new DeliveryJobCfg();
        [Label("과외 알바", "하루 플레이 상세 설계 3장")] public TutorJobCfg tutor = new TutorJobCfg();
        [Label("공사장 일용직", "하루 플레이 상세 설계 3장")] public ConstructionJobCfg construction = new ConstructionJobCfg();
        [Label("사무보조", "알바 7종 및 주간 선택 설계")] public OfficeJobCfg office = new OfficeJobCfg();
        [Label("카페", "알바 7종 및 주간 선택 설계")] public CafeJobCfg cafe = new CafeJobCfg();
        [Label("물류센터", "알바 7종 및 주간 선택 설계")] public WarehouseJobCfg warehouse = new WarehouseJobCfg();
        [Label("알바 퇴근 장면", "분기별 스토리 및 일러스트 기획 SCN_JOB")] public List<JobSnapCfg> snaps = new List<JobSnapCfg>();
        [Label("알바 퇴근 장면 반복 간격 (일)")] public int snapRepeatGapDays = 2;
        [Label("성과 대사 기준 (보너스/상한)")] public float snapPerformRatio = 0.6f;
        [Label("피로 대사 기준 (종료 컨디션 미만)")] public float snapTiredBelow = 85;
        [Label("주간 근무표", "하루 플레이 상세 설계 3장")] public JobScheduleCfg schedule = new JobScheduleCfg();
        [Label("알바 컨디션 소모")] public float conditionCost = 10;
        [Label("손님 인내심 (초)")] public Vector2 customerPatienceSeconds = new Vector2(14, 20);
        [Label("다음 손님까지 (초)")] public float nextCustomerDelay = 0.6f;
        [Label("손님당 상품 수")] public Vector2 itemsPerCustomer = new Vector2(1, 4);
        [Label("손님이 내는 지폐")] public List<long> cashBills = new List<long> { 1000, 5000, 10000, 50000 };
        [Label("상품")] public List<JobItemCfg> items = new List<JobItemCfg>();
        [Label("결제 방법")] public List<PaymentCfg> payments = new List<PaymentCfg>();
        [Label("손님 종류")] public List<CustomerCfg> customers = new List<CustomerCfg>();
        [Label("대사")] public JobLinesCfg lines = new JobLinesCfg();
    }

    // ───────────────────────── 컷신·대사 ─────────────────────────

    [Serializable] public class LineCfg
    {
        [Label("화자")] public string speaker;
        [Label("대사"), TextArea(1, 4)] public string text;
        [Label("표정", "normal happy sad surprised tired focus")] public string expression;
        [Label("이 줄의 이미지 (선택)")] public Sprite image;
    }

    [Serializable] public class SceneCfg
    {
        [Label("id")] public string id;
        [Label("제목")] public string title;
        [Label("분류")] public string category = "기타";
        [Label("우선순위", "높을수록 대표 재생")] public int priority;
        [Label("수집 후 다시 대표로 나옴")] public bool repeatable = true;
        [Label("사용")] public bool enabled = true;
        [Label("수집률에 포함")] public bool countsForCollection = true;
        [Label("비밀 장면")] public bool secret;
        [Label("일러스트")] public Sprite image;
        [Label("공용 배경 위 서하 입상 사용")] public bool useCharacterLayer;
        [Label("입상 대신 쓸 그림 (선택)", "근무복 그림 등")] public Sprite characterOverride;
        [Label("화면 합성", "그림 속 빈 화면에 그날 뉴스 추격 손실 종목의 차트와 기사 제목을 겹쳐 표시")] public bool screenOverlay;
        [Label("화면 영역", "그림 기준 비율 좌표 (왼쪽 아래 0,0)")] public Rect screenRect = new Rect(0.6f, 0.4f, 0.33f, 0.35f);
        [Label("미해금 힌트")] public string hint;
        [Label("조건 설명 문구")] public string conditionText;
        [Label("해금 조건")] public ConditionSet conditions = new ConditionSet();
        [Label("대사")] public List<LineCfg> lines = new List<LineCfg>();
    }

    [Serializable] public class CutsceneSettingsCfg
    {
        [Label("글자 속도 (초당)")] public float charsPerSecond = 28;
        [Label("일러스트 확대 속도")] public float cameraZoomPerSecond = 0.004f;
    }

    [Serializable] public class CutsceneConfig
    {
        [Label("재생 설정")] public CutsceneSettingsCfg settings = new CutsceneSettingsCfg();
        [Label("기본 취침 장면")] public SceneCfg defaultScene = new SceneCfg();
        [Label("컷신 목록")] public List<SceneCfg> scenes = new List<SceneCfg>();
        [Label("아침 만남", "출근 대신 고르는 짧은 대화. 장면은 컷신 목록에 넣고 해금 조건은 비워 둔다")] public List<MeetingCfg> meetings = new List<MeetingCfg>();
    }

    [Serializable] public class MeetingCfg
    {
        [Label("id")] public string id;
        [Label("사용")] public bool enabled = true;
        [Label("버튼 문구")] public string buttonLabel;
        [Label("재생할 장면 id", "컷신 목록의 id")] public string sceneId;
        [Label("최소 일차")] public int minDay = 3;
        [Label("먼저 본 장면 id (선택)")] public string requiresSeenScene;
        [Label("추가 조건 (선택)")] public ConditionSet conditions = new ConditionSet();
    }

    [Serializable] public class ExpressionCfg
    {
        [Label("표정 키")] public string key;
        [Label("초상화 (작은 얼굴)")] public Sprite portrait;
        [Label("입상 (집 화면)")] public Sprite standing;
    }

    [Serializable] public class ReactionCfg
    {
        [Label("상황 키")] public string key;
        [Label("대사 (무작위 하나)")] public List<LineCfg> lines = new List<LineCfg>();
    }

    [Serializable] public class DialogueSettingsCfg
    {
        [Label("말풍선 표시 시간 (초)")] public float bubbleSeconds = 3.5f;
        [Label("말풍선 최소 간격 (초)")] public float minIntervalSeconds = 5;
        [Label("간격 무시 상황 키")] public List<string> priorityTriggers = new List<string>();
    }

    [Serializable] public class ThresholdsCfg
    {
        [Label("큰 이익 기준")] public long bigProfit = 50000;
        [Label("큰 손실 기준")] public long bigLoss = 50000;
    }

    [Serializable] public class SystemTextsCfg
    {
        [TextArea] public string marketNote = "";
        [TextArea] public string blinkWarning = "";
        [TextArea] public string browserHint = "";
        public string startingDebtTitle = "부모님이 남긴 빚";
        [TextArea] public string startingDebtNote = "";
        [TextArea] public string storyPlaceholder = "";
    }

    [Serializable] public class DialogueConfig
    {
        [Label("말풍선 설정")] public DialogueSettingsCfg settings = new DialogueSettingsCfg();
        [Label("표정 이미지")] public List<ExpressionCfg> expressions = new List<ExpressionCfg>();
        [Label("반응 기준 금액")] public ThresholdsCfg thresholds = new ThresholdsCfg();
        [AsDict("lines"), Label("상황별 반응 대사")] public List<ReactionCfg> reactions = new List<ReactionCfg>();
        [AsDict("lines"), Label("튜토리얼 (stock / browser)")] public List<ReactionCfg> tutorial = new List<ReactionCfg>();
        [Label("새 게임 인트로")] public SceneCfg intro = new SceneCfg();
        [Label("시스템 문구")] public SystemTextsCfg system = new SystemTextsCfg();
    }

    // ───────────────────────── 가구 ─────────────────────────

    [Serializable] public class SlotCfg
    {
        [Label("슬롯 id", "씬의 Room/Slot_<id> 오브젝트와 연결")] public string id;
        [Label("이름")] public string name;
        [Label("비었을 때 테두리 표시")] public bool showEmpty;
    }

    [Serializable] public class ShopItemCfg
    {
        [Label("id")] public string id;
        [Label("슬롯")] public string slot;
        [Label("이름")] public string name;
        [Label("가격")] public long price;
        [Label("이미지")] public Sprite image;
        [Label("설명"), TextArea] public string description;
        [Label("구매 대사")] public string purchaseLine;
        [Label("방에서 보일 높이 (px)", "그림 속 실제 내용의 높이. 0 = 슬롯 기본값")] public float roomHeight;
        [Label("그림 내용 영역 왼쪽 아래 (자동)", "투명 여백을 뺀 영역. 진행 기능 추가 메뉴가 계산")] public Vector2 contentMin = Vector2.zero;
        [Label("그림 내용 영역 오른쪽 위 (자동)")] public Vector2 contentMax = Vector2.one;
    }

    [Serializable] public class ShopConfig
    {
        [Label("방 배경 (낮·아침)")] public Sprite roomDay;
        [Label("방 배경 (저녁·밤)", "비우면 낮 배경")] public Sprite roomNight;
        [Label("슬롯")] public List<SlotCfg> slots = new List<SlotCfg>();
        [Label("시작 가구 id")] public List<string> startingItems = new List<string>();
        [Label("상품")] public List<ShopItemCfg> items = new List<ShopItemCfg>();
    }

    // ───────────────────────── 테마 ─────────────────────────

    [Serializable] public class NamedColor
    {
        public string key;
        public Color value = Color.white;
    }

    [Serializable] public class ThemeCfg
    {
        [Label("테마 키")] public string key;
        [Label("이름")] public string name;
        [Label("설명")] public string description;
        [Label("바탕화면 이미지")] public Sprite wallpaper;
        [Label("해금 조건 (비우면 처음부터)")] public ConditionSet unlock = new ConditionSet();
        [Label("해금 힌트")] public string unlockHint;
        [AsDict("value"), Label("색 (ThemeColor 가 붙은 오브젝트와 강조색에 적용)")] public List<NamedColor> colors = new List<NamedColor>();
    }

    [Serializable] public class ChartCfg
    {
        [Label("기본 보이는 캔들 수")] public int defaultVisibleCandles = 60;
        [Label("최소")] public int minVisibleCandles = 20;
        [Label("최대")] public int maxVisibleCandles = 300;
    }

    [Serializable] public class AppCfg
    {
        [Label("앱 키")] public string key;
        [Label("이름")] public string name;
        [Label("아이콘")] public Sprite icon;
    }

    [Serializable] public class ThemeConfig
    {
        [Label("게임 제목")] public string gameTitle = "두근두근 트레이딩";
        [Label("부제")] public string gameSubtitle = "";
        [Label("알림 표시 시간 (초)")] public float toastSeconds = 3.5f;
        [Label("기본 테마 키")] public string defaultTheme = "pastel_day";
        [AsDict, Label("테마")] public List<ThemeCfg> themes = new List<ThemeCfg>();
        [Label("차트")] public ChartCfg chart = new ChartCfg();
        [AsDict, Label("앱 이름·아이콘")] public List<AppCfg> apps = new List<AppCfg>();
    }

    // ───────────────────────── 이름 ─────────────────────────

    [Serializable] public class SiteCfg
    {
        public string name;
        public string url;
        public string tagline;
        [Label("로고 (브라우저 즐겨찾기)")] public Sprite logo;
    }

    [Serializable] public class SitesCfg
    {
        [Label("뉴스 사이트")] public SiteCfg news = new SiteCfg();
        [Label("커뮤니티 사이트")] public SiteCfg community = new SiteCfg();
    }

    [Serializable] public class NamesConfig
    {
        [Label("사이트")] public SitesCfg sites = new SitesCfg();
        [Label("뉴스 매체명")] public List<string> newsOutlets = new List<string>();
        [Label("커뮤니티 닉네임")] public List<string> nicknames = new List<string>();
    }

    // ───────────────────────── 사운드 ─────────────────────────

    /// <summary>사운드 기획 SND-001~022 예약 슬롯 하나. 음원(clip)이 비어 있으면 아무 소리도 내지 않는다.</summary>
    [Serializable] public class SoundSlotCfg
    {
        [Label("예약 ID", "사운드 기획의 SND 번호")] public string id;
        [Label("이벤트 키", "코드가 부르는 이름")] public string key;
        [Label("배경음인가")] public bool bgm;
        [Label("음원", "비어 있으면 무음. 채택한 파일만 Assets/Audio/ 에 두고 연결")] public AudioClip clip;
        [Label("슬롯 볼륨"), Range(0, 1)] public float volume = 1f;
        [Label("같은 소리 최소 간격 (초)", "연타·몰림 제한. 새 글 알림은 길게 잡아 묶어서 알림")] public float minInterval = 0.08f;
        [Label("용도 메모")] public string note;
    }

    [Serializable] public class SoundConfig
    {
        [Label("전체 볼륨 기본값"), Range(0, 1)] public float masterDefault = 0.8f;
        [Label("배경음 볼륨 기본값"), Range(0, 1)] public float bgmDefault = 0.6f;
        [Label("효과음 볼륨 기본값"), Range(0, 1)] public float sfxDefault = 0.8f;
        [Label("설정 볼륨 한 칸"), Range(0.05f, 0.5f)] public float volumeStep = 0.1f;
        [Label("배경음 전환 시간 (초)")] public float bgmFadeSeconds = 0.6f;
        [Label("동시에 나는 효과음 최대 개수")] public int maxVoices = 6;
        [Label("창이 비활성일 때 소리 끄기")] public bool muteWhenUnfocused = true;
        [Label("SND 슬롯 22종")] public List<SoundSlotCfg> slots = new List<SoundSlotCfg>();

        public SoundSlotCfg Slot(string key)
        {
            foreach (var s in slots) if (s != null && s.key == key) return s;
            return null;
        }
    }
}
