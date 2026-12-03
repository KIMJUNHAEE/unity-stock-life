using System;
using System.Collections.Generic;

namespace StockGame
{
    /// <summary>
    /// 행복도 (docs/하루 플레이 상세 설계.md 2장). 0~100, 새 회차 65. 수면으로 초기화하지 않고 자연 감소도 없다.
    /// 가격·정보·체결·주문·알바 기본급에는 영향이 없고, 표정·대사·밤 장면 조건에만 쓴다.
    ///
    /// · 투자 손실: 실제 보유 수량에 노출된 가격 변화와 매매 비용만 누적한 당일 손익 P.
    ///   하루 기준 자금 B(기상 시 고정)에 대한 장중 최대 손실률 구간이 올라갈 때 누적 차감액의 차이만 적용.
    /// · 하루 감소 합계는 최대 30 (예정 차감량 기준으로 예산 소비).
    /// · 결식(수면 직전) −6, 3일 이상 연속 결식 추가 −4, 컨디션 0 −3, 연장 거래 −2 (각 하루 1회).
    /// · 회복: 식사·간식(첫 1회)·휴식·생활 행동·처음 산 가구(하루 1회)·결산 수익(+1% 이상, 하루 1회).
    /// </summary>
    public partial class Game
    {
        public double Happiness { get { return S != null ? S.Happiness : 0; } }

        double HCfg(string key, double def) { return Cfg.D("balance", "happiness." + key, def); }

        /// <summary>행복도 단계 이름 (일상 감정 표현. 진단·질병 시스템 아님).</summary>
        public string HappinessStageName()
        {
            double h = Happiness;
            if (h >= 70) return "만족";
            if (h >= 40) return "평상";
            if (h >= 20) return "우울한 기분";
            return "기운 없음";
        }

        /// <summary>
        /// 행복도 변화. 음수는 하루 감소 예산(기본 30) 안에서만 적용하고, 예정 차감량 기준으로 예산을 소비한다.
        /// 반환값: 실제로 바뀐 양.
        /// </summary>
        public double ChangeHappiness(double delta, string reason)
        {
            if (S == null || delta == 0) return 0;
            double max = HCfg("max_value", 100);
            double before = S.Happiness;
            if (delta < 0)
            {
                double cap = HCfg("daily_negative_cap", 30);
                double room = Math.Max(0, cap - S.Today.HappyNegUsed);
                double planned = Math.Min(-delta, room);
                if (planned <= 0) return 0;
                S.Today.HappyNegUsed += planned;
                S.Happiness = Math.Max(0, S.Happiness - planned);
            }
            else S.Happiness = Math.Min(max, S.Happiness + delta);
            double d = S.Happiness - before;
            if (!string.IsNullOrEmpty(reason))
                S.Today.HappyLog.Add(reason + " " + (delta > 0 ? "+" : "") + Math.Round(delta, 1));
            return d;
        }

        /// <summary>기상 시: 오늘 기준 자금 B 고정, 손익 추적 시작점 설정.</summary>
        void HappyWake()
        {
            var t = S.Today;
            t.HappyMorning = S.Happiness;
            t.HappyBase = Math.Max(InvestableAssets() - LoanOwed(), (long)HCfg("base_floor", 60000));
            t.HappyPnl = 0;
            t.HappyPnlMin = 0;
            t.HappyLossTier = 0;
            t.HappyMarks.Clear();
            foreach (var kv in S.Stocks) t.HappyMarks[kv.Key] = kv.Value.Price;
        }

        /// <summary>
        /// 직전 표시 이후 가격 변화 × 그동안의 보유 수량을 P에 더하고 표시를 현재가로 옮긴다.
        /// 매매 직전·틱 끝마다 호출. 표시가 없는 종목(이전 저장)은 지금 가격을 시작점으로 삼아 소급하지 않는다.
        /// </summary>
        void HappyMark()
        {
            if (S == null || HiddenSim) return;
            var t = S.Today;
            if (t.HappyBase <= 0) t.HappyBase = Math.Max(InvestableAssets() - LoanOwed(), (long)HCfg("base_floor", 60000));
            foreach (var kv in S.Stocks)
            {
                double mark;
                double price = kv.Value.Price;
                if (t.HappyMarks.TryGetValue(kv.Key, out mark))
                {
                    Holding h;
                    if (S.Holdings.TryGetValue(kv.Key, out h) && h.Qty > 0) t.HappyPnl += h.Qty * (price - mark);
                }
                t.HappyMarks[kv.Key] = price;
            }
            HappyCheckLoss();
        }

        /// <summary>매매 비용 (수수료·매도세)은 체결 때만 P에서 뺀다. 매도 자체는 손익을 다시 더하거나 빼지 않는다.</summary>
        void HappyFee(long fee)
        {
            if (S == null || HiddenSim || fee <= 0) return;
            S.Today.HappyPnl -= fee;
            HappyCheckLoss();
        }

        void HappyCheckLoss()
        {
            var t = S.Today;
            if (t.HappyPnl < t.HappyPnlMin) t.HappyPnlMin = t.HappyPnl;
            if (t.HappyBase <= 0) return;
            double d = Math.Max(0, -t.HappyPnlMin) / t.HappyBase;
            int tier = 0;
            double total = 0;
            var tiers = Cfg.A("balance", "happiness.loss_tiers");
            for (int i = 0; i < tiers.Count; i++)
                if (d >= J.D(tiers[i], "min_ratio", 1)) { tier = i + 1; total = J.D(tiers[i], "total", 0); }
            if (tier <= t.HappyLossTier) return;
            double already = 0;
            if (t.HappyLossTier > 0 && t.HappyLossTier <= tiers.Count) already = J.D(tiers[t.HappyLossTier - 1], "total", 0);
            t.HappyLossTier = tier;
            ChangeHappiness(-(total - already), "투자 손실 " + Math.Round(d * 100, 1) + "%");
        }

        /// <summary>결산 시 하루 1회: 최종 P가 B의 +1% 이상이면 +4. 과거 차감은 취소하지 않는다.</summary>
        void HappySettle()
        {
            var t = S.Today;
            if (t.HappyProfitApplied) return;
            HappyMark();
            t.HappyProfitApplied = true;
            if (t.HappyBase > 0 && t.HappyPnl >= t.HappyBase * HCfg("profit_ratio", 0.01))
                ChangeHappiness(HCfg("profit_bonus", 4), "오늘 투자 수익");
        }

        void HappyConditionEmpty()
        {
            if (S.Today.HappyCondEmptyApplied) return;
            S.Today.HappyCondEmptyApplied = true;
            ChangeHappiness(-HCfg("condition_empty", 3), "컨디션 소진");
        }

        void HappyExtension()
        {
            if (S.Today.HappyExtensionApplied) return;
            S.Today.HappyExtensionApplied = true;
            ChangeHappiness(-HCfg("extension", 2), "연장 거래");
        }

        void HappyRest()
        {
            if (S.Today.HappyRestApplied) return;
            S.Today.HappyRestApplied = true;
            ChangeHappiness(HCfg("rest_bonus", 6), "아침 휴식");
        }

        void HappyFurniture()
        {
            if (S.Today.HappyFurnitureApplied) return;
            S.Today.HappyFurnitureApplied = true;
            ChangeHappiness(HCfg("first_furniture", 6), "새 가구");
        }

        /// <summary>수면 확정 직전 하루 1회: 결식 판정과 연속 결식 기록.</summary>
        void HappyMealJudgement()
        {
            var t = S.Today;
            if (t.HappyMealJudged) return;
            t.HappyMealJudged = true;
            if (MealDoneToday())
            {
                S.MissedMealStreak = 0;
                return;
            }
            S.MissedMealStreak++;
            double pen = HCfg("missed_meal", 6);
            if (S.MissedMealStreak >= (int)HCfg("missed_meal_streak_days", 3)) pen += HCfg("missed_meal_streak_extra", 4);
            ChangeHappiness(-pen, S.MissedMealStreak >= 3 ? "연속 결식" : "결식");
        }

        /// <summary>오늘 기본 식사를 했는지 (비상식 포함, 간식·음료는 제외). 예전 저장의 meal 사용 기록도 식사로 본다.</summary>
        public bool MealDoneToday()
        {
            if (S == null) return false;
            if (!string.IsNullOrEmpty(S.Today.MealKind)) return true;
            return ItemUsesToday("meal") > 0;
        }

        // ───────────────────────── 생활 행동 (마감 후 하루 1회) ─────────────────────────

        public List<object> LifeActions() { return new List<object>(Cfg.O("balance", "happiness.life_actions").Values); }

        public Dictionary<string, object> LifeAction(string key) { return Cfg.Get("balance", "happiness.life_actions." + key) as Dictionary<string, object>; }

        public bool LifeActionAvailable() { return S != null && S.Phase == "night" && string.IsNullOrEmpty(S.Today.LifeAction); }

        /// <summary>산책·휴식·취미 중 하나. 성공 시 null.</summary>
        public string DoLifeAction(string key)
        {
            var a = LifeAction(key);
            if (a == null) return "알 수 없는 행동입니다.";
            if (S.Phase != "night") return "생활 행동은 거래를 마친 뒤에 할 수 있어요.";
            if (!string.IsNullOrEmpty(S.Today.LifeAction)) return "오늘 생활 행동은 이미 했어요.";
            long price = J.L(a, "price", 0);
            if (S.Cash < price) return "현금이 부족합니다.";
            S.Cash -= price;
            S.Today.LifeAction = key;
            double max = Cfg.D("balance", "condition.max_value", 100);
            S.Condition = Math.Min(max, S.Condition + J.D(a, "condition", 0));
            ChangeHappiness(J.D(a, "happiness", 0), J.S(a, "name", key));
            React("life_" + key);
            Save();
            return null;
        }
    }
}
