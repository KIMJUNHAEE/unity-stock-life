using System.Collections.Generic;
using UnityEngine;

namespace StockGame
{
    /// <summary>
    /// 사운드 재생 장치 (사운드 기획 SND-001~022). 슬롯에 음원이 없으면 아무 소리도 내지 않는다.
    /// 규칙: 배속과 무관하게 음높이 고정 · 같은 소리 최소 간격(연타·몰림 제한) · 창이 비활성이면 무음이고
    /// 그동안의 소리는 쌓아 두지 않는다(재개 때 한꺼번에 나지 않음) · 수동 정지 중에는 시세·새 글·업무 신호를 내지 않는다.
    /// 소리는 화면에 이미 보이는 결과에만 붙는다 (소리를 꺼도 같은 정보를 화면에서 확인 가능).
    /// </summary>
    public class SoundManager : MonoBehaviour
    {
        public static SoundManager I;

        AudioSource bgmA, bgmB;
        readonly List<AudioSource> voices = new List<AudioSource>();
        readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
        string bgmKey;
        float fade = 1f;
        float outStart;
        bool focused = true;
        bool pendingClick;
        int playedThisFrame;

        /// <summary>정지 중에는 내지 않는 이벤트 (시세·새 글·업무 신호).</summary>
        static readonly HashSet<string> MarketSignals = new HashSet<string> { "feed_new", "trade_buy", "trade_sell", "market_open" };

        static SoundConfig Cfgs { get { var c = GameConfig.Instance; return c != null ? c.sound : null; } }

        public static void Play(string key) { if (I != null) I.PlaySfx(key); }

        /// <summary>일반 버튼 선택음. 같은 프레임에 더 구체적인 소리(열기·닫기·실패·성공 등)가 나면 생략한다.</summary>
        public static void Click() { if (I != null) I.pendingClick = true; }

        public static void Bgm(string key) { if (I != null) I.SetBgm(key); }

        /// <summary>그 슬롯에 음원이 연결돼 있는가 (설정 화면 표시용).</summary>
        public static int ConnectedCount(out int total)
        {
            var c = Cfgs;
            total = c != null ? c.slots.Count : 0;
            int n = 0;
            if (c != null) foreach (var s in c.slots) if (s != null && s.clip != null) n++;
            return n;
        }

        void Awake()
        {
            I = this;
            bgmA = NewSource(true);
            bgmB = NewSource(true);
            if (FindFirstObjectByType<AudioListener>() == null) gameObject.AddComponent<AudioListener>();
            Game.OnSound += PlaySfx;
        }

        void OnDestroy()
        {
            Game.OnSound -= PlaySfx;
            if (I == this) I = null;
        }

        AudioSource NewSource(bool loop)
        {
            var a = gameObject.AddComponent<AudioSource>();
            a.playOnAwake = false;
            a.loop = loop;
            a.pitch = 1f;            // 시장 배속과 무관 (Time.timeScale 도 쓰지 않음)
            a.spatialBlend = 0f;
            a.ignoreListenerPause = false;
            return a;
        }

        // ── 볼륨 ──

        public static float Channel(string ch)
        {
            var st = Game.I != null ? Game.I.Settings : null;
            var c = Cfgs;
            float def = c == null ? 0.8f : (ch == "master" ? c.masterDefault : ch == "bgm" ? c.bgmDefault : c.sfxDefault);
            if (st == null) return def;
            float v = ch == "master" ? st.MasterVolume : ch == "bgm" ? st.BgmVolume : st.SfxVolume;
            return v < 0 ? def : Mathf.Clamp01(v);
        }

        public static bool Muted(string ch)
        {
            var st = Game.I != null ? Game.I.Settings : null;
            if (st == null) return false;
            return ch == "master" ? st.MasterMute : ch == "bgm" ? st.BgmMute : st.SfxMute;
        }

        static float Gain(string ch)
        {
            if (Muted("master") || Muted(ch)) return 0f;
            return Channel("master") * Channel(ch);
        }

        bool Silent { get { var c = Cfgs; return c == null || (c.muteWhenUnfocused && !focused); } }

        // ── 효과음 ──

        void PlaySfx(string key)
        {
            var c = Cfgs;
            if (c == null || string.IsNullOrEmpty(key)) return;
            if (Silent) return;                                   // 비활성 중 소리는 버린다 (재개 때 몰아서 내지 않음)
            if (MarketSignals.Contains(key) && Game.I != null && Game.I.UserPaused) return;
            var slot = c.Slot(key);
            playedThisFrame++;
            if (slot == null || slot.clip == null || slot.bgm) return;
            float now = Time.unscaledTime;
            float last;
            if (lastPlayed.TryGetValue(key, out last) && now - last < Mathf.Max(0f, slot.minInterval)) return;
            lastPlayed[key] = now;
            float vol = Gain("sfx") * slot.volume;
            if (vol <= 0.001f) return;
            var src = FreeVoice(c);
            if (src == null) return;
            src.pitch = 1f;
            src.PlayOneShot(slot.clip, vol);
        }

        AudioSource FreeVoice(SoundConfig c)
        {
            foreach (var v in voices) if (!v.isPlaying) return v;
            if (voices.Count < Mathf.Max(1, c.maxVoices)) { var v = NewSource(false); voices.Add(v); return v; }
            return null;   // 가득 차면 새 소리를 버린다 (중요한 체결·판정 소리는 슬롯 간격이 짧지 않게 잡아 둔다)
        }

        // ── 배경음 ──

        void SetBgm(string key)
        {
            if (key == bgmKey) return;
            bgmKey = key;
            var c = Cfgs;
            var slot = c != null && key != null ? c.Slot(key) : null;
            // 지금 곡(A)은 B 로 옮겨 내리고, 새 곡을 A 에서 올린다
            outStart = bgmA.volume;
            var t = bgmA; bgmA = bgmB; bgmB = t;
            bgmA.clip = slot != null && slot.bgm ? slot.clip : null;
            bgmA.volume = 0f;
            if (bgmA.clip != null) bgmA.Play(); else bgmA.Stop();
            fade = 0f;
        }

        void Update()
        {
            var c = Cfgs;
            float fadeSec = c != null ? Mathf.Max(0.01f, c.bgmFadeSeconds) : 0.5f;
            fade = Mathf.Min(1f, fade + Time.unscaledDeltaTime / fadeSec);
            var slot = c != null && bgmKey != null ? c.Slot(bgmKey) : null;
            float target = Silent ? 0f : Gain("bgm") * (slot != null ? slot.volume : 1f);
            bgmA.volume = target * fade;
            bgmB.volume = bgmB.isPlaying && !Silent ? outStart * (1f - fade) : 0f;
            if (fade >= 1f && bgmB.isPlaying) bgmB.Stop();
        }

        void LateUpdate()
        {
            if (pendingClick && playedThisFrame == 0) PlaySfx("ui_click");
            pendingClick = false;
            playedThisFrame = 0;
        }

        void OnApplicationFocus(bool f) { focused = f; }

        /// <summary>화면에 맞는 배경음 (BGM 은 시세·사건 결과에 맞춰 바뀌지 않는다).</summary>
        public static string BgmFor(ScreenId id)
        {
            switch (id)
            {
                case ScreenId.Job: case ScreenId.Delivery: case ScreenId.Tutor: case ScreenId.Construction:
                case ScreenId.Office: case ScreenId.Cafe: case ScreenId.Warehouse:
                    return "bgm_job";
                case ScreenId.Desktop: case ScreenId.Cutscene: case ScreenId.Settlement:
                    return "bgm_market";
            }
            return "bgm_home";
        }
    }
}
