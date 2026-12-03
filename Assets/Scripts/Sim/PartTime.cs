using System;
using System.Collections.Generic;

namespace StockGame
{
    /// <summary>
    /// 아침 알바 종류 (하루 플레이 상세 설계 3장). 편의점(1일차) · 배달(3일차, 알바 1회 완료) · 과외(5일차, 알바 3회 완료).
    /// 해금은 회차 안에서 영구. 아침에는 하나만 고르고, 끝까지 근무하면 기본급 보장, 중도 포기는 수입 0·기회 소진.
    /// </summary>
    public partial class Game
    {
        public static readonly string[] JobKinds = { "store", "delivery", "tutor" };

        string JobPrefix(string kind) { return kind == "store" ? "job." : "job." + kind + "."; }

        public string JobName(string kind)
        {
            if (kind == "store") return "편의점";
            return Cfg.S("job", kind + ".name", kind == "delivery" ? "배달" : "과외");
        }

        public long JobBasePay(string kind) { return kind == "store" ? Cfg.L("job", "base_pay", 60000) : Cfg.L("job", kind + ".base_pay", 50000); }

        public long JobBonusCap(string kind) { return kind == "store" ? Cfg.L("job", "bonus_cap", 30000) : Cfg.L("job", kind + ".bonus_cap", 50000); }

        public double JobConditionCost(string kind) { return kind == "store" ? Cfg.D("job", "condition_cost", 10) : Cfg.D("job", kind + ".condition_cost", 10); }

        public float JobDuration(string kind) { return kind == "store" ? Cfg.F("job", "duration_seconds", 75) : Cfg.F("job", kind + ".duration_seconds", 75); }

        /// <summary>지금까지 끝까지 마친 알바 횟수 (종류 무관).</summary>
        public int JobsCompletedTotal()
        {
            int n = 0;
            if (S == null) return 0;
            foreach (var kv in S.JobCounts) n += kv.Value;
            return n;
        }

        public bool JobUnlocked(string kind)
        {
            if (S == null) return false;
            if (kind == "store") return true;
            if (S.UnlockedJobs.Contains(kind)) return true;
            int day = Cfg.I("job", kind + ".unlock_day", 99);
            int done = Cfg.I("job", kind + ".unlock_jobs_done", 99);
            if (S.Day >= day && JobsCompletedTotal() >= done)
            {
                S.UnlockedJobs.Add(kind);
                return true;
            }
            return false;
        }

        public string JobLockHint(string kind)
        {
            int day = Cfg.I("job", kind + ".unlock_day", 99);
            int done = Cfg.I("job", kind + ".unlock_jobs_done", 99);
            var parts = new List<string>();
            if (S.Day < day) parts.Add(day + "일차부터");
            if (JobsCompletedTotal() < done) parts.Add("알바 " + done + "회 완료 필요 (지금 " + JobsCompletedTotal() + "회)");
            return "잠김 · " + string.Join(" · ", parts.ToArray());
        }

        /// <summary>
        /// 알바 종료. finished = 제한 시간까지 근무(기본급 보장). 중도 포기면 수입 0이고 완료 횟수에 넣지 않는다.
        /// 반환: 연체 상환으로 떼인 금액.
        /// </summary>
        public long CompleteJob(long pay, string kind, bool finished)
        {
            if (S.Today.JobDone || S.Phase != "morning") return 0;
            long garnish = pay > 0 ? GarnishJobPay(pay) : 0;
            S.Cash += pay - garnish;
            S.Today.JobDone = true;
            S.Today.JobKind = kind;
            S.Today.JobQuit = !finished;
            S.Today.JobPay = pay;
            S.Today.JobGarnish = garnish;
            S.Today.MorningChoice = kind;
            if (finished)
            {
                int c;
                S.JobCounts.TryGetValue(kind, out c);
                S.JobCounts[kind] = c + 1;
            }
            S.Condition = Math.Max(0, S.Condition - JobConditionCost(kind));
            StartEvening();
            return garnish;
        }

        /// <summary>이전 저장: 지난 날의 알바 기록으로 완료 횟수를 채운다.</summary>
        void MigrateJobCounts()
        {
            if (S.JobCounts.Count > 0) return;
            int n = 0;
            foreach (var d in S.History) if (d.JobDone) n++;
            if (S.Today.JobDone) n++;
            if (n > 0) S.JobCounts["store"] = n;
        }
    }
}
