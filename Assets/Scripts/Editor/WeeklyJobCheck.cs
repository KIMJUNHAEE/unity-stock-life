using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace StockGame.EditorTools
{
    /// <summary>
    /// 알바 7종 주간 구인표 점검 (알바 7종 및 주간 선택 설계 5장). 실제 저장은 건드리지 않는다(테스트 샌드박스).
    /// ① 시드 300개 × 4주 구인표 규칙, ② 계획·잠금·기존 주 보존, ③ 실제 구인표를 따라 14일 진행(저소모만/고소모만) 급여·컨디션 기록.
    /// 결과: docs/previews/weekly_job_check_&lt;일자&gt;_v&lt;NNN&gt;.md (증거 ID EV-SCHEDULE-7-NNN, 과거 버전은 덮어쓰지 않음)
    /// </summary>
    public static class WeeklyJobCheck
    {
        [MenuItem("StockGame/검증/알바 7종 주간 구인표 점검 (실제 저장 건드리지 않음)", false, 201)]
        public static void RunMenu() { Debug.Log(Run()); }

        public static string Run()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("플레이 모드에서 실행하세요.");
            TestSaveSandbox.Begin();
            var g = Game.I;
            bool logWas = Game.PlayLogEnabled;
            Game.PlayLogEnabled = false;   // 자동 진행은 직접 플레이 기록에 남기지 않는다
            try { return RunInner(g); }
            finally { Game.PlayLogEnabled = logWas; }
        }

        static string RunInner(Game g)
        {
            int version;
            string bas = ReportFiles.NextBase("weekly_job_check", out version);
            var md = new StringBuilder();
            md.Append(ReportFiles.Header("알바 7종 주간 구인표 점검", "구인표 생성 규칙(시드 300개 × 4주)·미리 고르기·잠금·기존 주 보존·구인표대로 14일 진행(투자 없음, 보너스 60% 가정)",
                version, bas, "EV-SCHEDULE-7-" + version.ToString("000"), "AC-008 · AC-009 · AC-010 일부 (실제 성과 분포·손 조작은 미포함)",
                "구인표 생성 시드 (1~300) × 104729 · 잠금·보존과 14일 진행 시드 7919", "Assets/Scripts/Editor/WeeklyJobCheck.cs (메뉴 StockGame ▸ 검증 ▸ 알바 7종 주간 구인표 점검)"));
            md.AppendLine();
            md.AppendLine("`StockGame ▸ 검증 ▸ 알바 7종 주간 구인표 점검`으로 만든 기록이다. 테스트 샌드박스에서 실행해 실제 저장은 바꾸지 않는다. 실제 손 조작 플레이를 대신하지 않는다.");
            md.AppendLine();
            int pass = 0, fail = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                if (ok) pass++; else fail++;
                md.AppendLine("| " + name + " | " + (ok ? "통과" : "**실패**") + " | " + detail + " |");
            };

            // ① 생성 규칙
            md.AppendLine("## 1. 구인표 생성 규칙 (시드 300개 × 4주)");
            md.AppendLine();
            md.AppendLine("| 항목 | 결과 | 내용 |");
            md.AppendLine("| --- | --- | --- |");
            g.NewGame();
            var S = g.S;
            int unlockBad = 0, day1Bad = 0, notPair = 0, groupBad = 0, overOffers = 0, samePairRun = 0, missing = 0;
            var offerCount = new Dictionary<string, int>();
            for (int seed = 1; seed <= 300; seed++)
            {
                S.Seed = (ulong)(seed * 104729);
                S.JobSchedule.Clear();
                for (int w = 0; w < 4; w++) g.EnsureScheduleWeek(w);
                string prevPair = null;
                for (int w = 0; w < 4; w++)
                {
                    var weekOffers = new Dictionary<string, int>();
                    for (int d = w * 7 + 1; d <= w * 7 + 7; d++)
                    {
                        var jobs = g.JobsOn(d);
                        foreach (var k in jobs)
                        {
                            if (d < Game.JobUnlockDay(k)) unlockBad++;
                            int c; weekOffers.TryGetValue(k, out c); weekOffers[k] = c + 1;
                            offerCount.TryGetValue(k, out c); offerCount[k] = c + 1;
                        }
                        if (d == 1) { if (jobs.Count != 1 || jobs[0] != "store") day1Bad++; prevPair = null; continue; }
                        if (jobs.Count != 2 || jobs[0] == jobs[1]) { notPair++; prevPair = null; continue; }
                        bool lowOk = g.IsLowCost(jobs[0]) || g.IsLowCost(jobs[1]);
                        bool highOk = g.IsHighCost(jobs[0]) || g.IsHighCost(jobs[1]);
                        if (!lowOk || !highOk) groupBad++;
                        string pair = jobs[0] + "|" + jobs[1];
                        if (pair == prevPair) samePairRun++;
                        prevPair = pair;
                    }
                    foreach (var kv in weekOffers) if (kv.Value > 3) overOffers++;
                    foreach (var k in Game.JobKinds)
                    {
                        if (w * 7 + 7 < Game.JobUnlockDay(k)) continue;
                        if (!weekOffers.ContainsKey(k)) missing++;
                    }
                }
            }
            check("해금 전 배정", unlockBad == 0, unlockBad + "건");
            check("1일차 편의점 하나", day1Bad == 0, day1Bad + "건");
            check("2일차 이후 서로 다른 두 후보", notPair == 0, notPair + "건");
            check("저소모(≤14) 1종 + 고소모(≥20) 1종", groupBad == 0, groupBad + "건");
            check("같은 알바 한 주 4칸 이상", overOffers == 0, overOffers + "건");
            check("같은 두 알바 조합이 연달아", samePairRun == 0, samePairRun + "건");
            check("그 주에 해금된 알바 빠짐", missing == 0, missing + "건");
            var dist = new List<string>();
            foreach (var k in Game.JobKinds) { int c; offerCount.TryGetValue(k, out c); dist.Add(g.JobName(k) + " " + c); }
            md.AppendLine();
            md.AppendLine("제안 횟수 (300회차 × 28일): " + string.Join(" · ", dist.ToArray()));
            md.AppendLine();

            // ② 계획·잠금·기존 주 보존
            md.AppendLine("## 2. 미리 고르기·잠금·기존 저장");
            md.AppendLine();
            md.AppendLine("| 항목 | 결과 | 내용 |");
            md.AppendLine("| --- | --- | --- |");
            g.NewGame();
            S = g.S; S.Seed = 7919; S.JobSchedule.Clear();
            var day3 = g.JobsOn(3);
            long cashBefore = S.Cash; double condBefore = S.Condition;
            g.PlanJob(3, day3[1]);
            check("미래 날짜 희망 선택", g.PlannedJob(3) == day3[1], "3일차 " + g.JobName(day3[1]));
            check("계획만으로 돈·컨디션 변화 없음", S.Cash == cashBefore && Math.Abs(S.Condition - condBefore) < 1e-6, "현금 " + S.Cash + " · 컨디션 " + S.Condition);
            g.PlanJob(3, day3[0]);
            check("계획 바꾸기", g.PlannedJob(3) == day3[0], "3일차 → " + g.JobName(day3[0]));
            check("1일차(한 칸)는 고를 것이 없음", !g.CanPlanDay(1), "CanPlanDay(1) = " + g.CanPlanDay(1));
            g.CompleteJob(60000, "store", true, 0, 30000, null);
            check("근무 시작·완료한 날은 잠김", !g.CanPlanDay(1), "완료 후 CanPlanDay(1) = " + g.CanPlanDay(1));
            // 예전 방식으로 만든 주 보존
            g.NewGame();
            S = g.S; S.Seed = 7919; S.JobSchedule.Clear();
            var oldWeek = g.GenerateScheduleWeek(0, S.Seed);
            S.JobSchedule.AddRange(oldWeek);
            string before = Labels(g, 1, 7);
            g.EnsureScheduleWeek(0);
            string after = Labels(g, 1, 7);
            g.EnsureScheduleWeek(1);
            bool nextPair = true;
            for (int d = 8; d <= 14; d++) if (g.JobsOn(d).Count != 2) nextPair = false;
            check("예전 방식 주는 그대로", before == after, before);
            check("다음 새 주부터 매일 두 후보", nextPair, Labels(g, 8, 14));

            // ③ 실제 구인표를 따라 14일
            md.AppendLine();
            md.AppendLine("## 3. 구인표대로 14일 진행 (투자 없이)");
            md.AppendLine();
            md.AppendLine("보너스는 상한의 60%를 받았다고 가정했다(기대값이 아님). 기본 장 마감 예상은 회복·연장 없이 계산한 값이다. 매일 저녁 9,000원 식사(따뜻한 식사) 비용은 따로 표시한다.");
            md.AppendLine();
            foreach (var plan in new[] { "low", "high" })
            {
                g.NewGame();
                S = g.S; S.Seed = 7919; S.JobSchedule.Clear();
                md.AppendLine("### " + (plan == "low" ? "적은 피로 쪽만 고름" : "높은 수입 쪽만 고름"));
                md.AppendLine();
                md.AppendLine("| 일차 | 후보 | 고른 알바 | 급여 | 퇴근 컨디션 | 기본 장 마감 예상 |");
                md.AppendLine("| ---: | --- | --- | ---: | ---: | ---: |");
                long total = 0, baseSum = 0;
                for (int i = 0; i < 14; i++)
                {
                    int day = S.Day;
                    var jobs = g.JobsOn(day);
                    string pick = jobs[0];
                    if (jobs.Count > 1) foreach (var k in jobs) if (plan == "low" ? g.IsLowCost(k) : g.IsHighCost(k)) pick = k;
                    long bonus = (long)(g.JobBonusCap(pick) * 0.6);
                    long pay = g.JobBasePay(pick) + bonus;
                    double start = S.Condition;
                    g.CompleteJob(pay, pick, true, bonus, g.JobBonusCap(pick), null);
                    total += S.Today.JobPay; baseSum += g.JobBasePay(pick);
                    md.AppendLine("| " + day + " | " + g.ScheduleLabel(day, true) + " | " + g.JobName(pick) + " | " + Fmt.Won(S.Today.JobPay) + " | " + S.Condition.ToString("0") + " | " + Math.Max(0, g.ExpectedCloseCondition(pick, start)).ToString("0") + " |");
                    g.FinalizeSettlement(); g.PrepareNight(); g.Sleep();
                }
                md.AppendLine();
                md.AppendLine("14일 급여 " + Fmt.Won(total) + " (기본급 합계 " + Fmt.Won(baseSum) + ", 식사비 14 × 9,000 = 126,000원 제외 전)");
                md.AppendLine();
            }

            md.Insert(0, "");
            string summary = "알바 7종 점검: 통과 " + pass + " · 실패 " + fail;
            md.AppendLine("**" + summary + "**");
            ReportFiles.Write(bas + ".md", md.ToString());
            return summary + " (" + ReportFiles.Rel(bas + ".md") + ")";
        }

        static string Labels(Game g, int from, int to)
        {
            var parts = new List<string>();
            for (int d = from; d <= to; d++) parts.Add(d + ":" + g.ScheduleLabel(d, true));
            return string.Join(" ", parts.ToArray());
        }
    }
}
