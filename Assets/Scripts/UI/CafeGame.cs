using System;
using System.Collections.Generic;
using UnityEngine;

namespace StockGame
{
    /// <summary>
    /// 카페 (알바 7종 및 주간 선택 설계 2장). 주문 하나와 제조 칸 3개. 레시피는 늘 보이고, 재료를 순서대로 골라 「완성」.
    /// 정시·정확 +5,000원, 늦었지만 정확 +2,500원, 틀린 완성 0원 (최대 9잔·45,000원). 오답 뒤 0.5초 피드백 후 다음 주문.
    ///
    /// 글자: f_title, f_howto, f_info, f_time, f_stats, f_hint, f_order, f_order_name, f_order_count, f_recipe:i, f_slot:i, f_ing:i, r_cups, r_base, r_bonus, r_total, r_note
    /// 값: f_time_frac, f_order_frac / 색: f_time_color, f_order_color, f_order_bg, f_slot_color:i, f_ing_color:i
    /// 스프라이트: f_order_cup, f_slot_icon:i, f_ing_icon:i / 참거짓: intro, playing, result, can_make, can_undo, f_slot_has:i, r_has_garnish
    /// 행동: start, back, done, quit, ing0~ing8, undo, make
    /// </summary>
    public class CafeGame : UISource
    {
        enum Phase { Intro, Playing, Result }

        Phase phase;
        readonly List<int> orders = new List<int>();
        readonly List<string> slots = new List<string>();
        int index, onTime, late, wrong;
        float elapsed, orderT, feedbackT;
        bool feedback, quitting;
        long bonus, resultBase, resultBonus, resultGarnish;
        string hint;
        readonly System.Random rng = new System.Random();

        CafeJobCfg C { get { var c = GameConfig.Instance; return c != null ? c.job.cafe : new CafeJobCfg(); } }
        CafeMenuCfg Menu { get { var m = C.menus; return index < orders.Count && orders[index] < m.Count ? m[orders[index]] : null; } }

        public void Begin() { phase = Phase.Intro; quitting = false; ResetRun(); }

        void ResetRun()
        {
            elapsed = 0; index = 0; onTime = late = wrong = 0; bonus = 0; orderT = 0; feedback = false; hint = null;
            slots.Clear(); orders.Clear();
            int menus = Mathf.Max(1, C.menus.Count);
            int last = -1;
            for (int i = 0; i < Mathf.Max(1, C.maxOrders); i++)
            {
                int m = rng.Next(menus);
                if (m == last && menus > 1) m = (m + 1 + rng.Next(menus - 1)) % menus;
                orders.Add(m); last = m;
            }
        }

        CafeIngredientCfg Ing(string id) { foreach (var i in C.ingredients) if (i.id == id) return i; return null; }
        CafeIngredientCfg IngAt(int i) { var l = C.ingredients; return i >= 0 && i < l.Count ? l[i] : null; }
        string IngName(string id) { var i = Ing(id); return i != null ? i.name : id; }

        void Update()
        {
            if (phase != Phase.Playing || GameRoot.I == null || GameRoot.I.HasModal) return;
            Tick(Mathf.Min(Time.unscaledDeltaTime, 0.1f));
        }

        public void Tick(float dt)
        {
            if (phase != Phase.Playing) return;
            elapsed += dt;
            if (feedback) { feedbackT -= dt; if (feedbackT <= 0) NextOrder(); }
            else orderT += dt;
            if (phase == Phase.Playing && elapsed >= C.durationSeconds) Finish(true);
        }

        public void AddIngredient(int i)
        {
            if (phase != Phase.Playing || feedback || slots.Count >= 3) return;
            var ing = IngAt(i);
            if (ing != null) { slots.Add(ing.id); SoundManager.Play("job_cafe_ingredient"); }
        }

        public void Undo() { if (phase == Phase.Playing && !feedback && slots.Count > 0) slots.RemoveAt(slots.Count - 1); }

        public void Make()
        {
            if (phase != Phase.Playing || feedback || slots.Count < 3 || Menu == null) return;
            var cfg = C;
            bool right = Menu.steps.Count == slots.Count;
            for (int i = 0; right && i < slots.Count; i++) if (Menu.steps[i] != slots[i]) right = false;
            if (right)
            {
                bool inTime = orderT <= cfg.orderOnTimeSeconds;
                long add = inTime ? cfg.onTimeBonus : cfg.lateBonus;
                bonus += add;
                if (inTime) onTime++; else late++;
                SoundManager.Play("ui_success");
                hint = (inTime ? "완성! 제시간에 나갔어요 +" : "완성! 조금 늦었어요 +") + Fmt.Won(add);
                feedbackT = cfg.rightFeedbackSeconds;
            }
            else
            {
                wrong++;
                SoundManager.Play("job_wrong");
                hint = "순서가 달라요. 정답: " + Recipe(Menu);
                feedbackT = cfg.wrongFeedbackSeconds + 0.7f;
            }
            feedback = true;
        }

        void NextOrder()
        {
            feedback = false;
            slots.Clear();
            orderT = 0;
            index++;
            if (index >= orders.Count) Finish(true);
        }

        void Finish(bool finished)
        {
            if (phase != Phase.Playing) return;
            phase = Phase.Result;
            quitting = !finished;
            var cfg = C;
            resultBase = finished ? cfg.basePay : 0;
            resultBonus = finished ? Math.Min(cfg.bonusCap, bonus) : 0;
            resultGarnish = Game.I.CompleteJob(resultBase + resultBonus, "cafe", finished, resultBonus, cfg.bonusCap, wrong > 0 ? "wrong" : null);
        }

        string Recipe(CafeMenuCfg m)
        {
            var parts = new List<string>();
            foreach (var s in m.steps) parts.Add(IngName(s));
            return string.Join(" → ", parts.ToArray());
        }

        static int Idx(string key) { int i; return int.TryParse(key.Substring(key.IndexOf(':') + 1), out i) ? i : -1; }

        // ───────────────────────── UISource ─────────────────────────

        public override string Text(string key, Ctx c)
        {
            var cfg = C;
            if (key.StartsWith("f_recipe:")) { int i = Idx(key); return i >= 0 && i < cfg.menus.Count ? cfg.menus[i].name + "\n" + Recipe(cfg.menus[i]) : ""; }
            if (key.StartsWith("f_slot:")) { int i = Idx(key); return i >= 0 && i < slots.Count ? IngName(slots[i]) : (i + 1) + "번째"; }
            if (key.StartsWith("f_ing:")) { var ing = IngAt(Idx(key)); return ing != null ? ing.name : ""; }
            switch (key)
            {
                case "f_title": return cfg.name;
                case "f_howto": return cfg.howto;
                case "f_info": return "제한 " + cfg.durationSeconds.ToString("0") + "초 · 기본급 " + Fmt.Won(cfg.basePay) + " · 정시·정확 +" + Fmt.Won(cfg.onTimeBonus) + " · 늦게 정확 +" + Fmt.Won(cfg.lateBonus) + " (보너스 최대 " + Fmt.Won(cfg.bonusCap) + ") · 컨디션 −" + cfg.conditionCost.ToString("0");
                case "f_time": return "남은 시간 " + Mathf.CeilToInt(Mathf.Max(0, cfg.durationSeconds - elapsed)) + "초";
                case "f_stats": return "정시 " + onTime + " · 늦음 " + late + " · 틀림 " + wrong + " · 보너스 " + Fmt.Won(Math.Min(cfg.bonusCap, bonus));
                case "f_order_name": return Menu != null ? Menu.name : "";
                case "f_order": return Menu != null ? (Menu.iced ? "차가운 음료" : "따뜻한 음료") + (orderT > cfg.orderOnTimeSeconds && !feedback ? " · 조금 늦었어요" : "") : "";
                case "f_order_count": return "주문 " + Mathf.Min(index + 1, orders.Count) + " / " + orders.Count;
                case "f_hint":
                    if (feedback && !string.IsNullOrEmpty(hint)) return hint;
                    return slots.Count < 3 ? "레시피 순서대로 재료를 고르세요 (" + slots.Count + " / 3)" : "다 골랐어요. 「완성」을 누르세요.";
                case "r_cups": return "정시 " + onTime + "잔 · 늦음 " + late + "잔 · 틀림 " + wrong + "잔";
                case "r_base": return Fmt.Won(resultBase);
                case "r_bonus": return Fmt.Won(resultBonus);
                case "r_total": return Fmt.Won(resultBase + resultBonus - resultGarnish) + (resultGarnish > 0 ? " (연체 상환 " + Fmt.Won(resultGarnish) + ")" : "");
                case "r_note": return quitting ? "중간에 그만둬서 오늘 알바 수입은 없어요." : "수고했어요. 커피 향이 아직 손에 남아 있어요.";
            }
            return null;
        }

        public override float Value(string key, Ctx c)
        {
            if (key == "f_time_frac") return Mathf.Clamp01(1f - elapsed / Mathf.Max(1f, C.durationSeconds));
            if (key == "f_order_frac") return Mathf.Clamp01(1f - orderT / Mathf.Max(0.5f, C.orderOnTimeSeconds));
            return 0;
        }

        public override string ColorKey(string key, Ctx c)
        {
            if (key == "f_time_color") return Value("f_time_frac", c) > 0.2f ? "accent" : "warning";
            if (key == "f_order_color") return orderT <= C.orderOnTimeSeconds ? "mint" : "warning";
            if (key == "f_order_bg") return Menu != null ? Menu.color : "#FFFFFF";
            if (key.StartsWith("f_slot_color:"))
            {
                int i = Idx(key);
                if (feedback && Menu != null && i < slots.Count) return i < Menu.steps.Count && Menu.steps[i] == slots[i] ? "#CFF1DA" : "#FFD3D3";
                var ing = i < slots.Count ? Ing(slots[i]) : null;
                return ing != null ? ing.color : "#F4F6FA";
            }
            if (key.StartsWith("f_ing_color:")) { var ing = IngAt(Idx(key)); return ing != null ? ing.color : "#FFFFFF"; }
            return null;
        }

        public override Sprite SpriteOf(string key, Ctx c)
        {
            if (key == "f_order_cup") return Menu == null ? null : (Menu.iced ? C.icedCup : C.hotCup);
            if (key.StartsWith("f_slot_icon:")) { int i = Idx(key); var ing = i >= 0 && i < slots.Count ? Ing(slots[i]) : null; return ing != null ? ing.icon : null; }
            if (key.StartsWith("f_ing_icon:")) { var ing = IngAt(Idx(key)); return ing != null ? ing.icon : null; }
            return null;
        }

        public override bool Flag(string key, Ctx c)
        {
            if (key.StartsWith("f_slot_has:")) { int i = Idx(key); return i >= 0 && i < slots.Count; }
            if (key.StartsWith("f_ing_has:")) return IngAt(Idx(key)) != null;
            switch (key)
            {
                case "intro": return phase == Phase.Intro;
                case "playing": return phase == Phase.Playing;
                case "result": return phase == Phase.Result;
                case "can_make": return phase == Phase.Playing && !feedback && slots.Count == 3;
                case "can_undo": return phase == Phase.Playing && !feedback && slots.Count > 0;
                case "can_pick": return phase == Phase.Playing && !feedback && slots.Count < 3;
                case "r_has_garnish": return resultGarnish > 0;
            }
            return false;
        }

        public override void Act(string action, Ctx c)
        {
            if (action.StartsWith("ing")) { int i; if (int.TryParse(action.Substring(3), out i)) AddIngredient(i); return; }
            switch (action)
            {
                case "start": if (phase == Phase.Intro) { ResetRun(); phase = Phase.Playing; Game.I.MarkJobStart(); } break;
                case "back": if (phase == Phase.Intro) GameRoot.I.Go(ScreenId.Home); break;
                case "done": GameRoot.I.AfterJob(); break;
                case "undo": Undo(); break;
                case "make": Make(); break;
                case "quit":
                    if (phase != Phase.Playing) break;
                    GameRoot.I.Confirm("근무 그만두기", "지금 그만두면 오늘 알바 수입은 0원이고, 오늘 근무 기회도 끝나요. 그만둘까요?", "그만두기", () => Finish(false));
                    break;
            }
        }

        // 테스트용
        public List<string> CurrentRecipe { get { return Menu != null ? new List<string>(Menu.steps) : null; } }
        public int IngredientIndex(string id) { var l = C.ingredients; for (int i = 0; i < l.Count; i++) if (l[i].id == id) return i; return -1; }
        public bool InFeedback { get { return feedback; } }
    }
}
