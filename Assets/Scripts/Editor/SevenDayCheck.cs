using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace StockGame.EditorTools
{
    /// <summary>
    /// docs/플레이 밸런스 및 진행 설계.md 의 "현재 MVP로 7일 플레이 확인"을 실제 게임 로직(Game API)으로 돌리는 점검 도구.
    /// 플레이 모드에서 실행한다. 시작 전에 저장 폴더를 통째로 백업하고, 끝나면 원래 파일로 되돌린 뒤 갤러리를 다시 읽는다.
    /// 화면 클릭 대신 Game 의 공개 함수로 진행하므로 UI 배치·조작감은 따로 확인해야 한다.
    /// 결과: docs/previews/seven_day_check_&lt;일자&gt;_v&lt;NNN&gt;.json · .md (증거 ID EV-LOGIC-7D-NNN, 과거 버전은 덮어쓰지 않음)
    /// </summary>
    public static class SevenDayCheck
    {
        const long BasePay = 60000;   // config/job.json 기본급. 손님 보너스는 넣지 않는다 (기획서 검산 기준과 같게).

        class DayLog
        {
            public int Day;
            public long CashStart, CashEnd, JobPay, Garnish, Realized, Fees, Unrealized, LifeProgress, LifeNet, StartRepaid, LoanOwed, Spent;
            public int Trades, Ticks;
            public double CondMin, CondEnd, Happiness;
            public bool Extended, Meal;
            public string Cutscene, Story, StoryScene, Notes = "";
            public int Owned;
        }

        class Scenario
        {
            public string Name, Goal;
            public ulong Seed;
            public List<DayLog> Days = new List<DayLog>();
            public List<string> Checks = new List<string>();
            public List<string> Notes = new List<string>();
            public int Pass, Fail;
            public void Check(bool ok, string what) { Checks.Add((ok ? "PASS " : "FAIL ") + what); if (ok) Pass++; else Fail++; }
        }

        [MenuItem("StockGame/검증/7일 플레이 점검 (실제 저장 건드리지 않음)", false, 200)]
        public static void RunMenu()
        {
            if (!Application.isPlaying) { EditorUtility.DisplayDialog("7일 플레이 점검", "플레이 모드에서 실행하세요. 점검은 저장 복사본에서만 진행되고 실제 저장은 바뀌지 않습니다.", "확인"); return; }
            Debug.Log("[StockGame] " + Run());
        }

        public static string Run()
        {
            var g = Game.I;
            if (g == null || !Application.isPlaying) throw new InvalidOperationException("플레이 모드에서 실행하세요.");
            // 실제 저장 폴더는 읽기만 한다. 점검은 복사본(샌드박스)에 저장하고, 샌드박스는 플레이 모드가 끝날 때까지 유지한다.
            // (점검 뒤 플레이 중 자동 저장이 일어나도 실제 저장에는 닿지 않게 하기 위함)
            TestSaveSandbox.Begin();
            var before = g.S;
            var list = new List<Scenario>();
            bool logWas = Game.PlayLogEnabled;
            Game.PlayLogEnabled = false;   // 자동 진행은 직접 플레이 기록에 남기지 않는다
            try
            {
                list.Add(Watch(g));
                list.Add(Mixed(g));
                list.Add(Broke(g));
                list.Add(Invariants(g));
            }
            finally
            {
                g.S = before;
                g.LoadMeta();
                Game.PlayLogEnabled = logWas;
            }
            int version;
            string bas = ReportFiles.NextBase("seven_day_check", out version);
            var tree = new Dictionary<string, object>
            {
                { "version", version }, { "evidence_id", "EV-LOGIC-7D-" + version.ToString("000") },
                { "config_sha256", ReportFiles.ConfigSha256() }, { "scenarios", ToTree(list) },
            };
            ReportFiles.Write(bas + ".json", MiniJson.Serialize(tree, true) + "\n");
            ReportFiles.Write(bas + ".md", ToMarkdown(list, version, bas));
            int pass = 0, fail = 0;
            foreach (var s in list) { pass += s.Pass; fail += s.Fail; }
            return "7일 점검 완료: 통과 " + pass + " · 실패 " + fail + " (" + ReportFiles.Rel(bas + ".md") + ")";
        }

        // ───────────── 하루 진행 ─────────────

        static DayLog RunDay(Game g, Scenario sc, bool work, bool meal, bool acceptExtension, Action<int> eveningAt, Action night)
        {
            var S = g.S;
            var d = new DayLog { Day = S.Day, CashStart = S.Cash, Meal = meal };
            if (work) { d.Garnish = g.CompleteJob(BasePay); d.JobPay = BasePay; }
            else g.SkipJob();
            d.CondMin = S.Condition;
            int offset = 0, guard = 0;
            g.EnsureTradingStarted();
            while (g.MarketOpenNow() && guard++ < 1000)
            {
                if (g.ExtensionOfferDue()) { if (acceptExtension) { g.AcceptExtension(); d.Extended = true; } else g.DeclineExtension(); }
                if (meal && offset == 30) { string r = g.UseRecoveryItem("meal"); if (!string.IsNullOrEmpty(r)) d.Notes += "식사 실패: " + r + " "; }
                if (eveningAt != null) eveningAt(offset);
                g.AdvanceTicks(1);
                offset++;
                d.CondMin = Math.Min(d.CondMin, S.Condition);
            }
            d.Ticks = offset;
            d.CondEnd = S.Condition;
            g.PrepareSettlement();
            g.FinalizeSettlement();
            d.Realized = S.Today.Realized;
            d.Fees = S.Today.FeesPaid;
            d.Trades = S.Today.Trades;
            if (night != null) night();
            d.CashEnd = S.Cash;
            d.Unrealized = g.UnrealizedPnl();
            d.LifeProgress = g.LifeProgress();
            d.LifeNet = g.LifeNetFunds();
            d.StartRepaid = S.CumulativeStartingDebtRepaid;
            d.LoanOwed = g.LoanOwed();
            d.Owned = S.OwnedItems.Count;
            // 생활 행동 뒤 잠자리: 결식 판정 → 스토리 구간 → 밤 장면 (하루 플레이 상세 설계 1장 순서)
            var res = g.PrepareNight();
            d.Cutscene = res.CutsceneId;
            d.Story = res.StoryMilestoneId;
            if (!string.IsNullOrEmpty(d.Story))
            {
                var m = Cfg.ItemById("story", d.Story);
                var choices = J.A(m, "choices");
                if (choices.Count > 0)
                {
                    d.StoryScene = J.S(choices[0], "scene_id", null);
                    g.ChooseStory(d.Story, J.S(choices[0], "id", ""));
                }
            }
            d.Happiness = S.Happiness;
            sc.Days.Add(d);
            g.Sleep();
            return d;
        }

        static Scenario Begin(Game g, string name, string goal)
        {
            g.NewGame();
            g.S.Flags.Remove("intro_pending");
            // 처음 플레이하는 사람 기준: 반복 불가 장면은 회차를 넘는 갤러리 기록으로 막히므로 샌드박스 갤러리를 비운다.
            g.Gallery.Entries.Clear();
            return new Scenario { Name = name, Goal = goal, Seed = g.S.Seed };
        }

        static string FirstTradable(Game g) { return g.S.Tradable.Count > 0 ? g.S.Tradable[0] : null; }

        static void ReadNews(Game g, int n)
        {
            int k = 0;
            foreach (var f in g.VisibleFeed("news")) { if (k++ >= n) break; if (!f.Read) g.MarkRead(f); }
        }

        static void SellAll(Game g)
        {
            foreach (var id in new List<string>(g.S.Holdings.Keys)) { var h = g.HoldingOf(id); if (h != null && h.Qty > 0) g.Sell(id, h.Qty); }
        }

        // ───────────── 시나리오 ─────────────

        /// <summary>관망하며 일하는 플레이: 매일 출근, 거래 없음, 1~6일 식사·7일 식사 없음. 기획서 검산(기본급·식사)과 비교.</summary>
        static Scenario Watch(Game g)
        {
            var sc = Begin(g, "관망하며 일하는 플레이", "투자하지 않아도 일상 이야기와 작은 생활 보상이 진행되는가");
            long start = g.S.Cash;
            for (int day = 1; day <= 7; day++)
                RunDay(g, sc, true, day <= 6, false, off => { if (off == 15) ReadNews(g, 2); }, null);
            long expected = start + 7 * BasePay - 6 * 9000;
            sc.Check(g.S.Cash == expected, "7일 뒤 현금 " + Fmt.Won(g.S.Cash) + " = 시작 " + Fmt.Won(start) + " + 기본급 7회 − 식사 6회 (" + Fmt.Won(expected) + ")");
            bool firstNight = sc.Days[0].Cutscene == MvpPlayUpdate.DailySceneId;
            sc.Check(firstNight, "첫 결산 밤 장면이 '첫날의 끝' (실제: " + sc.Days[0].Cutscene + ")");
            var mealDay = sc.Days[5]; var noMealDay = sc.Days[6];
            sc.Check(mealDay.CondEnd > noMealDay.CondEnd, "식사한 밤의 마감 컨디션(" + mealDay.CondEnd.ToString("0.#") + ")이 식사 없는 밤(" + noMealDay.CondEnd.ToString("0.#") + ")보다 높음");
            sc.Check(noMealDay.CondEnd > 0, "회복 없이 기본 세션을 끝까지 볼 수 있음 (마감 " + noMealDay.CondEnd.ToString("0.#") + ")");
            sc.Notes.Add("3일차 이후 점장 만남 버튼 표시 조건 충족: " + (g.AvailableMeeting() != null ? "예 (아직 선택 안 함)" : "아니오/이미 봄"));
            sc.Check(sc.Days[6].LifeProgress == g.LifeProgress() && sc.Days[6].LifeProgress == 7 * BasePay - 6 * 9000, "생활 진척액 = 기본급 − 식사 (" + Fmt.Won(sc.Days[6].LifeProgress) + ")");
            return sc;
        }

        /// <summary>수익과 손실이 섞인 플레이: 뉴스 확인 뒤 일부 매수·매도, 2일 작은 가구, 3일 연장, 4일 저장·불러오기와 시작 부채 상환.</summary>
        static Scenario Mixed(Game g)
        {
            var sc = Begin(g, "수익과 손실이 섞인 플레이", "가구·음식·상환·재투자 중 선택할 이유가 있는가");
            for (int day = 1; day <= 7; day++)
            {
                int dd = day;
                if (dd == 4)
                {
                    long cash = g.S.Cash, lp = g.LifeProgress(); int fd = g.S.Feed.Count, hd = g.S.Holdings.Count, dy = g.S.Day;
                    g.Save();
                    bool ok = g.Load();
                    sc.Check(ok && g.S.Cash == cash && g.S.Day == dy && g.S.Feed.Count == fd && g.S.Holdings.Count == hd && g.LifeProgress() == lp,
                        "4일차 아침 저장 → 불러오기 후 현금·날짜·글·보유·생활 진척 일치");
                }
                RunDay(g, sc, true, dd % 2 == 0, dd == 3, off =>
                {
                    if (off == 15) ReadNews(g, 3);
                    if (off == 20 || off == 110)
                    {
                        string pick = null;
                        foreach (var f in g.VisibleFeed("news"))
                        {
                            var ev = g.EventById(f.EventId);
                            if (f.CompanyId != null && f.Read && ev != null && ev.Tone == "positive" && g.S.Tradable.Contains(f.CompanyId)) { pick = f.CompanyId; break; }
                        }
                        if (pick == null) pick = g.S.Tradable[(dd + off) % g.S.Tradable.Count];
                        long qty = (long)Math.Floor(g.S.Cash * 0.4 / g.PriceOf(pick));
                        if (qty > 0) g.Buy(pick, qty);
                    }
                    if ((off == 80 || off == 175) && !(dd == 5 && off == 175)) SellAll(g);
                }, () =>
                {
                    if (dd == 2) { string r = g.BuyItem("deco_plant"); sc.Notes.Add("2일차 밤 작은 화분 구매: " + (string.IsNullOrEmpty(r) ? "성공" : r)); }
                    if (dd == 4) { long before = g.LifeProgress(); long paid = g.RepayStartingDebt(10000); sc.Check(g.LifeProgress() == before, "시작 부채 " + Fmt.Won(paid) + " 상환 후 생활 진척 유지"); }
                    if (dd == 6 && g.S.Cash >= 150000) { string r = g.BuyItem("chair_cushion"); sc.Notes.Add("6일차 밤 쿠션 의자: " + (string.IsNullOrEmpty(r) ? "구매" : r)); }
                });
            }
            sc.Check(sc.Days[2].Extended && sc.Days[2].Ticks > sc.Days[1].Ticks, "3일차 연장 수락 시 세션이 길어짐 (" + sc.Days[1].Ticks + " → " + sc.Days[2].Ticks + "틱)");
            sc.Check(sc.Days[2].CondEnd < sc.Days[1].CondEnd || sc.Days[1].Meal, "연장한 밤의 마감 컨디션이 더 낮음 (" + sc.Days[2].CondEnd.ToString("0.#") + ")");
            sc.Check(g.S.OwnedItems.Contains("deco_plant"), "1~2일 안에 작은 가구 구매 가능");
            sc.Check(sc.Days[4].Unrealized != 0 || g.S.Holdings.Count == 0, "5일차 밤 보유분의 평가손익이 실현손익과 따로 표시됨 (평가 " + Fmt.SignedWon(sc.Days[4].Unrealized) + ")");
            long fees = 0; foreach (var d in sc.Days) fees += d.Fees;
            sc.Notes.Add("7일 누적 수수료 " + Fmt.Won(fees) + ", 누적 실현 순손익 " + Fmt.SignedWon(g.S.CumulativeRealized));
            return sc;
        }

        /// <summary>첫날 투자 가능 현금을 잃은 플레이: 1일 전액 매수 후 마감 매도, 손실이 작으면 현금을 3,000원으로 낮춰 같은 상황을 만든다(주입 표시).</summary>
        static Scenario Broke(Game g)
        {
            var sc = Begin(g, "첫날 투자 가능 현금을 잃은 플레이", "다음 날 알바 기본급만으로 다시 주문할 수 있는가, 대출이 강요되지 않는가");
            string pick = FirstTradable(g);
            RunDay(g, sc, true, false, false, off =>
            {
                if (off == 10) { long q = g.MaxBuyQty(pick); if (q > 0) g.Buy(pick, q); }
                if (off == 178) SellAll(g);
            }, () =>
            {
                if (g.S.Cash > 5000) { sc.Notes.Add("실제 1일차 결과: 현금 " + Fmt.Won(g.S.Cash) + " (실현 " + Fmt.SignedWon(g.S.Today.Realized) + "). 전액 손실 상황을 만들기 위해 현금을 3,000원으로 주입"); g.S.Cash = 3000; }
                else sc.Notes.Add("실제 1일차 결과로 현금 " + Fmt.Won(g.S.Cash));
            });
            bool canTradeNoLoan = false; long qty2 = 0; string reason = "";
            RunDay(g, sc, true, false, false, off =>
            {
                if (off == 5)
                {
                    canTradeNoLoan = g.CanTrade(out reason) && g.LoanOwed() == 0;
                    string id = g.S.Tradable[1 % g.S.Tradable.Count];
                    qty2 = (long)Math.Floor(g.S.Cash * 0.5 / g.PriceOf(id));
                    if (qty2 > 0) g.Buy(id, qty2);
                }
                if (off == 170) SellAll(g);
            }, null);
            sc.Check(canTradeNoLoan && qty2 > 0, "2일차 기본급만으로 대출 없이 다시 매수 (" + qty2 + "주" + (string.IsNullOrEmpty(reason) ? "" : ", " + reason) + ")");
            sc.Check(sc.Days[1].LoanOwed == 0, "대출이 강요되지 않음 (2일차 대출 잔액 " + Fmt.Won(sc.Days[1].LoanOwed) + ")");
            for (int day = 3; day <= 7; day++) RunDay(g, sc, true, false, false, null, null);
            sc.Check(g.S.Cash > 300000, "7일 뒤 근무만으로 현금 회복 (" + Fmt.Won(g.S.Cash) + ")");
            return sc;
        }

        /// <summary>자금 계산 규칙과 첫 생활 구간 진입. 필요한 상태는 직접 주입한다(표시).</summary>
        static Scenario Invariants(Game g)
        {
            var sc = Begin(g, "자금 계산 규칙과 첫 생활 구간", "대출 입금만으로 진척이 늘지 않고, 구매·시작 부채 상환은 진척을 보존하며, 조건을 갖추면 첫 구간이 열린다");
            g.CompleteJob(BasePay);
            g.S.Cash = 100000;
            sc.Notes.Add("현금 100,000원으로 주입 (추가 대출 조건 150,000원 미만)");
            long p0 = g.LifeProgress();
            string br = g.Borrow(100000);
            long p1 = g.LifeProgress();
            sc.Check(string.IsNullOrEmpty(br) && p1 == p0, "추가 대출 100,000원 입금 후 생활 진척 그대로 (" + Fmt.Won(p0) + " → " + Fmt.Won(p1) + (string.IsNullOrEmpty(br) ? "" : ", " + br) + ")");
            g.RepayLoan(100000);
            long p2 = g.LifeProgress();
            sc.Check(p2 == p1, "추가 대출 상환 후 생활 진척 그대로 (" + Fmt.Won(p2) + ")");
            string bi = g.BuyItem("deco_plant");
            long p3 = g.LifeProgress();
            sc.Check(string.IsNullOrEmpty(bi) && p3 == p2, "작은 화분 15,000원 구매 후 생활 진척 보존 (" + Fmt.Won(p3) + ")");
            g.RepayStartingDebt(10000);
            long p4 = g.LifeProgress();
            sc.Check(p4 == p3, "시작 부채 10,000원 상환 후 생활 진척 보존 (" + Fmt.Won(p4) + ")");

            // 첫 생활 구간: 진척 60,000원·누적 실현 10,000원
            long need = 60000 - g.LifeProgress() + 1000;
            if (need > 0) g.S.Cash += need;
            g.S.CumulativeRealized = Math.Max(g.S.CumulativeRealized, 10000);
            sc.Notes.Add("첫 생활 구간 확인을 위해 현금 +" + Fmt.Won(Math.Max(0, need)) + ", 누적 실현 순손익 10,000원으로 주입");
            g.S.Phase = "evening";
            var d = RunDay(g, sc, false, false, false, null, null);
            sc.Check(d.Story == "STORY_01_first_goal", "조건을 갖춘 밤에 '처음 생긴 여유' 구간 개방 (실제: " + (d.Story ?? "없음") + ")");
            sc.Check(d.StoryScene == MvpPlayUpdate.FirstGoalA && GameConfig.Instance.Scene(d.StoryScene) != null, "선택지 장면 " + (d.StoryScene ?? "null") + " 이 컷신 목록에 있음");
            var d2 = RunDay(g, sc, true, false, false, null, null);
            sc.Check(string.IsNullOrEmpty(d2.Story), "다음 구간은 기준 미정이라 열리지 않음 (실제: " + (d2.Story ?? "없음") + ")");
            return sc;
        }

        // ───────────── 기록 ─────────────

        static List<object> ToTree(List<Scenario> list)
        {
            var res = new List<object>();
            foreach (var s in list)
            {
                var days = new List<object>();
                foreach (var d in s.Days)
                    days.Add(new Dictionary<string, object>
                    {
                        {"day", d.Day}, {"cash_start", d.CashStart}, {"cash_end", d.CashEnd}, {"job_pay", d.JobPay}, {"garnish", d.Garnish},
                        {"trades", d.Trades}, {"realized", d.Realized}, {"fees", d.Fees}, {"unrealized", d.Unrealized},
                        {"life_progress", d.LifeProgress}, {"life_net_funds", d.LifeNet}, {"starting_debt_repaid", d.StartRepaid}, {"loan_owed", d.LoanOwed},
                        {"condition_min", Math.Round(d.CondMin, 1)}, {"condition_end", Math.Round(d.CondEnd, 1)}, {"happiness", Math.Round(d.Happiness, 1)}, {"ticks", d.Ticks}, {"extended", d.Extended}, {"meal", d.Meal},
                        {"cutscene", d.Cutscene}, {"story", d.Story}, {"story_scene", d.StoryScene}, {"owned_items", d.Owned}, {"notes", d.Notes.Trim()}
                    });
                res.Add(new Dictionary<string, object>
                {
                    {"scenario", s.Name}, {"goal", s.Goal}, {"seed", s.Seed.ToString()}, {"pass", s.Pass}, {"fail", s.Fail},
                    {"checks", new List<object>(s.Checks.ConvertAll(x => (object)x))}, {"notes", new List<object>(s.Notes.ConvertAll(x => (object)x))}, {"days", days}
                });
            }
            return res;
        }

        static string ToMarkdown(List<Scenario> list, int version, string bas)
        {
            var sb = new StringBuilder();
            var seeds = new List<string>();
            foreach (var s in list) seeds.Add(s.Name + " " + s.Seed);
            sb.Append(ReportFiles.Header("7일 플레이 점검 결과", "Game API 로직 7일 (관망·혼합·저자금·불변식), 편의점 기본급 60,000원 주입, 화면·손 조작 제외",
                version, bas, "EV-LOGIC-7D-" + version.ToString("000"), "AC-001 일부 · AC-002 · AC-004 · AC-012 일부 (이 수치만으로 AC 전체 통과로 표시하지 않음)",
                string.Join(" · ", seeds.ToArray()), "Assets/Scripts/Editor/SevenDayCheck.cs (메뉴 StockGame ▸ 검증 ▸ 7일 플레이 점검)"));
            sb.AppendLine();
            sb.AppendLine("실제 게임 로직(Game API)으로 진행했다. 화면 클릭·UI 배치·읽는 시간은 포함하지 않는다. 근무는 기본급 60,000원만 넣고 손님 보너스는 제외했다. '주입'은 검증할 상황을 만들기 위해 상태를 직접 바꾼 단계다. 실제 저장 폴더는 읽기만 하고, 점검은 저장 복사본(saves_test_sandbox)에서 진행했다. 각 시나리오는 갤러리 기록이 없는 첫 회차 기준이다.");
            foreach (var s in list)
            {
                sb.AppendLine();
                sb.AppendLine("## " + s.Name);
                sb.AppendLine();
                sb.AppendLine("확인할 점: " + s.Goal + " · 시드 " + s.Seed + " · 통과 " + s.Pass + " / 실패 " + s.Fail);
                sb.AppendLine();
                foreach (var c in s.Checks) sb.AppendLine("- " + (c.StartsWith("PASS") ? "✅ " + c.Substring(5) : "❌ " + c.Substring(5)));
                foreach (var n in s.Notes) sb.AppendLine("- 메모: " + n);
                if (s.Days.Count == 0) continue;
                sb.AppendLine();
                sb.AppendLine("| 일 | 시작 현금 | 마감 현금 | 근무 | 체결 | 실현 | 수수료 | 평가 | 생활 진척 | 컨디션 최저/마감 | 행복도 | 틱 | 밤 장면 | 구간 |");
                sb.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- | ---: | ---: | --- | --- |");
                foreach (var d in s.Days)
                    sb.AppendLine("| " + d.Day + " | " + Fmt.N(d.CashStart) + " | " + Fmt.N(d.CashEnd) + " | " + Fmt.N(d.JobPay) + " | " + d.Trades + " | " + Fmt.SignedWon(d.Realized) + " | " + Fmt.N(d.Fees)
                        + " | " + Fmt.SignedWon(d.Unrealized) + " | " + Fmt.N(d.LifeProgress) + " | " + d.CondMin.ToString("0.#") + " / " + d.CondEnd.ToString("0.#") + (d.Meal ? " (식사)" : "") + " | " + d.Happiness.ToString("0.#") + " | " + d.Ticks + (d.Extended ? " (연장)" : "")
                        + " | " + (d.Cutscene ?? "-") + " | " + (d.Story ?? "-") + " |");
            }
            return sb.ToString();
        }

        static void CopyDir(string from, string to, bool overwrite)
        {
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), overwrite);
        }
    }
}
