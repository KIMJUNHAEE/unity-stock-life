using System;
using System.Collections.Generic;
using UnityEngine;

namespace StockGame
{
    /// <summary>
    /// 사무보조 (알바 7종 및 주간 선택 설계 2장). 왼쪽 원본과 오른쪽 입력본(날짜·수량·금액·품목)을 비교해
    /// 다른 칸을 표시하고 제출하거나, 모두 같으면 「이상 없음」. 한 문서 오류 최대 2개, 이상 없는 문서 최소 2건.
    /// 문서 전체를 정확히 판정하면 +5,000원(상한 35,000원). 오류는 원본에서 확인할 수 있는 값만 바꾼다.
    ///
    /// 글자: o_title, o_howto, o_info, o_time, o_stats, o_hint, o_doc, o_label:i, o_orig:i, o_in:i, r_docs, r_base, r_bonus, r_total, r_note
    /// 값: o_time_frac / 색: o_time_color, o_row_color:i / 참거짓: intro, playing, result, can_submit, r_has_garnish
    /// 행동: start, back, done, quit, mark0~3, submit, clean
    /// </summary>
    public class OfficeGame : UISource
    {
        enum Phase { Intro, Playing, Result }

        class Doc
        {
            public string[] Orig = new string[4];
            public string[] Input = new string[4];
            public bool[] Wrong = new bool[4];
        }

        static readonly string[] Labels = { "날짜", "수량", "금액", "품목" };
        static readonly string[][] Items =
        {
            new[] { "A4 용지 5묶음", "A4 용지 3묶음" }, new[] { "볼펜 세트", "볼펜 단품" }, new[] { "파일철 (파랑)", "파일철 (빨강)" },
            new[] { "포스트잇 대", "포스트잇 소" }, new[] { "토너 검정", "토너 컬러" }, new[] { "스테이플러 심", "스테이플러" },
            new[] { "클립 상자", "집게 상자" }, new[] { "견출지", "라벨지" }, new[] { "수정 테이프", "수정액" }, new[] { "봉투 (대)", "봉투 (중)" },
        };

        Phase phase;
        readonly List<Doc> docs = new List<Doc>();
        readonly bool[] marks = new bool[4];
        int index, correct, wrongDocs, judged;
        float elapsed, feedbackT;
        bool feedback, lastRight, quitting;
        long resultBase, resultBonus, resultGarnish;
        string hint;
        readonly System.Random rng = new System.Random();

        OfficeJobCfg C { get { var c = GameConfig.Instance; return c != null ? c.job.office : new OfficeJobCfg(); } }
        Doc Cur { get { return index >= 0 && index < docs.Count ? docs[index] : null; } }
        long Bonus { get { return Math.Min(C.bonusCap, correct * C.docBonus); } }

        public void Begin() { phase = Phase.Intro; quitting = false; ResetRun(); }

        void ResetRun()
        {
            elapsed = 0; index = 0; correct = wrongDocs = judged = 0; feedback = false; hint = null;
            for (int i = 0; i < 4; i++) marks[i] = false;
            BuildDocs();
        }

        /// <summary>문서 목록: 오류 개수 배열(이상 없음 최소 2건, 나머지 1~2개)을 섞어 만든다.</summary>
        void BuildDocs()
        {
            docs.Clear();
            var cfg = C;
            int n = Mathf.Max(1, cfg.docCount);
            int clean = Mathf.Clamp(cfg.cleanDocsMin, 0, n);
            var counts = new List<int>();
            for (int i = 0; i < n; i++) counts.Add(i < clean ? 0 : (i - clean) % 3 == 2 ? 2 : (i - clean) % 2 == 0 ? 1 : 2);
            for (int i = counts.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); var t = counts[i]; counts[i] = counts[j]; counts[j] = t; }
            foreach (var errs in counts) docs.Add(MakeDoc(errs));
        }

        Doc MakeDoc(int errors)
        {
            var d = new Doc();
            int month = rng.Next(1, 13), day = rng.Next(1, 29);
            int qty = rng.Next(3, 61);
            int amount = rng.Next(12, 990) * 100;
            var item = Items[rng.Next(Items.Length)];
            d.Orig[0] = month.ToString("00") + "/" + day.ToString("00");
            d.Orig[1] = qty + "개";
            d.Orig[2] = amount.ToString("#,0") + "원";
            d.Orig[3] = item[0];
            for (int i = 0; i < 4; i++) d.Input[i] = d.Orig[i];
            var slots = new List<int> { 0, 1, 2, 3 };
            for (int e = 0; e < errors && slots.Count > 0; e++)
            {
                int k = slots[rng.Next(slots.Count)];
                slots.Remove(k);
                d.Wrong[k] = true;
                switch (k)
                {
                    case 0:
                        {
                            int nd = day + (rng.Next(2) == 0 ? -1 : 1) * rng.Next(1, 4);
                            if (nd < 1) nd = day + 2; if (nd > 28) nd = day - 2;
                            d.Input[0] = month.ToString("00") + "/" + nd.ToString("00");
                            break;
                        }
                    case 1:
                        {
                            int nq = qty >= 10 && qty % 10 != qty / 10 && qty % 10 != 0 ? (qty % 10) * 10 + qty / 10 : qty + (rng.Next(2) == 0 ? 1 : 10);
                            d.Input[1] = nq + "개";
                            break;
                        }
                    case 2: d.Input[2] = SwapDigits(amount).ToString("#,0") + "원"; break;
                    case 3: d.Input[3] = item[1]; break;
                }
            }
            return d;
        }

        int SwapDigits(int amount)
        {
            var s = amount.ToString().ToCharArray();
            for (int tries = 0; tries < 10; tries++)
            {
                int i = rng.Next(0, Mathf.Max(1, s.Length - 3));
                if (s[i] != s[i + 1]) { var t = s[i]; s[i] = s[i + 1]; s[i + 1] = t; return int.Parse(new string(s)); }
            }
            int digit = s.Length - 3;
            s[digit] = s[digit] == '9' ? '1' : (char)(s[digit] + 1);
            return int.Parse(new string(s));
        }

        void Update()
        {
            if (phase != Phase.Playing || GameRoot.I == null || GameRoot.I.HasModal) return;
            Tick(Mathf.Min(Time.unscaledDeltaTime, 0.1f));
        }

        public void Tick(float dt)
        {
            if (phase != Phase.Playing) return;
            elapsed += dt;
            if (feedback)
            {
                feedbackT -= dt;
                if (feedbackT <= 0) NextDoc();
            }
            if (phase == Phase.Playing && elapsed >= C.durationSeconds) Finish(true);
        }

        public void Mark(int i)
        {
            if (phase != Phase.Playing || feedback || i < 0 || i > 3) return;
            marks[i] = !marks[i];
        }

        /// <summary>제출: 표시한 칸이 오류 칸과 정확히 같으면 맞음. clean = 「이상 없음」(표시를 모두 지우고 제출).</summary>
        public void Submit(bool clean)
        {
            if (phase != Phase.Playing || feedback || Cur == null) return;
            if (clean) for (int i = 0; i < 4; i++) marks[i] = false;
            bool right = true;
            for (int i = 0; i < 4; i++) if (marks[i] != Cur.Wrong[i]) right = false;
            judged++;
            SoundManager.Play(right ? "job_office_submit" : "job_wrong");
            if (right) { correct++; hint = "정확해요! +" + Fmt.Won(C.docBonus); }
            else
            {
                wrongDocs++;
                bool cleanDoc = true; for (int i = 0; i < 4; i++) if (Cur.Wrong[i]) cleanDoc = false;
                hint = cleanDoc ? "이 문서는 이상 없었어요. 빨강은 원본과 같은 칸이에요." : "아쉬워요. 초록은 찾은 칸, 주황은 놓친 칸, 빨강은 원본과 같은 칸이에요.";
            }
            lastRight = right;
            feedback = true;
            feedbackT = Mathf.Max(0.3f, C.feedbackSeconds) + (right ? 0 : 0.6f);
        }

        void NextDoc()
        {
            feedback = false;
            index++;
            for (int i = 0; i < 4; i++) marks[i] = false;
            if (index >= docs.Count) Finish(true);
        }

        void Finish(bool finished)
        {
            if (phase != Phase.Playing) return;
            phase = Phase.Result;
            quitting = !finished;
            var cfg = C;
            resultBase = finished ? cfg.basePay : 0;
            resultBonus = finished ? Bonus : 0;
            resultGarnish = Game.I.CompleteJob(resultBase + resultBonus, "office", finished, resultBonus, cfg.bonusCap, wrongDocs > 0 ? "wrong" : null);
        }

        // ───────────────────────── UISource ─────────────────────────

        public override string Text(string key, Ctx c)
        {
            var cfg = C;
            if (key.StartsWith("o_label:")) { int i = Idx(key); return i >= 0 ? Labels[i] : ""; }
            if (key.StartsWith("o_orig:")) { int i = Idx(key); return Cur != null && i >= 0 ? Cur.Orig[i] : ""; }
            if (key.StartsWith("o_in:")) { int i = Idx(key); return Cur != null && i >= 0 ? Cur.Input[i] + (marks[i] && !feedback ? "   (다름)" : "") : ""; }
            switch (key)
            {
                case "o_title": return cfg.name;
                case "o_howto": return cfg.howto;
                case "o_info": return "제한 " + cfg.durationSeconds.ToString("0") + "초 · 기본급 " + Fmt.Won(cfg.basePay) + " · 정확한 문서당 +" + Fmt.Won(cfg.docBonus) + " (보너스 최대 " + Fmt.Won(cfg.bonusCap) + ") · 컨디션 −" + cfg.conditionCost.ToString("0") + "\n짧고 피로가 적은 대신 기본급이 작아요.";
                case "o_time": return "남은 시간 " + Mathf.CeilToInt(Mathf.Max(0, cfg.durationSeconds - elapsed)) + "초";
                case "o_stats": return "정확 " + correct + " · 틀림 " + wrongDocs + " · 보너스 " + Fmt.Won(Bonus);
                case "o_doc": return "문서 " + Mathf.Min(index + 1, docs.Count) + " / " + docs.Count;
                case "o_hint":
                    if (feedback && !string.IsNullOrEmpty(hint)) return hint;
                    return "오른쪽 입력본에서 원본과 다른 칸을 누르세요. 모두 같으면 「이상 없음」.";
                case "r_docs": return "정확히 판정한 문서 " + correct + "건 · 틀린 문서 " + wrongDocs + "건 · 확인 " + judged + "건";
                case "r_base": return Fmt.Won(resultBase);
                case "r_bonus": return Fmt.Won(resultBonus);
                case "r_total": return Fmt.Won(resultBase + resultBonus - resultGarnish) + (resultGarnish > 0 ? " (연체 상환 " + Fmt.Won(resultGarnish) + ")" : "");
                case "r_note": return quitting ? "중간에 그만둬서 오늘 알바 수입은 없어요." : "수고했어요. 눈은 조금 피곤하지만 몸은 가벼워요.";
            }
            return null;
        }

        static int Idx(string key) { int i; return int.TryParse(key.Substring(key.IndexOf(':') + 1), out i) && i >= 0 && i < 4 ? i : -1; }

        public override float Value(string key, Ctx c)
        {
            if (key == "o_time_frac") return Mathf.Clamp01(1f - elapsed / Mathf.Max(1f, C.durationSeconds));
            return 0;
        }

        public override string ColorKey(string key, Ctx c)
        {
            if (key == "o_time_color") return Value("o_time_frac", c) > 0.2f ? "accent" : "warning";
            if (key.StartsWith("o_row_color:"))
            {
                int i = Idx(key);
                if (i < 0 || Cur == null) return "#FFFFFF";
                if (feedback)
                {
                    if (Cur.Wrong[i] && marks[i]) return "#CFF1DA";
                    if (Cur.Wrong[i]) return "#FFE0B8";
                    if (marks[i]) return "#FFD3D3";
                    return "#FFFFFF";
                }
                return marks[i] ? "#FFE3EA" : "#FFFFFF";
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
                case "can_submit": return phase == Phase.Playing && !feedback;
                case "r_has_garnish": return resultGarnish > 0;
            }
            return false;
        }

        public override void Act(string action, Ctx c)
        {
            switch (action)
            {
                case "start": if (phase == Phase.Intro) { ResetRun(); phase = Phase.Playing; Game.I.MarkJobStart(); } break;
                case "back": if (phase == Phase.Intro) GameRoot.I.Go(ScreenId.Home); break;
                case "done": GameRoot.I.AfterJob(); break;
                case "mark0": Mark(0); break;
                case "mark1": Mark(1); break;
                case "mark2": Mark(2); break;
                case "mark3": Mark(3); break;
                case "submit": Submit(false); break;
                case "clean": Submit(true); break;
                case "quit":
                    if (phase != Phase.Playing) break;
                    GameRoot.I.Confirm("근무 그만두기", "지금 그만두면 오늘 알바 수입은 0원이고, 오늘 근무 기회도 끝나요. 그만둘까요?", "그만두기", () => Finish(false));
                    break;
            }
        }

        // 테스트용
        public bool[] CurrentWrong { get { return Cur != null ? (bool[])Cur.Wrong.Clone() : null; } }
        public int DocsCorrect { get { return correct; } }
        public bool InFeedback { get { return feedback; } }
    }
}
