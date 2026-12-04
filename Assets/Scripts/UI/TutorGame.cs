using System;
using System.Collections.Generic;
using UnityEngine;

namespace StockGame
{
    /// <summary>
    /// 과외 알바 (하루 플레이 상세 설계 3장). 90초, 최대 5세트, 같은 근무 안에서 문제 중복 없음.
    /// 세트: 수강생 풀이에서 틀린 줄 고르기 → 설명 카드 3개 중 고르기 → 확인 문제.
    /// 설명·확인을 모두 맞히면 세트당 +10,000. 틀리면 한 줄 해설 뒤 다음 세트. 시간이 끝나면 진행 중 세트는 미완료.
    ///
    /// 글자: t_title, t_howto, t_info, t_time, t_stats, t_topic, t_problem, t_stage, t_speech, t_feedback,
    ///       st_text, ex_text, ck_text, t_check, r_sets, r_base, r_bonus, r_total, r_note
    /// 값: t_time_frac / 색: t_time_color, st_color, ex_color, ck_color
    /// 참거짓: intro, playing, result, stage_step, stage_explain, stage_check, stage_feedback, r_has_garnish
    /// 목록: steps, explains, checks / 행동: start, back, done, quit, pick_step, pick_explain, pick_check, next
    /// </summary>
    public class TutorGame : UISource
    {
        enum Phase { Intro, Playing, Result }
        enum Stage { Step, Explain, Check, Feedback }

        Phase phase;
        Stage stage;
        float elapsed;
        int setIndex, setsCorrect, setsDone;
        readonly List<int> order = new List<int>();
        TutorProblemCfg cur;
        readonly List<int> exOrder = new List<int>();
        readonly List<int> ckOrder = new List<int>();
        int pickedStep = -1, pickedEx = -1, pickedCk = -1;
        bool stepRight, setRight;
        string feedback, speech;
        long resultBase, resultBonus, resultGarnish;
        bool quitting;
        readonly System.Random rng = new System.Random();

        TutorJobCfg C { get { var c = GameConfig.Instance; return c != null ? c.job.tutor : new TutorJobCfg(); } }

        public void Begin()
        {
            phase = Phase.Intro;
            quitting = false;
        }

        void ResetRun()
        {
            elapsed = 0; setIndex = 0; setsCorrect = 0; setsDone = 0;
            order.Clear();
            for (int i = 0; i < C.problems.Count; i++) order.Add(i);
            for (int i = order.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); int t = order[i]; order[i] = order[j]; order[j] = t; }
            LoadSet();
        }

        void LoadSet()
        {
            int max = Mathf.Min(C.maxSets, order.Count);
            if (setIndex >= max) { Finish(true); return; }
            cur = C.problems[order[setIndex]];
            stage = Stage.Step;
            pickedStep = pickedEx = pickedCk = -1;
            stepRight = setRight = false;
            feedback = null;
            speech = setIndex == 0 ? "선생님, 여기 풀었는데 답이 이상해요. 어디가 틀렸을까요?" : Pick("이번 것도 봐 주세요.", "이건 맞은 것 같은데… 확인해 주세요.", "여기서 막혔어요.");
            Shuffle(exOrder, cur.explanations.Count);
            Shuffle(ckOrder, cur.checkChoices.Count);
        }

        string Pick(params string[] s) { return s[rng.Next(s.Length)]; }

        void Shuffle(List<int> l, int n)
        {
            l.Clear();
            for (int i = 0; i < n; i++) l.Add(i);
            for (int i = n - 1; i > 0; i--) { int j = rng.Next(i + 1); int t = l[i]; l[i] = l[j]; l[j] = t; }
        }

        void Update()
        {
            if (phase != Phase.Playing || GameRoot.I.HasModal) return;
            elapsed += Time.unscaledDeltaTime;
            if (elapsed >= C.durationSeconds) Finish(true);
        }

        void EndSet(bool right, string fb)
        {
            setRight = right;
            setsDone++;
            if (right) setsCorrect++;
            SoundManager.Play(right ? "job_tutor_submit" : "job_wrong");
            feedback = fb;
            speech = right ? Pick("아, 이제 알겠어요!", "그렇구나. 다음엔 안 틀릴 것 같아요.", "설명 듣고 나니 쉽네요.") : Pick("아… 다시 볼게요.", "헷갈렸네요. 해설 기억해 둘게요.");
            stage = Stage.Feedback;
        }

        void Finish(bool finished)
        {
            if (phase != Phase.Playing) return;
            phase = Phase.Result;
            quitting = !finished;
            var cfg = C;
            resultBase = finished ? cfg.basePay : 0;
            resultBonus = finished ? Math.Max(0, Math.Min(cfg.bonusCap, setsCorrect * cfg.setBonus)) : 0;
            resultGarnish = Game.I.CompleteJob(resultBase + resultBonus, "tutor", finished, resultBonus, cfg.bonusCap, setsDone > setsCorrect ? "wrong" : null);
        }

        // ───────────────────────── UISource ─────────────────────────

        public override string Text(string key, Ctx c)
        {
            var cfg = C;
            switch (key)
            {
                case "t_title": return cfg.name + " 알바";
                case "t_howto": return cfg.howto;
                case "t_info": return "제한 " + cfg.durationSeconds.ToString("0") + "초 · 최대 " + cfg.maxSets + "세트 · 기본급 " + Fmt.Won(cfg.basePay) + " · 세트당 +" + Fmt.Won(cfg.setBonus) + " (최대 " + Fmt.Won(cfg.bonusCap) + ") · 컨디션 −" + cfg.conditionCost.ToString("0");
                case "t_time": return "남은 시간 " + Mathf.CeilToInt(Mathf.Max(0, cfg.durationSeconds - elapsed)) + "초";
                case "t_stats": return "세트 " + Mathf.Min(setIndex + 1, Mathf.Min(cfg.maxSets, order.Count)) + " / " + Mathf.Min(cfg.maxSets, order.Count) + " · 맞힌 세트 " + setsCorrect;
                case "t_topic": return cur != null ? cur.topic : "";
                case "t_problem": return cur != null ? cur.problem : "";
                case "t_speech": return speech ?? "";
                case "t_stage":
                    switch (stage)
                    {
                        case Stage.Step: return "① 풀이에서 틀린 줄을 골라 주세요.";
                        case Stage.Explain: return stepRight ? "② 맞아요. 어떻게 설명할까요?" : "② 틀린 줄은 " + (cur.wrongStep + 1) + "번이에요. 어떻게 설명할까요?";
                        case Stage.Check: return "③ 이해했는지 확인 문제를 내 봐요.";
                        default: return setRight ? "세트 완료! +" + Fmt.Won(cfg.setBonus) : "이번 세트는 보너스 없음";
                    }
                case "t_check": return cur != null ? cur.check : "";
                case "t_feedback": return feedback ?? "";
                case "st_text": return cur != null && c.Index < cur.steps.Count ? (c.Index + 1) + ".  " + cur.steps[c.Index] : "";
                case "ex_text": return cur != null && c.Index < exOrder.Count ? cur.explanations[exOrder[c.Index]] : "";
                case "ck_text": return cur != null && c.Index < ckOrder.Count ? cur.checkChoices[ckOrder[c.Index]] : "";
                case "r_sets": return "맞힌 세트 " + setsCorrect + " / 진행 " + setsDone;
                case "r_base": return Fmt.Won(resultBase);
                case "r_bonus": return Fmt.Won(resultBonus);
                case "r_total": return Fmt.Won(resultBase + resultBonus - resultGarnish) + (resultGarnish > 0 ? " (연체 상환 " + Fmt.Won(resultGarnish) + ")" : "");
                case "r_note": return quitting ? "중간에 그만둬서 오늘 알바 수입은 없어요." : "수고했어요. 이제 저녁이에요.";
            }
            return null;
        }

        public override float Value(string key, Ctx c)
        {
            if (key == "t_time_frac") return Mathf.Clamp01(1f - elapsed / Mathf.Max(1f, C.durationSeconds));
            return 0;
        }

        public override string ColorKey(string key, Ctx c)
        {
            if (cur == null) return null;
            switch (key)
            {
                case "t_time_color": return Value("t_time_frac", c) > 0.2f ? "accent" : "warning";
                case "st_color":
                    if (stage == Stage.Step) return "#F1F5FB";
                    if (c.Index == cur.wrongStep) return "#FBE0CF";
                    return c.Index == pickedStep ? "#F1F5FB" : "#FFFFFF";
                case "ex_color":
                    if (stage == Stage.Explain || pickedEx < 0) return "#F1F5FB";
                    if (exOrder[c.Index] == 0) return "#D6F1E4";
                    return c.Index == pickedEx ? "#FBE0CF" : "#FFFFFF";
                case "ck_color":
                    if (stage == Stage.Check || pickedCk < 0) return "#F1F5FB";
                    if (ckOrder[c.Index] == 0) return "#D6F1E4";
                    return c.Index == pickedCk ? "#FBE0CF" : "#FFFFFF";
            }
            return null;
        }

        public override bool Flag(string key, Ctx c)
        {
            switch (key)
            {
                case "intro": return phase == Phase.Intro;
                case "playing": return phase == Phase.Playing;
                case "result": return phase == Phase.Result;
                case "stage_step": return phase == Phase.Playing && stage == Stage.Step;
                case "stage_explain": return phase == Phase.Playing && (stage == Stage.Explain || (stage == Stage.Feedback && pickedCk < 0));
                case "stage_check": return phase == Phase.Playing && (stage == Stage.Check || (stage == Stage.Feedback && pickedCk >= 0));
                case "stage_feedback": return phase == Phase.Playing && stage == Stage.Feedback;
                case "can_step": return phase == Phase.Playing && stage == Stage.Step;
                case "can_explain": return phase == Phase.Playing && stage == Stage.Explain;
                case "can_check": return phase == Phase.Playing && stage == Stage.Check;
                case "r_has_garnish": return resultGarnish > 0;
            }
            return false;
        }

        public override int Count(string list)
        {
            if (cur == null) return 0;
            if (list == "steps") return cur.steps.Count;
            if (list == "explains") return exOrder.Count;
            if (list == "checks") return ckOrder.Count;
            return 0;
        }

        public override void Act(string action, Ctx c)
        {
            switch (action)
            {
                case "start":
                    if (phase != Phase.Intro) break;
                    if (C.problems.Count == 0) { GameRoot.I.Toast("과외 문제 목록이 비어 있어요 (GameConfig ▸ 알바 ▸ 과외)."); break; }
                    phase = Phase.Playing;
                    ResetRun();
                    Game.I.MarkJobStart();
                    break;
                case "back": if (phase == Phase.Intro) GameRoot.I.Go(ScreenId.Home); break;
                case "done": GameRoot.I.AfterJob(); break;
                case "quit":
                    if (phase != Phase.Playing) break;
                    GameRoot.I.Confirm("근무 그만두기", "지금 그만두면 오늘 알바 수입은 0원이고, 오늘 근무 기회도 끝나요. 그만둘까요?", "그만두기", () => Finish(false));
                    break;
                case "pick_step":
                    if (phase != Phase.Playing || stage != Stage.Step || cur == null) break;
                    pickedStep = c.Index;
                    stepRight = c.Index == cur.wrongStep;
                    speech = stepRight ? "아, 거기였군요." : "음… 거기는 맞게 한 것 같은데요?";
                    stage = Stage.Explain;
                    break;
                case "pick_explain":
                    if (phase != Phase.Playing || stage != Stage.Explain || cur == null || c.Index >= exOrder.Count) break;
                    pickedEx = c.Index;
                    if (exOrder[c.Index] == 0) { stage = Stage.Check; speech = "그럼 비슷한 문제도 풀 수 있을까요?"; }
                    else EndSet(false, cur.hint);
                    break;
                case "pick_check":
                    if (phase != Phase.Playing || stage != Stage.Check || cur == null || c.Index >= ckOrder.Count) break;
                    pickedCk = c.Index;
                    if (ckOrder[c.Index] == 0) EndSet(true, "정답은 " + cur.checkChoices[0] + ". " + cur.hint);
                    else EndSet(false, "정답은 " + cur.checkChoices[0] + ". " + cur.hint);
                    break;
                case "next":
                    if (phase != Phase.Playing || stage != Stage.Feedback) break;
                    setIndex++;
                    LoadSet();
                    break;
            }
        }
    }
}
