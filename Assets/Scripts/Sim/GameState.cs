using System;
using System.Collections.Generic;

namespace StockGame
{
    /// <summary>1분봉 하나. 저장할 때는 [tick, o, h, l, c, v] 배열로 압축한다.</summary>
    public class Candle : ICompactJson
    {
        public int Tick;
        public double O, H, L, C;
        public long V;

        public object ToCompact()
        {
            return new List<object> { (double)Tick, O, H, L, C, (double)V };
        }

        public void FromCompact(object data)
        {
            var l = data as List<object>;
            if (l == null || l.Count < 6) return;
            Tick = (int)J.ToD(l[0], 0);
            O = J.ToD(l[1], 0); H = J.ToD(l[2], 0); L = J.ToD(l[3], 0); C = J.ToD(l[4], 0);
            V = (long)J.ToD(l[5], 0);
        }

        public Candle Clone() { return new Candle { Tick = Tick, O = O, H = H, L = L, C = C, V = V }; }
    }

    public class StockState
    {
        public string Id;
        public double Price;
        public double Anchor;          // 사건 영향이 누적된 기준 가격 (평균 회귀 대상)
        public double VolMult = 1;     // 회차별 변동성 배율 (설정값에 곱함)
        public double VolumeMult = 1;  // 회차별 거래량 배율
        public double Beta = 1;        // 시장 전체 흐름 민감도
        public double PrevClose;       // 직전 세션 종가
        public double SessionOpen;
        public List<Candle> Candles = new List<Candle>();
        public Candle Live;
    }

    /// <summary>회차 내 사건 인스턴스. 결과 유형(events.json)과 별개로 회사·시각이 붙는다.</summary>
    public class EventInstance
    {
        public string Id;
        public string CompanyId;
        public string OutcomeId;
        public string Topic;
        public string Tone;          // positive / neutral / negative (balance.json)
        public bool HasRumor;
        public int RumorTick;
        public int LeakStartTick;
        public int OfficialTick;
        public int FollowTick;
        public double Impact;        // 최종 로그 수익 효과
        public double PricedIn;      // 공식 발표 전 반영 비율
        public double Hype;          // 소문 기대감 (발표 시 되돌림)
        public double Reversal;      // 발표 후 차익 실현 되돌림
        public double JumpShare;     // 발표 순간 반영 비율
        public double Attention;     // 거래량 관심도
        public bool OfficialPublished;
        public bool FollowPublished;
        public List<string> RumorPostIds = new List<string>();
        public List<string> NewsIds = new List<string>();

        public int StartTick { get { return HasRumor ? RumorTick : LeakStartTick; } }
    }

    public class FeedComment
    {
        public string TemplateId;
        public string Text;
        public string Nick;
        public int Tick;
        public int Likes;
    }

    public class FeedItem
    {
        public string Id;
        public string Kind;          // news / post
        public string TemplateId;
        public string Title;
        public string Body;
        public string CompanyId;     // 관련 종목 (일반 글은 null)
        public string EventId;       // 내부 연결용, 화면에 표시하지 않음
        public string Phase;         // rumor / official / follow_up / any
        public string Category;
        public string Author;        // 매체명 또는 닉네임
        public int Tick;
        public int Views;
        public int Likes;
        public bool Read;
        public List<FeedComment> Comments = new List<FeedComment>();
    }

    public class PendingPub
    {
        public int Tick;
        public string Type;          // rumor_post, official_news, follow_news, fact_comments, general_post, general_comment
        public string EventId;
        public string ParentId;
    }

    public class Holding
    {
        public long Qty;
        public double AvgCost;       // 매수 수수료 포함 주당 원가
        public string EarlyRumorEvent;
        public string NewsChaseEvent;
    }

    public class TradeRecord
    {
        public int Day;
        public int Tick;
        public string CompanyId;
        public string Side;          // buy / sell
        public long Qty;
        public double Price;
        public long Amount;
        public long Fee;
        public long Realized;        // 매도 시 실현 순손익
        public string Note;          // 투자일지의 매매 이유 한 줄 (선택)
    }

    public class Loan
    {
        public long Principal;
        public long Interest;
        public int TakenDay;
        public int DueDay;
        public bool Overdue;
        public long Owed { get { return Principal + Interest; } }
    }

    /// <summary>주간 근무표의 하루 칸. Jobs 가 둘이면 고르는 날.</summary>
    public class ScheduleDay
    {
        public int Day;
        public List<string> Jobs = new List<string>();
        /// <summary>0·1 = 예전 방식(하루 한 알바, 주 2일 선택), 2 = 매일 두 후보</summary>
        public int Rule;
        /// <summary>미리 골라 둔 희망 알바 (근무 시작 전까지 변경 가능, 계획만으로 돈·컨디션은 변하지 않음)</summary>
        public string Preferred;
    }

    /// <summary>하루 기록. 컷신·결산 판정에 쓰인다.</summary>
    public class DayRecord
    {
        public int Day;
        public bool JobDone;
        public bool JobSkipped;
        public long JobPay;
        public long JobGarnish;
        public bool TradingStarted;
        public long StartCapital;
        public long Realized;
        public long FeesPaid;
        public int Trades;
        public int Buys;
        public int Sells;
        public bool TookLoan;
        public long LoanAmount;
        public bool HadLoanBefore;
        public long RepaidLoan;
        public long RepaidStartingDebt;
        public long InterestCharged;
        public long AutoRepaid;
        public double MinCondition = 100;
        public int TicksWatched;
        public bool EndedEarly;
        public long RumorEarlyProfit;
        public long FalseRumorLoss;
        public long NewsChaseLoss;
        public string NewsChaseCompanyId;   // 뉴스 추격 손실이 확정된 종목 (컷신 화면 합성용)
        public string NewsChaseEventId;     // 그 매수의 근거가 된 사건 (화면에 직접 표시하지 않음)
        public int ArticlesRead;
        public int PostsRead;
        public long FurnitureSpent;
        public bool SettlementPrepared;
        public bool Settled;
        public long EndInvestable;
        public long EndNetFinancial;
        public long EndLifeProgress;
        /// <summary>아침 선택: work / rest / meet:&lt;id&gt; (비면 아직 고르지 않음)</summary>
        public string MorningChoice;
        /// <summary>선택형 연장 거래를 신청했는지 / 제안을 거절했는지</summary>
        public bool Extended;
        public bool ExtensionDeclined;
        public bool ReviewOpened;
        public Dictionary<string, int> ItemUses = new Dictionary<string, int>();
        public List<string> CutscenesUnlocked = new List<string>();
        public string CutscenePlayed;

        // ── 행복도·식사·생활 (하루 플레이 상세 설계 2장) ──
        public double HappyMorning;                 // 기상 시 행복도
        public long HappyBase;                      // 하루 기준 자금 B (기상 시 고정)
        public double HappyPnl;                     // 보유 노출 가격 변화 − 매매 비용 누적 P
        public double HappyPnlMin;                  // 장중 P 최솟값
        public int HappyLossTier;                   // 이미 적용한 손실 구간
        public double HappyNegUsed;                 // 오늘 소비한 감소 예산 (최대 30)
        public Dictionary<string, double> HappyMarks = new Dictionary<string, double>();
        public bool HappyProfitApplied, HappyCondEmptyApplied, HappyExtensionApplied, HappyRestApplied, HappyFurnitureApplied, HappyMealJudged;
        public List<string> HappyLog = new List<string>();
        public string MealKind;                     // 오늘 먹은 기본 식사 (비면 결식)
        public string JobKind;                      // 오늘 한 알바 (JobKinds 중 하나)
        public long JobBonus;                       // 실제 성과 보너스
        public long JobBonusCap;                    // 그 근무의 보너스 상한
        public string JobMistake;                   // 확인된 실수 종류 (payment/change/drop/late/wrong/missort), 없으면 null
        public double JobEndCondition = -1;         // 근무 직후 컨디션
        public bool JobSnapPlayed;                  // 오늘 퇴근 장면 재생함
        public bool JobQuit;                        // 중도 포기 (수입 0, 완료 횟수 제외)
        public string LifeAction;                   // 오늘 한 생활 행동 (산책·휴식·취미)
        /// <summary>잠자리 판정(결식·밤 장면 선택)을 마쳤는지. 불러오기로 벌점·해금이 중복되지 않게 한다.</summary>
        public bool NightPrepared;
        public string NightStoryMilestone;
        public bool NightCutsceneIsNew;

        // ── 직접 플레이 기록 (현재 구현 기준 및 검증 계획: EV-MANUAL-7D-001 일별 필수 열) ──
        public double LogJobSeconds = -1;           // 근무 시작 버튼부터 결과까지 실제 초 (모달로 멈춘 시간 포함)
        public double LogReadSeconds;               // 저녁 동안 브라우저(뉴스·커뮤니티)가 앞에 있던 실제 초
        public double LogTradeSeconds;              // 저녁 동안 증권 앱이 앞에 있던 실제 초
        public double LogPausedSeconds;             // 장중 수동 정지로 멈춰 있던 실제 초
        public List<string> LogFood = new List<string>();      // 음식 사용: 종류·시장 분·비용·회복 전후·버려진 회복량
        public double LogWastedRestore;             // 상한에 막혀 버려진 회복량 합계
        public List<string> LogBlinks = new List<string>();    // 눈 감김: 시각·배속·실제 초·가려진 시장 분
        public List<string> LogPurchases = new List<string>(); // 구매한 가구
        public int LogSessionEndMinute = -1;        // 장 종료(결산 확정) 시장 분
        public double LogCloseCondition = -1;       // 장 종료 시 컨디션
        public int LogAutoTicks;                    // 디버그 강제 진행으로 넘긴 시장 분 (자동 진행 구간 표시)
        public bool LogDebugUsed;                   // F12 디버그 패널 행동을 쓴 날
    }

    /// <summary>한 회차의 전체 진행 상태. 그대로 저장 파일이 된다.</summary>
    public class GameState
    {
        public int SaveVersion = 3;
        public ulong Seed;
        public int Day;
        public string Phase = "morning";   // morning / evening / night
        public int TicksPerDay;
        public int Substeps;
        public int SessionStartMinute;
        public int CurrentTick;
        public int SubIndex;
        public List<int> SessionStarts = new List<int>();

        public long Cash;
        public long StartingDebt;
        public Loan Loan;
        public Dictionary<string, Holding> Holdings = new Dictionary<string, Holding>();
        public List<TradeRecord> Trades = new List<TradeRecord>();

        public List<string> Tradable = new List<string>();
        public Dictionary<string, StockState> Stocks = new Dictionary<string, StockState>();
        public List<EventInstance> Events = new List<EventInstance>();
        public int EventSerial;
        public long EventRngCounter;

        public List<FeedItem> Feed = new List<FeedItem>();
        public List<PendingPub> Pending = new List<PendingPub>();
        public Dictionary<string, int> TemplateLastUsed = new Dictionary<string, int>();
        public long ContentRngCounter;
        public int FeedSerial;
        public Dictionary<string, int> ReadRumorTick = new Dictionary<string, int>();
        public Dictionary<string, int> ReadNewsTick = new Dictionary<string, int>();

        public double Condition = 100;
        /// <summary>행복도 0~100 (새 회차 65). 이전 저장에 없으면 65로 시작.</summary>
        public double Happiness = 65;
        public int MissedMealStreak;
        /// <summary>알바 종류별 끝까지 마친 횟수 (해금 조건).</summary>
        public Dictionary<string, int> JobCounts = new Dictionary<string, int>();
        public List<string> UnlockedJobs = new List<string>();
        /// <summary>주간 근무표 (주마다 처음 필요할 때 만들어 저장, 불러오기로 다시 뽑지 않음).</summary>
        public List<ScheduleDay> JobSchedule = new List<ScheduleDay>();
        public int DrainSuppressUntil;
        public int DrainReduceUntil;
        public double DrainReduceMult = 1;
        public int NextBlinkTick;
        public bool WarnedSleepy;
        public bool WarnedTired;

        public DayRecord Today = new DayRecord();
        public List<DayRecord> History = new List<DayRecord>();
        public long CumulativeRealized;
        /// <summary>생활 진척액 계산용: 회차 시작 현금, 실제 지불한 가구 금액 누계, 시작 부채 상환 누계.</summary>
        public long RunStartCash;
        public long CumulativeFurnitureSpent;
        public long CumulativeStartingDebtRepaid;
        public Dictionary<string, int> StoryUnlockedDay = new Dictionary<string, int>();
        public List<string> MeetingsDone = new List<string>();
        /// <summary>이번 회차에 퇴근 장면을 본 알바 종류 (첫 완료 장면 판정)</summary>
        public List<string> JobSnapKindsSeen = new List<string>();
        /// <summary>마지막으로 퇴근 장면을 재생한 날 (반복 간격)</summary>
        public int JobSnapLastDay = -99;
        /// <summary>사건을 미리 배정해 둔 마지막 틱 (연장 거래로 세션이 밀려도 빈 구간이 생기지 않게).</summary>
        public int EventsGeneratedUntil;
        public int ConsecutiveProfitNights;
        public bool EverTookLoan;

        public List<string> OwnedItems = new List<string>();
        public Dictionary<string, string> Equipped = new Dictionary<string, string>();
        public List<string> StoryUnlocked = new List<string>();
        public Dictionary<string, string> StoryChoices = new Dictionary<string, string>();
        public List<string> UnlockedThemes = new List<string>();
        public string ActiveTheme;
        public List<string> Flags = new List<string>();
        public List<string> Watchlist = new List<string>();

        public bool HasFlag(string f) { return Flags.Contains(f); }
        public void SetFlag(string f) { if (!Flags.Contains(f)) Flags.Add(f); }

        public int SessionStart { get { return SessionStarts.Count > Day ? SessionStarts[Day] : CurrentTick; } }
        /// <summary>기본 마감 (연장 전)</summary>
        public int BaseSessionEnd { get { return SessionStart + TicksPerDay; } }
        /// <summary>실제 마감: 연장을 신청했으면 연장 틱만큼 뒤</summary>
        public int SessionEnd { get { return BaseSessionEnd + (Today != null && Today.Extended ? ExtensionTicks : 0); } }
        /// <summary>연장 길이. 새 게임 때 설정에서 정해 저장한다 (0 = 연장 없음).</summary>
        public int ExtensionTicks;
        public bool InExtension { get { return Today != null && Today.Extended && CurrentTick >= BaseSessionEnd; } }
    }

    /// <summary>회차와 무관하게 유지되는 컷신 수집 기록.</summary>
    public class GalleryData
    {
        public Dictionary<string, GalleryEntry> Entries = new Dictionary<string, GalleryEntry>();
    }

    public class GalleryEntry
    {
        public string Id;
        public string FirstUnlockedAt;   // 실제 날짜
        public int FirstDay;
        public bool Seen;
        public int TimesPlayed;
    }

    public class SettingsData
    {
        public bool Reactions = true;
        public bool AutoSkipSeenCutscenes = false;
        public bool SkipDefaultBedtime = false;
        public bool ShowExactConditions = false;
        public float TextSpeed = 1f;
        public bool ShowNewsMarkers = true;
        public bool OrderConfirm = false;
        // 사운드 (사운드 기획: 전체·배경음·효과음 볼륨과 음소거 분리). 음수는 아직 정하지 않음 → GameConfig 기본값
        public float MasterVolume = -1f;
        public float BgmVolume = -1f;
        public float SfxVolume = -1f;
        public bool MasterMute;
        public bool BgmMute;
        public bool SfxMute;
    }
}
