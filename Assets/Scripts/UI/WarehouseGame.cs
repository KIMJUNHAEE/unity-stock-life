using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StockGame
{
    /// <summary>
    /// 물류센터 (알바 7종 및 주간 선택 설계 2장). 컨베이어 위 상자를 A·B·C 구역 수레로 끌어다 놓는다.
    /// 상자와 구역은 글자·기호·색을 함께 쓴다. 첫 상자 2초, 간격 2.5초, 처음 10초는 느리게, 동시에 최대 4개, 25개까지만 나온다.
    /// 맞는 구역 +2,000원(상한 50,000원), 다른 구역·끝까지 지나감은 0원. 틀린 상자는 결과만 보이고 바로 치운다.
    ///
    /// 글자: w_title, w_howto, w_info, w_time, w_stats, w_hint, w_zone:i, r_boxes, r_base, r_bonus, r_total, r_note
    /// 값: w_time_frac / 색: w_time_color, w_zone_color:i / 참거짓: intro, playing, result, r_has_garnish / 행동: start, back, done, quit
    /// </summary>
    public class WarehouseGame : UISource
    {
        public static readonly string[] ZoneLetters = { "A", "B", "C" };
        public static readonly string[] ZoneSymbols = { "★", "●", "▲" };
        public static readonly string[] ZoneColors = { "#FFB3C1", "#9FD0FF", "#A8E6BE" };

        [Header("빌더가 연결")]
        public RectTransform boxLayer;
        public RectTransform[] carts = new RectTransform[3];
        public RectTransform beltStart, beltEnd;
        public GameObject boxTemplate;

        enum Phase { Intro, Playing, Result }

        public class Box
        {
            public int Zone;
            public float T;
            public bool Dragging, Done;
            public RectTransform Rt;
        }

        Phase phase;
        readonly List<Box> boxes = new List<Box>();
        int spawned, sorted, wrongZone, missed;
        float elapsed, nextSpawn, flashT;
        bool quitting;
        long resultBase, resultBonus, resultGarnish;
        string hint;
        readonly System.Random rng = new System.Random();

        WarehouseJobCfg C { get { var c = GameConfig.Instance; return c != null ? c.job.warehouse : new WarehouseJobCfg(); } }
        long Bonus { get { return Math.Min(C.bonusCap, sorted * C.boxBonus); } }

        public void Begin() { phase = Phase.Intro; quitting = false; ResetRun(); }

        void ResetRun()
        {
            foreach (var b in boxes) if (b.Rt != null) Destroy(b.Rt.gameObject);
            boxes.Clear();
            elapsed = 0; spawned = sorted = wrongZone = missed = 0; hint = null; flashT = 0;
            nextSpawn = C.firstBoxSeconds;
        }

        void Update()
        {
            if (phase != Phase.Playing || GameRoot.I == null || GameRoot.I.HasModal) return;
            Tick(Mathf.Min(Time.unscaledDeltaTime, 0.1f));
        }

        int ActiveCount { get { int n = 0; foreach (var b in boxes) if (!b.Done) n++; return n; } }

        public void Tick(float dt)
        {
            if (phase != Phase.Playing) return;
            var cfg = C;
            elapsed += dt;
            if (flashT > 0) flashT -= dt;
            if (spawned < cfg.maxBoxes && elapsed >= nextSpawn && ActiveCount < Mathf.Max(1, cfg.maxOnBelt))
            {
                Spawn();
                nextSpawn = elapsed + Mathf.Max(0.5f, cfg.spawnInterval);
            }
            float speed = (elapsed < cfg.slowSeconds ? cfg.slowSpeedMult : 1f) / Mathf.Max(1f, cfg.travelSeconds);
            foreach (var b in boxes)
            {
                if (b.Done || b.Dragging) continue;
                b.T += dt * speed;
                if (b.T >= 1f) { b.Done = true; missed++; Remove(b, "상자 하나가 끝까지 지나갔어요."); }
                else Place(b);
            }
            boxes.RemoveAll(b => b.Done && b.Rt == null);
            if (elapsed >= cfg.durationSeconds || (spawned >= cfg.maxBoxes && ActiveCount == 0)) Finish(true);
        }

        void Spawn()
        {
            var b = new Box { Zone = rng.Next(3), T = 0 };
            spawned++;
            if (boxTemplate != null && boxLayer != null)
            {
                var go = Instantiate(boxTemplate, boxLayer);
                go.name = "Box_" + spawned;
                go.SetActive(true);
                b.Rt = (RectTransform)go.transform;
                var label = go.transform.Find("Label");
                if (label != null) { var t = label.GetComponent<Text>(); if (t != null) t.text = ZoneLetters[b.Zone] + " " + ZoneSymbols[b.Zone]; }
                var sticker = go.transform.Find("Sticker");
                if (sticker != null) { var im = sticker.GetComponent<Image>(); Color col; if (im != null && ColorUtility.TryParseHtmlString(ZoneColors[b.Zone], out col)) im.color = col; }
                var drag = go.GetComponent<WarehouseBox>() ?? go.AddComponent<WarehouseBox>();
                drag.game = this; drag.box = b;
            }
            boxes.Add(b);
            Place(b);
        }

        void Place(Box b)
        {
            if (b.Rt == null || beltStart == null || beltEnd == null) return;
            b.Rt.anchoredPosition = Vector2.Lerp(beltStart.anchoredPosition, beltEnd.anchoredPosition, b.T);
        }

        void Remove(Box b, string msg)
        {
            if (b.Rt != null) { Destroy(b.Rt.gameObject); b.Rt = null; }
            if (!string.IsNullOrEmpty(msg)) { hint = msg; flashT = 1.2f; }
        }

        /// <summary>상자를 구역에 놓는다 (드래그 끝 또는 테스트). zone -1 = 아무 데도 아님(컨베이어로 돌아감).</summary>
        public void Drop(Box b, int zone)
        {
            if (phase != Phase.Playing || b == null || b.Done) return;
            b.Dragging = false;
            if (zone < 0) { Place(b); return; }
            b.Done = true;
            SoundManager.Play(zone == b.Zone ? "job_warehouse_drop" : "job_wrong");
            if (zone == b.Zone) { sorted++; Remove(b, ZoneLetters[zone] + " 구역 정확! +" + Fmt.Won(C.boxBonus)); }
            else { wrongZone++; Remove(b, "앗, 그 상자는 " + ZoneLetters[b.Zone] + " 구역이었어요."); }
        }

        public void BeginDrag(Box b) { if (phase == Phase.Playing && b != null && !b.Done) b.Dragging = true; }

        public int ZoneAt(Vector2 screenPos, Camera cam)
        {
            for (int i = 0; i < carts.Length; i++)
                if (carts[i] != null && RectTransformUtility.RectangleContainsScreenPoint(carts[i], screenPos, cam)) return i;
            return -1;
        }

        void Finish(bool finished)
        {
            if (phase != Phase.Playing) return;
            phase = Phase.Result;
            quitting = !finished;
            foreach (var b in boxes) Remove(b, null);
            boxes.Clear();
            var cfg = C;
            resultBase = finished ? cfg.basePay : 0;
            resultBonus = finished ? Bonus : 0;
            resultGarnish = Game.I.CompleteJob(resultBase + resultBonus, "warehouse", finished, resultBonus, cfg.bonusCap, wrongZone > 0 ? "missort" : null);
        }

        static int Idx(string key) { int i; return int.TryParse(key.Substring(key.IndexOf(':') + 1), out i) && i >= 0 && i < 3 ? i : -1; }

        public override string Text(string key, Ctx c)
        {
            var cfg = C;
            if (key.StartsWith("w_zone:")) { int i = Idx(key); return i >= 0 ? ZoneLetters[i] + " " + ZoneSymbols[i] + " 구역" : ""; }
            switch (key)
            {
                case "w_title": return cfg.name;
                case "w_howto": return cfg.howto;
                case "w_info": return "제한 " + cfg.durationSeconds.ToString("0") + "초 · 기본급 " + Fmt.Won(cfg.basePay) + " · 상자당 +" + Fmt.Won(cfg.boxBonus) + " (보너스 최대 " + Fmt.Won(cfg.bonusCap) + ", " + cfg.maxBoxes + "개) · 컨디션 −" + cfg.conditionCost.ToString("0");
                case "w_time": return "남은 시간 " + Mathf.CeilToInt(Mathf.Max(0, cfg.durationSeconds - elapsed)) + "초";
                case "w_stats": return "정확 " + sorted + " · 다른 구역 " + wrongZone + " · 지나감 " + missed + " · 보너스 " + Fmt.Won(Bonus);
                case "w_hint":
                    if (flashT > 0 && !string.IsNullOrEmpty(hint)) return hint;
                    return elapsed < cfg.slowSeconds ? "상자를 끌어서 같은 글자·색의 수레에 놓으세요. 지금은 천천히 움직여요." : "상자를 끌어서 같은 글자·색의 수레에 놓으세요. (" + spawned + " / " + cfg.maxBoxes + "개 등장)";
                case "r_boxes": return "정확히 분류 " + sorted + "개 · 다른 구역 " + wrongZone + "개 · 지나감 " + missed + "개";
                case "r_base": return Fmt.Won(resultBase);
                case "r_bonus": return Fmt.Won(resultBonus);
                case "r_total": return Fmt.Won(resultBase + resultBonus - resultGarnish) + (resultGarnish > 0 ? " (연체 상환 " + Fmt.Won(resultGarnish) + ")" : "");
                case "r_note": return quitting ? "중간에 그만둬서 오늘 알바 수입은 없어요." : "수고했어요. 팔이 꽤 뻐근해요. 저녁은 꼭 챙겨 먹어요.";
            }
            return null;
        }

        public override float Value(string key, Ctx c)
        {
            if (key == "w_time_frac") return Mathf.Clamp01(1f - elapsed / Mathf.Max(1f, C.durationSeconds));
            return 0;
        }

        public override string ColorKey(string key, Ctx c)
        {
            if (key == "w_time_color") return Value("w_time_frac", c) > 0.2f ? "accent" : "warning";
            if (key.StartsWith("w_zone_color:")) { int i = Idx(key); return i >= 0 ? ZoneColors[i] : "#FFFFFF"; }
            return null;
        }

        public override bool Flag(string key, Ctx c)
        {
            switch (key)
            {
                case "intro": return phase == Phase.Intro;
                case "playing": return phase == Phase.Playing;
                case "result": return phase == Phase.Result;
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
                case "quit":
                    if (phase != Phase.Playing) break;
                    GameRoot.I.Confirm("근무 그만두기", "지금 그만두면 오늘 알바 수입은 0원이고, 오늘 근무 기회도 끝나요. 그만둘까요?", "그만두기", () => Finish(false));
                    break;
            }
        }

        // 테스트용
        public List<Box> ActiveBoxes { get { return boxes.FindAll(b => !b.Done); } }
        public int Sorted { get { return sorted; } }
    }

    /// <summary>물류센터 상자 끌기. 수레 위에서 놓으면 그 구역, 아니면 컨베이어로 돌아간다.</summary>
    public class WarehouseBox : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public WarehouseGame game;
        public WarehouseGame.Box box;

        public void OnBeginDrag(PointerEventData e)
        {
            if (game == null) return;
            game.BeginDrag(box);
            transform.SetAsLastSibling();
        }

        public void OnDrag(PointerEventData e)
        {
            if (game == null || box == null || !box.Dragging) return;
            var parent = (RectTransform)transform.parent;
            Vector2 local;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, e.position, e.pressEventCamera, out local))
            {
                var rt = (RectTransform)transform;
                // 부모가 왼쪽 위 기준이 아닐 수 있으므로 피벗 기준 좌표로 맞춘다
                rt.localPosition = new Vector3(local.x, local.y, 0);
            }
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (game == null || box == null || !box.Dragging) return;
            game.Drop(box, game.ZoneAt(e.position, e.pressEventCamera));
        }
    }
}
