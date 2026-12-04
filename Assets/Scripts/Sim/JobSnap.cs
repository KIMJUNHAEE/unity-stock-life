using System;
using System.Collections.Generic;

namespace StockGame
{
    /// <summary>
    /// 알바 퇴근 장면 (분기별 스토리 및 일러스트 기획 SCN_JOB). 알바를 끝까지 마치고 결과를 확인한 뒤 저녁 준비 전에 짧게 보여 준다.
    /// 회차별 각 알바 첫 완료는 항상, 그 뒤로는 마지막 재생일에서 2일(설정) 이상 지났을 때만, 하루 최대 하나.
    /// 성과(보너스/상한 60% 이상)·피로(종료 컨디션 85 미만)·확인된 실수 기록에 따라 대사를 고른다. 돈·스탯 보상은 없다.
    /// </summary>
    public partial class Game
    {
        public JobSnapCfg SnapCfgOf(string kind)
        {
            var cfg = GameConfig.Instance;
            if (cfg == null || cfg.job.snaps == null) return null;
            foreach (var s in cfg.job.snaps) if (s != null && s.kind == kind) return s;
            return null;
        }

        /// <summary>오늘 퇴근 장면을 보여 줄지 판정하고, 보여 줄 거면 그날 결과에 맞춘 장면을 만든다. 보여 주지 않으면 null.</summary>
        public SceneCfg PrepareJobSnap()
        {
            if (S == null) return null;
            var t = S.Today;
            if (!t.JobDone || t.JobQuit || t.JobSnapPlayed || string.IsNullOrEmpty(t.JobKind)) return null;
            var sc = SnapCfgOf(t.JobKind);
            var cfg = GameConfig.Instance;
            var baseScene = sc != null && cfg != null ? cfg.Scene(sc.sceneId) : null;
            if (baseScene == null || !baseScene.enabled) return null;
            bool first = !S.JobSnapKindsSeen.Contains(t.JobKind);
            int gap = Math.Max(0, cfg.job.snapRepeatGapDays);
            if (!first && S.Day - S.JobSnapLastDay < gap) return null;

            var lines = new List<LineCfg>();
            bool perform = t.JobBonusCap > 0 && t.JobBonus >= t.JobBonusCap * (double)cfg.job.snapPerformRatio;
            if (perform && !string.IsNullOrEmpty(sc.linePerform))
                lines.Add(new LineCfg { speaker = "서하", text = sc.linePerform, expression = S.Happiness < 25 ? "normal" : "happy" });
            else if (!string.IsNullOrEmpty(sc.lineNormal))
                lines.Add(new LineCfg { speaker = "서하", text = sc.lineNormal, expression = "normal" });
            if (t.JobEndCondition >= 0 && t.JobEndCondition < cfg.job.snapTiredBelow && !string.IsNullOrEmpty(sc.lineTired))
                lines.Add(new LineCfg { speaker = "서하", text = sc.lineTired, expression = "tired" });
            bool mistake = !string.IsNullOrEmpty(t.JobMistake) && (string.IsNullOrEmpty(sc.mistakeKind) || ("," + sc.mistakeKind + ",").Contains("," + t.JobMistake + ","));
            if (mistake && !string.IsNullOrEmpty(sc.lineMistake) && lines.Count < 3)
                lines.Add(new LineCfg { speaker = "서하", text = sc.lineMistake, expression = "normal" });
            if (lines.Count == 0) return null;

            // 재생 진입 시 해금·반복 간격 기록 (불러오기로 중복 재생되지 않게)
            t.JobSnapPlayed = true;
            if (first) S.JobSnapKindsSeen.Add(t.JobKind);
            S.JobSnapLastDay = S.Day;
            if (!Gallery.Entries.ContainsKey(baseScene.id))
                Gallery.Entries[baseScene.id] = new GalleryEntry { Id = baseScene.id, FirstDay = S.Day, FirstUnlockedAt = DateTime.Now.ToString("yyyy-MM-dd") };
            SaveMeta();
            Save();

            return new SceneCfg
            {
                id = baseScene.id, title = baseScene.title, category = baseScene.category, image = baseScene.image,
                useCharacterLayer = baseScene.useCharacterLayer, characterOverride = baseScene.characterOverride,
                enabled = true, lines = lines,
            };
        }
    }
}
