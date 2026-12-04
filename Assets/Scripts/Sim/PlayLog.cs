using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace StockGame
{
    /// <summary>
    /// 직접 플레이 일별 기록 (현재 구현 기준 및 검증 계획 · EV-MANUAL-7D-001 · AC-016).
    /// 실제 입력으로 진행한 하루를 잠자리에 들 때 playlogs 폴더에 남긴다. 게임 규칙·수치에는 영향이 없다.
    /// 「다음 선택 이유」는 사람이 채우도록 비워 둔다. 디버그 강제 진행을 섞은 날은 표에 표시한다.
    /// </summary>
    public partial class Game
    {
        /// <summary>실제 플레이(GameRoot)에서만 켠다. 편집기 점검 도구의 자동 진행은 기록하지 않는다.</summary>
        public static bool PlayLogEnabled;

        /// <summary>사운드 이벤트 (UI 의 SoundManager 가 받는다). 숨김 시뮬레이션 중에는 내지 않는다.</summary>
        public static event Action<string> OnSound;
        public void Sfx(string key) { if (OnSound != null && !HiddenSim) OnSound(key); }

        float jobStartRealtime = -1f;
        int blinkStartTick = -1;
        float blinkSpeed;
        float blinkDuration;
        string blinkClock;

        public static string PlayLogDir
        {
            get
            {
                string parent = Path.GetDirectoryName(SaveDir);
                return Path.Combine(parent ?? Application.persistentDataPath, string.IsNullOrEmpty(SaveDirOverride) ? "playlogs" : "playlogs_test_sandbox");
            }
        }

        bool Logging { get { return PlayLogEnabled && S != null && S.Today != null && !HiddenSim && Cfg.B("balance", "dev.play_log", true); } }

        // ── 기록 지점 ──

        /// <summary>알바 화면에서 근무를 시작할 때 (시작 버튼).</summary>
        public void MarkJobStart() { jobStartRealtime = Time.realtimeSinceStartup; }

        void LogJobEnd()
        {
            if (S == null || S.Today == null) return;
            S.Today.LogJobSeconds = jobStartRealtime >= 0 ? Math.Round(Time.realtimeSinceStartup - jobStartRealtime, 1) : -1;
            jobStartRealtime = -1f;
        }

        /// <summary>UI 가 매 프레임 실제 시간을 넘긴다. 저녁(장 전·장중)에 앞에 있던 앱 기준으로 읽기·거래 시간을 나눈다.</summary>
        public void LogRealtime(float dt, bool desktopScreen, bool stockFront, bool browserFront, bool userPausedOpenMarket)
        {
            if (!Logging || S.Phase != "evening" || S.Today.Settled || !desktopScreen) return;
            if (stockFront) S.Today.LogTradeSeconds += dt;
            else if (browserFront) S.Today.LogReadSeconds += dt;
            if (userPausedOpenMarket) S.Today.LogPausedSeconds += dt;
        }

        /// <summary>눈 감김 시작 (UI 가 그때의 시장 배속과 함께 알린다).</summary>
        public void LogBlinkStart(float duration, float speed)
        {
            if (!Logging) return;
            if (blinkStartTick >= 0) LogBlinkEnd();
            blinkStartTick = S.CurrentTick;
            blinkSpeed = speed;
            blinkDuration = duration;
            blinkClock = NowClock();
        }

        /// <summary>눈 감김 가림이 끝났을 때: 그동안 실제로 지나간 시장 분을 남긴다.</summary>
        public void LogBlinkEnd()
        {
            if (blinkStartTick < 0) return;
            if (Logging)
                S.Today.LogBlinks.Add(blinkClock + " ×" + blinkSpeed.ToString("0.##", CultureInfo.InvariantCulture)
                    + " 실제 " + blinkDuration.ToString("0.00", CultureInfo.InvariantCulture) + "초 · 가려진 시장 " + Math.Max(0, S.CurrentTick - blinkStartTick) + "분");
            blinkStartTick = -1;
        }

        void LogFood(string key, string name, long price, double before, double after, double wasted)
        {
            if (!Logging) return;
            string when = S.Phase == "evening" && S.Today.TradingStarted && !S.Today.Settled ? "장중 " + NowClock() + " (시장 " + (S.CurrentTick - S.SessionStart) + "분)"
                : S.Phase == "evening" && !S.Today.TradingStarted ? "개장 전" : (S.Phase == "night" ? "장 마감 뒤" : S.Phase);
            S.Today.LogFood.Add(name + " · " + when + " · " + Fmt.Won(price) + " · " + before.ToString("0.0", CultureInfo.InvariantCulture) + "→" + after.ToString("0.0", CultureInfo.InvariantCulture)
                + (wasted > 0.05 ? " · 버려짐 " + wasted.ToString("0.0", CultureInfo.InvariantCulture) : ""));
            S.Today.LogWastedRestore += wasted;
        }

        void LogSessionClose()
        {
            if (S == null || S.Today == null) return;
            S.Today.LogSessionEndMinute = S.Today.TradingStarted ? MinuteOfTick(S.CurrentTick) : -1;
            S.Today.LogCloseCondition = S.Condition;
        }

        public void MarkDebugUsed() { if (S != null && S.Today != null) S.Today.LogDebugUsed = true; }

        // ── 내보내기 ──

        public static readonly string[] PlayLogColumns =
        {
            "일차", "기록 파일", "시드·설정 해시", "제안 2종", "선택 직종", "근무 실제 초",
            "기본급", "실제 성과·보너스", "공제", "실제 수령액", "실수 유형",
            "퇴근 컨디션", "음식 종류·사용 시장 분·비용·회복 전후", "버려진 회복량",
            "장 종료 시장 분", "실제 읽기·거래 시간", "종료 컨디션·행복도와 사유",
            "실현·평가 손익", "구매·상환", "장면", "다음 선택 이유", "관련 AC·증거",
            "눈 감김 (시각·배속·실제 초·가려진 분)", "자동 진행 표시"
        };

        /// <summary>잠자리에 들기 직전(밤 판정 뒤) 오늘 기록을 파일로 남긴다. 실패해도 게임은 계속된다.</summary>
        void ExportPlayLog()
        {
            if (!Logging) return;
            try
            {
                LogBlinkEnd();
                var row = PlayLogRow(S.Today);
                string runDir = Path.Combine(PlayLogDir, "run_" + S.Seed.ToString("x16"));
                Directory.CreateDirectory(runDir);
                string baseName = "day_" + S.Today.Day.ToString("00");
                string path = Path.Combine(runDir, baseName + ".json");
                for (int n = 2; File.Exists(path); n++) path = Path.Combine(runDir, baseName + "_try" + n + ".json");   // 불러오기로 같은 날을 다시 해도 이전 기록을 덮지 않는다
                row["기록 파일"] = Path.GetFileName(path);
                File.WriteAllText(path, MiniJson.Serialize(row, true) + "\n", new UTF8Encoding(false));
                WritePlayLogTables(runDir);
            }
            catch (Exception ex) { Debug.LogWarning("[StockGame] 직접 플레이 기록 저장 실패: " + ex.Message); }
        }

        static void WritePlayLogTables(string runDir)
        {
            var files = new List<string>(Directory.GetFiles(runDir, "day_*.json"));
            files.Sort(StringComparer.Ordinal);
            var csv = new StringBuilder();
            var md = new StringBuilder();
            csv.AppendLine(string.Join(",", Array.ConvertAll(PlayLogColumns, Csv)));
            md.AppendLine("# 직접 플레이 일별 기록 (" + Path.GetFileName(runDir) + ")");
            md.AppendLine();
            md.AppendLine("증거 ID: EV-MANUAL-7D-001 · 관련 AC: AC-010·AC-011·AC-012·AC-016 (눈 감김: AC-006) · 자동 생성 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            md.AppendLine();
            md.AppendLine("「다음 선택 이유」는 플레이한 사람이 직접 채운다. 「자동 진행 표시」가 있는 날은 실제 입력만의 기록이 아니다. 이 표만으로 AC 통과를 표시하지 않는다.");
            md.AppendLine();
            md.AppendLine("| " + string.Join(" | ", PlayLogColumns) + " |");
            md.AppendLine("|" + string.Concat(Array.ConvertAll(PlayLogColumns, _ => " --- |")));
            foreach (var f in files)
            {
                var row = MiniJson.Parse(File.ReadAllText(f)) as Dictionary<string, object>;
                if (row == null) continue;
                var cells = new string[PlayLogColumns.Length];
                for (int i = 0; i < cells.Length; i++)
                {
                    object v;
                    cells[i] = row.TryGetValue(PlayLogColumns[i], out v) && v != null ? v.ToString() : "";
                }
                csv.AppendLine(string.Join(",", Array.ConvertAll(cells, Csv)));
                md.AppendLine("| " + string.Join(" | ", Array.ConvertAll(cells, c => c.Replace("|", "/").Replace("\n", "<br>"))) + " |");
            }
            File.WriteAllText(Path.Combine(runDir, "days.csv"), csv.ToString(), new UTF8Encoding(true));   // 엑셀에서 한글이 깨지지 않게 BOM
            File.WriteAllText(Path.Combine(runDir, "days.md"), md.ToString(), new UTF8Encoding(false));
        }

        static string Csv(string v)
        {
            v = v ?? "";
            return v.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
        }

        Dictionary<string, object> PlayLogRow(DayRecord d)
        {
            var r = new Dictionary<string, object>();
            var inv = CultureInfo.InvariantCulture;
            r["일차"] = d.Day;
            r["시드·설정 해시"] = S.Seed.ToString() + " / " + ConfigHashText();
            var offers = JobsOn(d.Day);
            var offerNames = new List<string>();
            foreach (var k in offers) offerNames.Add(JobName(k));
            r["제안 2종"] = string.Join(" · ", offerNames.ToArray());
            string kind = d.JobKind;
            r["선택 직종"] = d.JobDone ? JobName(kind) + (d.JobQuit ? " (중도 포기)" : "") : (d.JobSkipped ? "쉬기" : (d.MorningChoice ?? "근무 안 함"));
            r["근무 실제 초"] = d.LogJobSeconds >= 0 ? d.LogJobSeconds.ToString("0.0", inv) : "";
            long basePay = d.JobDone && !d.JobQuit ? Math.Max(0, d.JobPay - d.JobBonus) : 0;
            r["기본급"] = d.JobDone ? Fmt.Won(basePay) : "";
            r["실제 성과·보너스"] = d.JobDone ? Fmt.Won(d.JobBonus) + " / 상한 " + Fmt.Won(d.JobBonusCap) : "";
            r["공제"] = d.JobDone ? Fmt.Won(d.JobGarnish) : "";
            r["실제 수령액"] = d.JobDone ? Fmt.Won(d.JobPay - d.JobGarnish) : "";
            r["실수 유형"] = d.JobMistake ?? "";
            r["퇴근 컨디션"] = d.JobEndCondition >= 0 ? d.JobEndCondition.ToString("0.0", inv) : "";
            r["음식 종류·사용 시장 분·비용·회복 전후"] = d.LogFood.Count > 0 ? string.Join(" / ", d.LogFood.ToArray()) : (string.IsNullOrEmpty(d.MealKind) ? "결식" : "");
            r["버려진 회복량"] = d.LogWastedRestore.ToString("0.0", inv);
            r["장 종료 시장 분"] = d.LogSessionEndMinute >= 0
                ? Fmt.Clock(d.LogSessionEndMinute) + " (시장 " + (d.LogSessionEndMinute - S.SessionStartMinute) + "분" + (d.EndedEarly ? ", 조기 종료" : "") + (d.Extended ? ", 연장" : "") + ")"
                : "거래 시작 안 함";
            r["실제 읽기·거래 시간"] = "읽기 " + d.LogReadSeconds.ToString("0", inv) + "초 · 거래 " + d.LogTradeSeconds.ToString("0", inv) + "초 · 수동 정지 " + d.LogPausedSeconds.ToString("0", inv) + "초";
            r["종료 컨디션·행복도와 사유"] = "장 종료 컨디션 " + (d.LogCloseCondition >= 0 ? d.LogCloseCondition.ToString("0.0", inv) : "-")
                + " · 행복도 " + d.HappyMorning.ToString("0.#", inv) + "→" + S.Happiness.ToString("0.#", inv)
                + (d.HappyLog.Count > 0 ? " (" + string.Join(", ", d.HappyLog.ToArray()) + ")" : "");
            r["실현·평가 손익"] = "실현 " + Fmt.Won(d.Realized) + " · 평가 " + Fmt.Won(UnrealizedPnl()) + " · 수수료 " + Fmt.Won(d.FeesPaid) + " · 매수 " + d.Buys + "/매도 " + d.Sells;
            var buys = new List<string>();
            if (d.LogPurchases.Count > 0) buys.Add("가구 " + string.Join("·", d.LogPurchases.ToArray()));
            if (d.TookLoan) buys.Add("대출 " + Fmt.Won(d.LoanAmount));
            if (d.RepaidLoan > 0) buys.Add("대출 상환 " + Fmt.Won(d.RepaidLoan));
            if (d.AutoRepaid > 0) buys.Add("자동 상환 " + Fmt.Won(d.AutoRepaid));
            if (d.RepaidStartingDebt > 0) buys.Add("시작 부채 상환 " + Fmt.Won(d.RepaidStartingDebt));
            if (!string.IsNullOrEmpty(d.LifeAction)) buys.Add("생활 " + d.LifeAction);
            r["구매·상환"] = string.Join(" / ", buys.ToArray());
            var scenes = new List<string>();
            if (d.JobSnapPlayed) scenes.Add("퇴근 장면(" + JobName(kind) + ")");
            if (!string.IsNullOrEmpty(d.CutscenePlayed)) scenes.Add(d.CutscenePlayed + (d.NightCutsceneIsNew ? " (새로 봄)" : ""));
            if (!string.IsNullOrEmpty(d.NightStoryMilestone)) scenes.Add("구간 " + d.NightStoryMilestone);
            r["장면"] = string.Join(" / ", scenes.ToArray());
            r["다음 선택 이유"] = "";
            r["관련 AC·증거"] = "AC-010·AC-012·AC-016 / EV-MANUAL-7D-001";
            r["눈 감김 (시각·배속·실제 초·가려진 분)"] = string.Join(" / ", d.LogBlinks.ToArray());
            var auto = new List<string>();
            if (d.LogAutoTicks > 0) auto.Add("강제 진행 " + d.LogAutoTicks + "분");
            if (d.LogDebugUsed) auto.Add("디버그 패널 사용");
            r["자동 진행 표시"] = string.Join(" · ", auto.ToArray());
            return r;
        }

        static string configHashCache;

        /// <summary>편집기에서는 GameConfig.asset 파일 SHA256 (기준 문서와 같은 값), 빌드에서는 설정 트리 해시.</summary>
        public static string ConfigHashText()
        {
            if (configHashCache != null) return configHashCache;
            try
            {
#if UNITY_EDITOR
                string p = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Assets/Resources/GameConfig.asset");
                if (File.Exists(p)) { configHashCache = "GameConfig SHA256 " + Sha256(File.ReadAllBytes(p)); return configHashCache; }
#endif
                var cfg = GameConfig.Instance;
                configHashCache = cfg != null ? "설정 트리 SHA256 " + Sha256(Encoding.UTF8.GetBytes(MiniJson.Serialize(cfg.Trees(), false))) : "설정 없음";
            }
            catch (Exception ex) { configHashCache = "해시 실패: " + ex.Message; }
            return configHashCache;
        }

        public static void ResetConfigHash() { configHashCache = null; }

        public static string Sha256(byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                var h = sha.ComputeHash(data);
                var sb = new StringBuilder(h.Length * 2);
                foreach (var b in h) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
