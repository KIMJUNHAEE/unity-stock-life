using UnityEngine;

namespace StockGame
{
    /// <summary>
    /// 설정·테마. 참거짓/행동 opt:reactions, opt:skip_seen, opt:skip_default, opt:exact, opt:markers, opt:confirm (토글)
    /// 목록 speeds: ts_label, ts_selected / 행동 ts
    /// 목록 themes: th_name, th_desc, th_unlocked, th_active, th_can_apply, 색 th_top, th_bottom / 행동 th_apply
    /// 소리 (ch = master·bgm·sfx): 글 vol_val:ch, vol_mute_label:ch, snd_note / 참거짓 vol_muted:ch, vol_can_down:ch, vol_can_up:ch / 행동 vol_down:ch, vol_up:ch, vol_mute:ch
    /// </summary>
    public class SettingsApp : UISource
    {
        static readonly float[] TextSpeeds = { 0.5f, 1f, 1.5f, 2f, 4f };

        ThemeCfg ThemeAt(Ctx c)
        {
            var cfg = GameConfig.Instance;
            return cfg != null && c.Index >= 0 && c.Index < cfg.theme.themes.Count ? cfg.theme.themes[c.Index] : null;
        }

        public override bool Flag(string key, Ctx c)
        {
            var st = Game.I.Settings;
            var s = Game.I.S;
            switch (key)
            {
                case "opt:reactions": return st.Reactions;
                case "opt:skip_seen": return st.AutoSkipSeenCutscenes;
                case "opt:skip_default": return st.SkipDefaultBedtime;
                case "opt:exact": return st.ShowExactConditions;
                case "opt:markers": return st.ShowNewsMarkers;
                case "opt:confirm": return st.OrderConfirm;
                case "ts_selected": return c.Index < TextSpeeds.Length && Mathf.Approximately(st.TextSpeed, TextSpeeds[c.Index]);
                case "th_unlocked": { var t = ThemeAt(c); return t != null && s != null && s.UnlockedThemes.Contains(t.key); }
                case "th_locked": return !Flag("th_unlocked", c);
                case "th_active": { var t = ThemeAt(c); return t != null && Palette.ActiveThemeKey() == t.key; }
                case "th_can_apply": return Flag("th_unlocked", c) && !Flag("th_active", c);
            }
            if (key.StartsWith("vol_muted:")) return SoundManager.Muted(key.Substring(10));
            if (key.StartsWith("vol_can_down:")) return SoundManager.Channel(key.Substring(13)) > 0.001f;
            if (key.StartsWith("vol_can_up:")) return SoundManager.Channel(key.Substring(11)) < 0.999f;
            return false;
        }

        public override string Text(string key, Ctx c)
        {
            switch (key)
            {
                case "ts_label": return c.Index < TextSpeeds.Length ? "×" + TextSpeeds[c.Index] : "";
                case "th_name": { var t = ThemeAt(c); return t != null ? t.name : ""; }
                case "th_desc":
                    {
                        var t = ThemeAt(c);
                        if (t == null) return "";
                        return Flag("th_unlocked", c) ? t.description : "잠김 · " + (string.IsNullOrEmpty(t.unlockHint) ? "조건 달성 시 해금" : t.unlockHint);
                    }
                case "th_button": return Flag("th_active", c) ? "사용 중" : "적용";
                case "snd_note":
                    {
                        int total, n = SoundManager.ConnectedCount(out total);
                        return n == 0 ? "아직 연결된 음원이 없어요 (예약 " + total + "종). 음원을 넣으면 이 설정대로 들려요."
                                      : "연결된 음원 " + n + " / " + total + "종";
                    }
            }
            if (key.StartsWith("vol_val:")) { string ch = key.Substring(8); return SoundManager.Muted(ch) ? "꺼짐" : Mathf.RoundToInt(SoundManager.Channel(ch) * 100) + "%"; }
            if (key.StartsWith("vol_mute_label:")) return SoundManager.Muted(key.Substring(15)) ? "소리 켜기" : "음소거";
            return null;
        }

        public override string ColorKey(string key, Ctx c)
        {
            var t = ThemeAt(c);
            if (t == null) return null;
            string want = key == "th_top" ? "desktop_top" : (key == "th_bottom" ? "desktop_bottom" : null);
            if (want == null) return null;
            foreach (var nc in t.colors) if (nc.key == want) return "#" + ColorUtility.ToHtmlStringRGBA(nc.value);
            return null;
        }

        public override int Count(string list)
        {
            if (list == "speeds") return TextSpeeds.Length;
            if (list == "themes") return GameConfig.Instance != null ? GameConfig.Instance.theme.themes.Count : 0;
            return 0;
        }

        public override void Act(string action, Ctx c)
        {
            var g = Game.I;
            var st = g.Settings;
            if (action.StartsWith("vol_")) { ActVolume(st, action); g.SaveMeta(); return; }
            switch (action)
            {
                case "opt:reactions": st.Reactions = !st.Reactions; break;
                case "opt:skip_seen": st.AutoSkipSeenCutscenes = !st.AutoSkipSeenCutscenes; break;
                case "opt:skip_default": st.SkipDefaultBedtime = !st.SkipDefaultBedtime; break;
                case "opt:exact": st.ShowExactConditions = !st.ShowExactConditions; break;
                case "opt:markers": st.ShowNewsMarkers = !st.ShowNewsMarkers; break;
                case "opt:confirm": st.OrderConfirm = !st.OrderConfirm; break;
                case "ts": if (c.Index < TextSpeeds.Length) st.TextSpeed = TextSpeeds[c.Index]; break;
                case "th_apply":
                    {
                        var t = ThemeAt(c);
                        if (t != null && g.S != null && g.S.UnlockedThemes.Contains(t.key)) { g.S.ActiveTheme = t.key; g.Save(); }
                        return;
                    }
                default: return;
            }
            g.SaveMeta();
        }

        static void ActVolume(SettingsData st, string action)
        {
            int colon = action.IndexOf(':');
            if (colon < 0) return;
            string op = action.Substring(0, colon), ch = action.Substring(colon + 1);
            var cfg = GameConfig.Instance;
            float step = cfg != null ? cfg.sound.volumeStep : 0.1f;
            if (op == "vol_mute")
            {
                if (ch == "master") st.MasterMute = !st.MasterMute; else if (ch == "bgm") st.BgmMute = !st.BgmMute; else st.SfxMute = !st.SfxMute;
                return;
            }
            float v = SoundManager.Channel(ch) + (op == "vol_up" ? step : -step);
            v = Mathf.Clamp01(Mathf.Round(v * 100f) / 100f);
            if (ch == "master") st.MasterVolume = v; else if (ch == "bgm") st.BgmVolume = v; else st.SfxVolume = v;
        }
    }
}
