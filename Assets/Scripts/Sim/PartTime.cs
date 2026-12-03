using System;
using System.Collections.Generic;

namespace StockGame
{
    /// <summary>
    /// 아침 알바 종류 (하루 플레이 상세 설계 3장). 편의점(1일차) · 공사장 일용직(2일차) · 배달(3일차) · 과외(5일차).
    /// 아침 알바는 7일 단위로 미리 보이는 주간 근무표를 따른다. 그날 칸의 알바(주 2일은 둘 중 하나) 또는 휴식.
    /// 끝까지 근무하면 기본급 보장, 중도 포기는 수입 0·기회 소진.
    /// </summary>
    public partial class Game
    {
        public static readonly string[] JobKinds = { "store", "construction", "delivery", "tutor" };

        public string JobName(string kind)
        {
            if (kind == "store") return "편의점";
            string def = kind == "delivery" ? "배달" : kind == "tutor" ? "과외" : kind == "construction" ? "공사장 일용직" : kind;
            return Cfg.S("job", kind + ".name", def);
        }

        /// <summary>근무표 칸·잠자기 버튼처럼 좁은 자리에 쓰는 짧은 이름.</summary>
        public static string JobShortName(string kind)
        {
            switch (kind)
            {
                case "store": return "편의점";
                case "construction": return "공사장";
                case "delivery": return "배달";
                case "tutor": return "과외";
            }
            return kind;
        }

        public long JobBasePay(string kind) { return kind == "store" ? Cfg.L("job", "base_pay", 60000) : Cfg.L("job", kind + ".base_pay", 50000); }

        public long JobBonusCap(string kind) { return kind == "store" ? Cfg.L("job", "bonus_cap", 30000) : Cfg.L("job", kind + ".bonus_cap", 50000); }

        public double JobConditionCost(string kind) { return kind == "store" ? Cfg.D("job", "condition_cost", 10) : Cfg.D("job", kind + ".condition_cost", 10); }

        public float JobDuration(string kind) { return kind == "store" ? Cfg.F("job", "duration_seconds", 75) : Cfg.F("job", kind + ".duration_seconds", 75); }

        public static int JobUnlockDay(string kind)
        {
            if (kind == "store") return 1;
            int def = kind == "construction" ? 2 : kind == "delivery" ? 3 : kind == "tutor" ? 5 : 99;
            return Cfg.I("job", kind + ".unlock_day", def);
        }

        /// <summary>지금까지 끝까지 마친 알바 횟수 (종류 무관).</summary>
        public int JobsCompletedTotal()
        {
            int n = 0;
            if (S == null) return 0;
            foreach (var kv in S.JobCounts) n += kv.Value;
            return n;
        }

        /// <summary>해금은 일차만 본다 (근무표가 미리 정해져야 하므로 완료 횟수 조건은 쓰지 않음).</summary>
        public bool JobUnlocked(string kind)
        {
            if (S == null) return false;
            if (S.Day < JobUnlockDay(kind)) return false;
            if (kind != "store" && !S.UnlockedJobs.Contains(kind)) S.UnlockedJobs.Add(kind);
            return true;
        }

        // ───────────────────────── 주간 근무표 ─────────────────────────

        public static int WeekDays { get { return Math.Max(1, Cfg.I("job", "schedule.week_days", 7)); } }

        public static int WeekOf(int day) { return (Math.Max(1, day) - 1) / WeekDays; }

        public static int WeekFirstDay(int week) { return week * WeekDays + 1; }

        /// <summary>그날 근무표 칸 (1~2개). 그 주의 표가 없으면 만들어 저장한다.</summary>
        public List<string> JobsOn(int day)
        {
            if (S == null) return new List<string> { "store" };
            EnsureScheduleWeek(WeekOf(day));
            foreach (var d in S.JobSchedule) if (d.Day == day && d.Jobs.Count > 0) return d.Jobs;
            return new List<string> { "store" };
        }

        public List<string> TodayJobs() { return JobsOn(S != null ? S.Day : 1); }

        public bool JobScheduledToday(string kind) { return TodayJobs().Contains(kind); }

        /// <summary>근무표 칸 이름. 고르는 날은 "배달 / 과외".</summary>
        public string ScheduleLabel(int day, bool shortNames)
        {
            var jobs = JobsOn(day);
            var names = new List<string>();
            foreach (var k in jobs) names.Add(shortNames ? JobShortName(k) : JobName(k));
            return string.Join(" / ", names.ToArray());
        }

        public void EnsureScheduleWeek(int week)
        {
            int first = WeekFirstDay(week);
            foreach (var d in S.JobSchedule) if (d.Day == first) return;
            var days = GenerateScheduleWeek(week, S.Seed);
            S.JobSchedule.AddRange(days);
            S.JobSchedule.Sort((a, b) => a.Day.CompareTo(b.Day));
        }

        /// <summary>
        /// 한 주의 근무표. 회차 시드와 주 번호로 정해진다.
        /// 규칙: 해금 일차가 지난 알바만, 같은 알바 3일 연속 금지(설정), 그 주에 해금된 알바는 한 번 이상, 1일차는 편의점 고정,
        /// 주에 2일(설정)은 두 알바 중 고르는 날. 바로 전 주 마지막 이틀과도 연속 규칙을 이어서 본다.
        /// </summary>
        public List<ScheduleDay> GenerateScheduleWeek(int week, ulong seed)
        {
            int n = WeekDays, first = WeekFirstDay(week);
            int maxStreak = Math.Max(1, Cfg.I("job", "schedule.max_same_streak", 2));
            int choiceDays = Math.Max(0, Cfg.I("job", "schedule.choice_days_per_week", 2));
            string firstKind = Cfg.S("job", "schedule.first_day_kind", "store");
            unchecked
            {
                ulong h = seed ^ ((ulong)(week + 1) * 0x9E3779B97F4A7C15UL);
                h ^= h >> 31; h *= 0xBF58476D1CE4E5B9UL; h ^= h >> 29;
                var rng = new Random((int)(h & 0x7fffffff));

                // 전 주 끝의 연속 기록 (이미 저장된 표가 있을 때만)
                var prevTail = new List<string>();
                if (S != null)
                    for (int d = first - maxStreak; d < first; d++)
                        foreach (var sd in S.JobSchedule) if (sd.Day == d && sd.Jobs.Count == 1) prevTail.Add(sd.Jobs[0]);

                string[] main = null;
                for (int attempt = 0; attempt < 400 && main == null; attempt++)
                {
                    var pick = new string[n];
                    bool ok = true;
                    for (int i = 0; i < n && ok; i++)
                    {
                        int day = first + i;
                        if (day == 1 && !string.IsNullOrEmpty(firstKind)) { pick[i] = firstKind; continue; }
                        var pool = new List<string>();
                        foreach (var k in JobKinds) if (day >= JobUnlockDay(k)) pool.Add(k);
                        if (pool.Count == 0) { pick[i] = "store"; continue; }
                        pick[i] = pool[rng.Next(pool.Count)];
                    }
                    // 연속 규칙 (전 주 끝 포함)
                    var seq = new List<string>(prevTail);
                    seq.AddRange(pick);
                    int run = 1;
                    for (int i = 1; i < seq.Count; i++)
                    {
                        run = seq[i] == seq[i - 1] ? run + 1 : 1;
                        if (run > maxStreak && i >= prevTail.Count) { ok = false; break; }
                    }
                    // 이번 주에 해금된 알바는 한 번 이상
                    if (ok)
                        foreach (var k in JobKinds)
                        {
                            int lastDay = first + n - 1;
                            if (lastDay < JobUnlockDay(k)) continue;
                            if (Array.IndexOf(pick, k) < 0) { ok = false; break; }
                        }
                    if (ok) main = pick;
                }
                if (main == null)
                {
                    // 규칙을 모두 만족하는 표를 못 찾으면 해금된 알바를 차례로 돌린다
                    main = new string[n];
                    for (int i = 0; i < n; i++)
                    {
                        var pool = new List<string>();
                        foreach (var k in JobKinds) if (first + i >= JobUnlockDay(k)) pool.Add(k);
                        main[i] = pool[(i + week) % pool.Count];
                    }
                }

                var result = new List<ScheduleDay>();
                for (int i = 0; i < n; i++) result.Add(new ScheduleDay { Day = first + i, Jobs = new List<string> { main[i] } });

                // 고르는 날: 1일차 제외, 해금된 알바가 둘 이상인 날 중에서
                var cand = new List<int>();
                for (int i = 0; i < n; i++)
                {
                    int day = first + i;
                    if (day == 1) continue;
                    int unlocked = 0;
                    foreach (var k in JobKinds) if (day >= JobUnlockDay(k)) unlocked++;
                    if (unlocked >= 2) cand.Add(i);
                }
                for (int c = 0; c < choiceDays && cand.Count > 0; c++)
                {
                    int ci = rng.Next(cand.Count);
                    int i = cand[ci];
                    cand.RemoveAt(ci);
                    var pool = new List<string>();
                    foreach (var k in JobKinds) if (first + i >= JobUnlockDay(k) && k != main[i]) pool.Add(k);
                    if (pool.Count == 0) continue;
                    result[i].Jobs.Add(pool[rng.Next(pool.Count)]);
                    result[i].Jobs.Sort((a, b) => Array.IndexOf(JobKinds, a).CompareTo(Array.IndexOf(JobKinds, b)));
                }
                return result;
            }
        }

        /// <summary>지난 날 실제로 한 일 (근무표 칸 표시용). 아직 안 온 날은 null.</summary>
        public string ScheduleDoneLabel(int day)
        {
            if (S == null || day > S.Day) return null;
            DayRecord rec = null;
            if (day == S.Day) rec = S.Today;
            else foreach (var h in S.History) if (h.Day == day) rec = h;
            if (rec == null) return day < S.Day ? "지남" : null;
            if (rec.JobDone && rec.JobQuit) return "그만둠";
            if (rec.JobDone) return "완료 · " + JobShortName(string.IsNullOrEmpty(rec.JobKind) ? "store" : rec.JobKind);
            if (rec.JobSkipped || (!string.IsNullOrEmpty(rec.MorningChoice) && !rec.JobDone)) return "쉼";
            if (day < S.Day) return "쉼";
            return null;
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
