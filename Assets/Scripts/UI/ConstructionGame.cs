using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace StockGame
{
    /// <summary>
    /// 공사장 일용직 (하루 플레이 상세 설계 3장). 옆에서 본 공사장 길을 따라 자재를 나른다.
    /// 자재 더미에서 1~3포대를 골라 지고 작업 지점까지 걷는다. 2포대 이상이면 중간에 휘청이고,
    /// 왕복하는 표시가 초록 구간에 있을 때 버티기(Space)를 눌러야 한다. 놓치면 짐을 떨어뜨리고 빈손으로 돌아간다.
    /// 현장 체력은 지는 양만큼 줄고 자재 더미에서 쉬는 동안 회복된다. 사고·배상·부상 없음.
    ///
    /// 글자: c_title, c_howto, c_info, c_time, c_stats, c_hint, c_stamina, c_delivered, load_label1~3, r_bags, r_base, r_bonus, r_total, r_note
    /// 값: c_time_frac, c_stamina_frac / 색: c_time_color, c_stamina_color
    /// 참거짓: intro, playing, result, at_pile, wobble, can_load1~3, r_has_garnish
    /// 행동: start, back, done, quit, load1~3, hold
    /// </summary>
    public class ConstructionGame : UISource
    {
        [Header("움직이는 그림 (빌더가 연결)")]
        public RectTransform worker;
        public Image workerImage;
        public GameObject bag2, bag3;
        public RectTransform wobbleZone, wobbleMarker;
        public RectTransform puff;
        [Header("길 (화면 좌표, 왼쪽 위 기준)")]
        public float pathLeft = 360, pathRight = 1450, groundY = 975;

        enum Phase { Intro, Playing, Result }
        enum Step { AtPile, Carry, Wobble, Stunned, Return }

        Phase phase;
        Step step;
        float elapsed, stamina, pos, wobbleT, zoneCenter, zoneWidth, stunT, puffT;
        int load, delivered, dropped, trips, wobbleIdx;
        readonly List<float> wobbleAt = new List<float>();
        long resultBase, resultBonus, resultGarnish;
        bool quitting;
        string hint;
        float hintTimer;
        readonly System.Random rng = new System.Random();

        ConstructionJobCfg C { get { var c = GameConfig.Instance; return c != null ? c.job.construction : new ConstructionJobCfg(); } }

        static float At(List<float> l, int i, float def) { return l != null && i >= 0 && i < l.Count ? l[i] : def; }
        static int At(List<int> l, int i, int def) { return l != null && i >= 0 && i < l.Count ? l[i] : def; }

        float Walk(int n) { return Mathf.Max(0.3f, At(C.walkSeconds, n - 1, 3f + n)); }
        float Cost(int n) { return At(C.staminaCost, n - 1, 15f * n); }
        int WobbleCount(int n) { return At(C.wobbleCount, n - 1, n - 1); }
        float Zone(int n) { return Mathf.Clamp(At(C.wobbleZone, n - 1, 0.3f), 0.05f, 0.9f); }
        long Bonus { get { return Math.Min(C.bonusCap, delivered * C.bagBonus); } }

        public void Begin()
        {
            phase = Phase.Intro;
            quitting = false;
            ResetRun();
        }

        void ResetRun()
        {
            elapsed = 0; pos = 0; load = 0; delivered = dropped = trips = 0;
            stamina = C.staminaMax;
            step = Step.AtPile;
            hint = null; hintTimer = 0; puffT = 0;
            wobbleAt.Clear();
            UpdateVisuals();
        }

        void Hint(string t, float sec = 1.8f) { hint = t; hintTimer = sec; }

        void Update()
        {
            UpdateVisuals();
            if (phase != Phase.Playing || GameRoot.I == null || GameRoot.I.HasModal) return;
            Tick(Time.unscaledDeltaTime);
        }

        /// <summary>시간 진행 (테스트에서 직접 부를 수 있게 공개).</summary>
        public void Tick(float dt)
        {
            if (phase != Phase.Playing) return;
            var cfg = C;
            elapsed += dt;
            if (hintTimer > 0) hintTimer -= dt;
            if (puffT > 0) puffT -= dt;
            switch (step)
            {
                case Step.AtPile:
                    stamina = Mathf.Min(cfg.staminaMax, stamina + cfg.staminaRegen * dt);
                    break;
                case Step.Carry:
                    pos += dt / Walk(load);
                    if (wobbleIdx < wobbleAt.Count && pos >= wobbleAt[wobbleIdx])
                    {
                        pos = wobbleAt[wobbleIdx];
                        step = Step.Wobble;
                        wobbleT = 0;
                        SoundManager.Play("job_construction_warn");   // 휘청임 막대가 나타나는 순간 (화면 표시와 함께)
                        zoneWidth = Zone(load);
                        zoneCenter = Mathf.Lerp(0.25f + zoneWidth / 2f, 0.85f - zoneWidth / 2f, (float)rng.NextDouble());
                    }
                    else if (pos >= 1f)
                    {
                        pos = 1f;
                        delivered += load;
                        trips++;
                        SoundManager.Play("ui_success");
                        Hint(load + "포대 내려놓기! +" + Fmt.Won(load * cfg.bagBonus) + (delivered * cfg.bagBonus >= cfg.bonusCap ? " (보너스 상한)" : ""));
                        puffT = 0.6f;
                        load = 0;
                        step = Step.Return;
                    }
                    break;
                case Step.Wobble:
                    wobbleT += dt;
                    if (wobbleT >= Mathf.Max(0.2f, cfg.wobbleSweepSeconds) * Mathf.Max(1, cfg.wobbleMaxSweeps)) Drop("버티지 못하고 떨어뜨렸어요…");
                    break;
                case Step.Stunned:
                    stunT -= dt;
                    if (stunT <= 0) step = Step.Return;
                    break;
                case Step.Return:
                    pos -= dt / Mathf.Max(0.2f, cfg.returnSeconds);
                    if (pos <= 0) { pos = 0; step = Step.AtPile; }
                    break;
            }
            if (elapsed >= cfg.durationSeconds) Finish(true);
        }

        /// <summary>왕복 표시의 현재 위치 0~1.</summary>
        public float MarkerPos { get { return Mathf.PingPong(wobbleT / Mathf.Max(0.2f, C.wobbleSweepSeconds), 1f); } }

        public void ChooseLoad(int n)
        {
            if (phase != Phase.Playing || step != Step.AtPile) return;
            n = Mathf.Clamp(n, 1, 3);
            if (stamina + 0.001f < Cost(n)) { Hint("숨이 차요. 자재 더미에서 잠깐 쉬어요."); return; }
            stamina -= Cost(n);
            load = n;
            pos = 0;
            wobbleAt.Clear();
            wobbleIdx = 0;
            int k = WobbleCount(n);
            for (int i = 0; i < k; i++)
            {
                float p = (i + 1f) / (k + 1f) + Mathf.Lerp(-0.07f, 0.07f, (float)rng.NextDouble());
                wobbleAt.Add(Mathf.Clamp(p, 0.15f, 0.88f));
            }
            step = Step.Carry;
        }

        public void Hold()
        {
            if (phase != Phase.Playing || step != Step.Wobble) return;
            if (Mathf.Abs(MarkerPos - zoneCenter) <= zoneWidth / 2f)
            {
                wobbleIdx++;
                step = Step.Carry;
                SoundManager.Play("ui_success");
                Hint("버텼다!", 1.0f);
            }
            else Drop("타이밍이 어긋나 떨어뜨렸어요…");
        }

        void Drop(string msg)
        {
            dropped += load;
            load = 0;
            SoundManager.Play("job_wrong");
            step = Step.Stunned;
            stunT = C.dropStunSeconds;
            puffT = 0.8f;
            Hint(msg);
        }

        void Finish(bool finished)
        {
            phase = Phase.Result;
            quitting = !finished;
            var cfg = C;
            resultBase = finished ? cfg.basePay : 0;
            resultBonus = finished ? Bonus : 0;
            resultGarnish = Game.I.CompleteJob(resultBase + resultBonus, "construction", finished, resultBonus, cfg.bonusCap, dropped > 0 ? "drop" : null);
        }

        void UpdateVisuals()
        {
            if (worker == null) return;
            float x = Mathf.Lerp(pathLeft, pathRight, Mathf.Clamp01(pos));
            bool moving = phase == Phase.Playing && (step == Step.Carry || step == Step.Return);
            float bob = moving ? Mathf.Abs(Mathf.Sin(Time.unscaledTime * 9f)) * 10f : 0f;
            worker.anchoredPosition = new Vector2(x, -groundY + bob);
            bool carrying = load > 0 && (step == Step.Carry || step == Step.Wobble);
            float tilt = step == Step.Wobble ? Mathf.Sin(Time.unscaledTime * 14f) * 7f : (step == Step.Stunned ? -10f : 0f);
            worker.localEulerAngles = new Vector3(0, 0, tilt);
            worker.localScale = new Vector3(step == Step.Return ? -1 : 1, 1, 1);
            var cfg = C;
            if (workerImage != null)
            {
                var s = carrying || cfg.workerEmpty == null ? cfg.worker : cfg.workerEmpty;
                if (s != null && workerImage.sprite != s) workerImage.sprite = s;
            }
            if (bag2 != null) bag2.SetActive(carrying && load >= 2);
            if (bag3 != null) bag3.SetActive(carrying && load >= 3);
            if (wobbleZone != null)
            {
                wobbleZone.anchorMin = new Vector2(zoneCenter - zoneWidth / 2f, 0);
                wobbleZone.anchorMax = new Vector2(zoneCenter + zoneWidth / 2f, 1);
                wobbleZone.offsetMin = wobbleZone.offsetMax = Vector2.zero;
            }
            if (wobbleMarker != null)
            {
                float m = MarkerPos;
                wobbleMarker.anchorMin = new Vector2(m, 0); wobbleMarker.anchorMax = new Vector2(m, 1);
                wobbleMarker.anchoredPosition = Vector2.zero;
            }
            if (puff != null)
            {
                puff.gameObject.SetActive(puffT > 0);
                puff.anchoredPosition = new Vector2(x + 60, -groundY + 120);
            }
        }

        // ───────────────────────── UISource ─────────────────────────

        string LoadLabel(int n)
        {
            var cfg = C;
            return n + "포대 지기  ·  +" + Fmt.Won(n * cfg.bagBonus) + "\n체력 " + Cost(n).ToString("0") + (WobbleCount(n) > 0 ? " · 휘청 " + WobbleCount(n) + "번" : " · 안전");
        }

        public override string Text(string key, Ctx c)
        {
            var cfg = C;
            switch (key)
            {
                case "c_title": return cfg.name;
                case "c_howto": return cfg.howto;
                case "c_info": return "제한 " + cfg.durationSeconds.ToString("0") + "초 · 기본급 " + Fmt.Won(cfg.basePay) + " · 포대당 +" + Fmt.Won(cfg.bagBonus) + " (보너스 최대 " + Fmt.Won(cfg.bonusCap) + ") · 컨디션 −" + cfg.conditionCost.ToString("0") + "\n오늘 밤 거래 때 많이 피곤할 수 있어요. 식사를 챙기세요.";
                case "c_time": return "남은 시간 " + Mathf.CeilToInt(Mathf.Max(0, cfg.durationSeconds - elapsed)) + "초";
                case "c_stats": return "나른 자재 " + delivered + "포대 · 떨어뜨림 " + dropped + " · 보너스 " + Fmt.Won(Bonus);
                case "c_stamina": return "현장 체력 " + Mathf.FloorToInt(stamina) + " / " + cfg.staminaMax.ToString("0");
                case "c_delivered": return delivered + "포대";
                case "c_hint":
                    if (hintTimer > 0 && !string.IsNullOrEmpty(hint)) return hint;
                    switch (step)
                    {
                        case Step.AtPile: return stamina + 0.001f < Cost(1) ? "숨 고르는 중… 체력이 차면 다시 질 수 있어요." : "몇 포대를 질지 고르세요. 숫자키 1·2·3으로도 고를 수 있어요.";
                        case Step.Carry: return "작업 지점까지 걷는 중…";
                        case Step.Wobble: return "휘청! 표시가 초록 구간에 들어오면 「버티기」 (Space)";
                        case Step.Stunned: return "앗… 자재를 다시 가지러 가요.";
                        default: return "자재 더미로 돌아가는 중…";
                    }
                case "load_label1": return LoadLabel(1);
                case "load_label2": return LoadLabel(2);
                case "load_label3": return LoadLabel(3);
                case "r_bags": return "내려놓은 자재 " + delivered + "포대 · 떨어뜨림 " + dropped + "포대 · " + trips + "번 왕복";
                case "r_base": return Fmt.Won(resultBase);
                case "r_bonus": return Fmt.Won(resultBonus);
                case "r_total": return Fmt.Won(resultBase + resultBonus - resultGarnish) + (resultGarnish > 0 ? " (연체 상환 " + Fmt.Won(resultGarnish) + ")" : "");
                case "r_note": return quitting ? "중간에 그만둬서 오늘 알바 수입은 없어요." : "수고했어요. 몸이 꽤 무거워요. 오늘 저녁은 꼭 챙겨 먹어요.";
            }
            return null;
        }

        public override float Value(string key, Ctx c)
        {
            if (key == "c_time_frac") return Mathf.Clamp01(1f - elapsed / Mathf.Max(1f, C.durationSeconds));
            if (key == "c_stamina_frac") return Mathf.Clamp01(stamina / Mathf.Max(1f, C.staminaMax));
            return 0;
        }

        public override string ColorKey(string key, Ctx c)
        {
            if (key == "c_time_color") return Value("c_time_frac", c) > 0.2f ? "accent" : "warning";
            if (key == "c_stamina_color") return stamina >= Cost(2) ? "mint" : (stamina >= Cost(1) ? "warning" : "danger");
            return null;
        }

        public override bool Flag(string key, Ctx c)
        {
            switch (key)
            {
                case "intro": return phase == Phase.Intro;
                case "playing": return phase == Phase.Playing;
                case "result": return phase == Phase.Result;
                case "at_pile": return phase == Phase.Playing && step == Step.AtPile;
                case "wobble": return phase == Phase.Playing && step == Step.Wobble;
                case "can_load1": return phase == Phase.Playing && step == Step.AtPile && stamina + 0.001f >= Cost(1);
                case "can_load2": return phase == Phase.Playing && step == Step.AtPile && stamina + 0.001f >= Cost(2);
                case "can_load3": return phase == Phase.Playing && step == Step.AtPile && stamina + 0.001f >= Cost(3);
                case "r_has_garnish": return resultGarnish > 0;
            }
            return false;
        }

        public override void Act(string action, Ctx c)
        {
            switch (action)
            {
                case "start":
                    if (phase != Phase.Intro) break;
                    ResetRun();
                    phase = Phase.Playing;
                    Game.I.MarkJobStart();
                    break;
                case "back": if (phase == Phase.Intro) GameRoot.I.Go(ScreenId.Home); break;
                case "done": GameRoot.I.AfterJob(); break;
                case "load1": ChooseLoad(1); break;
                case "load2": ChooseLoad(2); break;
                case "load3": ChooseLoad(3); break;
                case "hold": Hold(); break;
                case "quit":
                    if (phase != Phase.Playing) break;
                    GameRoot.I.Confirm("근무 그만두기", "지금 그만두면 오늘 알바 수입은 0원이고, 오늘 근무 기회도 끝나요. 그만둘까요?", "그만두기", () => Finish(false));
                    break;
            }
        }
    }
}
