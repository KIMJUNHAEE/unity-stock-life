using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace StockGame
{
    /// <summary>
    /// 배달 알바 (하루 플레이 상세 설계 3장). 4×3 교차로 지도, 목적지 3곳, 최대 6건 주문.
    /// 교차로를 눌러 이웃 교차로로 이동, 가게를 지나면 대기 주문을 싣고 목적지에 닿으면 실은 주문을 배달한다.
    /// 정시 +10,000 · 지연 +5,000 · 미완료 0, 보너스 상한 60,000. 사고·배상·추가 부채 없음.
    /// 지도(도로·교차로·건물·공사 표시·배달원)는 map 아래에 실행 중에 만든다.
    ///
    /// 글자: d_time, d_stats, d_title, d_howto, d_info, o_dest, o_time, o_state, r_orders, r_base, r_bonus, r_total, r_note, d_hint
    /// 값: d_time_frac / 색: d_time_color, o_color / 참거짓: intro, playing, result, r_has_garnish
    /// 목록: orders / 행동: start, back, done, quit
    /// </summary>
    public class DeliveryGame : UISource
    {
        public RectTransform map;

        enum Phase { Intro, Playing, Result }
        enum OrderState { Waiting, Carried, OnTime, Late }

        class Order
        {
            public int Dest;          // 0 아파트 · 1 사무실 · 2 주택
            public float Spawn, Deadline;
            public OrderState State = OrderState.Waiting;
            public bool Visible;
        }

        const int Cols = 4, Rows = 3;
        const int StoreNode = 4;
        static readonly int[] DestNodes = { 3, 11, 9 };
        static readonly string[] DestNames = { "아파트", "사무실", "주택" };

        Phase phase;
        float elapsed;
        readonly List<Order> orders = new List<Order>();
        readonly List<int> visibleOrders = new List<int>();
        readonly HashSet<long> slowRoads = new HashSet<long>();
        int at = StoreNode, moveTo = -1, queued = -1;
        float moveT, moveDur;
        long bonus;
        int onTime, late;
        long resultBase, resultBonus, resultGarnish;
        bool quitting;
        string hint;
        float hintTimer;
        readonly System.Random rng = new System.Random();

        // 지도 오브젝트
        bool built;
        readonly Dictionary<long, Image> roads = new Dictionary<long, Image>();
        readonly Dictionary<long, GameObject> cones = new Dictionary<long, GameObject>();
        readonly List<Button> nodeButtons = new List<Button>();
        readonly List<Image> nodeRings = new List<Image>();
        RectTransform rider;

        GameState S { get { return Game.I != null ? Game.I.S : null; } }
        DeliveryJobCfg C { get { var c = GameConfig.Instance; return c != null ? c.job.delivery : new DeliveryJobCfg(); } }

        static long Key(int a, int b) { return a < b ? ((long)a << 16) | (uint)b : ((long)b << 16) | (uint)a; }

        Vector2 NodePos(int n)
        {
            var size = map != null ? map.rect.size : new Vector2(1240, 900);
            float mx = size.x * 0.11f, my = size.y * 0.13f;
            float x = mx + (size.x - 2 * mx) * (n % Cols) / (Cols - 1f);
            float y = my + (size.y - 2 * my) * (n / Cols) / (Rows - 1f);
            return new Vector2(x, -y);
        }

        static IEnumerable<int> Neighbors(int n)
        {
            int c = n % Cols, r = n / Cols;
            if (c > 0) yield return n - 1;
            if (c < Cols - 1) yield return n + 1;
            if (r > 0) yield return n - Cols;
            if (r < Rows - 1) yield return n + Cols;
        }

        static bool Adjacent(int a, int b) { foreach (var n in Neighbors(a)) if (n == b) return true; return false; }

        public void Begin()
        {
            phase = Phase.Intro;
            quitting = false;
            BuildMap();
            ResetRun();
        }

        void ResetRun()
        {
            elapsed = 0; bonus = 0; onTime = late = 0;
            at = StoreNode; moveTo = queued = -1; moveT = 0;
            hint = null; hintTimer = 0;
            orders.Clear();
            var cfg = C;
            int n = Mathf.Min(6, cfg.orderSpawnTimes.Count);
            int[] counts = new int[3];
            for (int i = 0; i < n; i++)
            {
                int dest = rng.Next(3);
                if (i == 2 && counts[dest] == 2) dest = (dest + 1) % 3;   // 첫 세 건이 한곳에 몰리지 않게
                counts[dest]++;
                float spawn = cfg.orderSpawnTimes[i];
                float dl = spawn + Mathf.Lerp(cfg.orderDeadline.x, cfg.orderDeadline.y, (float)rng.NextDouble());
                orders.Add(new Order { Dest = dest, Spawn = spawn, Deadline = dl });
            }
            slowRoads.Clear();
            var all = new List<long>(roads.Keys);
            int want = Mathf.Clamp(cfg.obstacleCount, 0, all.Count);
            int guard = 0;
            while (slowRoads.Count < want && guard++ < 200)
            {
                var k = all[rng.Next(all.Count)];
                int a = (int)(k >> 16), b = (int)(k & 0xffff);
                if (a == StoreNode || b == StoreNode) continue;   // 가게 바로 옆 길은 막지 않는다
                slowRoads.Add(k);
            }
            Tick(0);
        }

        // ───────────────────────── 지도 만들기 ─────────────────────────

        void BuildMap()
        {
            if (built || map == null) return;
            built = true;
            var cfg = C;
            var ground = NewImage("Ground", map, cfg.ground, new Color(0.86f, 0.94f, 0.86f));
            Stretch(ground.rectTransform);

            Sprite rounded = null;
            foreach (var im in GetComponentsInChildren<Image>(true)) if (im.sprite != null && im.sprite.name == "Rounded") { rounded = im.sprite; break; }
            for (int n = 0; n < Cols * Rows; n++)
                foreach (var m in Neighbors(n))
                {
                    if (m < n) continue;
                    var a = NodePos(n); var b = NodePos(m);
                    var img = NewImage("Road_" + n + "_" + m, map, null, new Color(0.80f, 0.82f, 0.88f));
                    var rt = img.rectTransform;
                    Vector2 mid = (a + b) / 2f;
                    bool horiz = Mathf.Abs(a.y - b.y) < 1f;
                    float len = (b - a).magnitude + 44f;
                    rt.sizeDelta = horiz ? new Vector2(len, 44) : new Vector2(44, len);
                    rt.anchoredPosition = mid;
                    roads[Key(n, m)] = img;
                    var cone = NewImage("Cone", rt, cfg.cone, new Color(1f, 0.6f, 0.3f));
                    cone.rectTransform.sizeDelta = new Vector2(64, 64);
                    cone.rectTransform.anchoredPosition = Vector2.zero;
                    cone.preserveAspect = true;
                    cones[Key(n, m)] = cone.gameObject;
                }

            // 건물: 교차로 왼쪽 위 블록 모서리에 둔다 (도로를 가리지 않게)
            AddBuilding("Store", StoreNode, cfg.store, "가게");
            for (int i = 0; i < 3; i++) AddBuilding("Dest_" + i, DestNodes[i], i == 0 ? cfg.apartment : i == 1 ? cfg.office : cfg.house, DestNames[i]);

            for (int n = 0; n < Cols * Rows; n++)
            {
                var ring = NewImage("Node_" + n, map, rounded, new Color(1, 1, 1, 0.9f));
                ring.type = Image.Type.Sliced;
                ring.rectTransform.sizeDelta = new Vector2(58, 58);
                ring.rectTransform.anchoredPosition = NodePos(n);
                ring.raycastTarget = true;
                var btn = ring.gameObject.AddComponent<Button>();
                int idx = n;
                btn.onClick.AddListener(() => ClickNode(idx));
                nodeButtons.Add(btn);
                nodeRings.Add(ring);
            }

            var r = NewImage("Rider", map, cfg.rider, new Color(0.4f, 0.75f, 0.7f));
            r.preserveAspect = true;
            r.raycastTarget = false;
            rider = r.rectTransform;
            rider.sizeDelta = new Vector2(110, 110);
        }

        void AddBuilding(string name, int node, Sprite s, string label)
        {
            var img = NewImage(name, map, s, new Color(0.95f, 0.85f, 0.75f));
            img.preserveAspect = true;
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.sizeDelta = new Vector2(150, 150);
            // 교차로에서 지도 안쪽 블록으로 비켜 놓아 도로를 가리지 않게 한다
            int c = node % Cols, r = node / Cols;
            float dx = c == Cols - 1 ? -118 : 118;
            float dy = r == 0 ? -110 : 118;
            rt.anchoredPosition = NodePos(node) + new Vector2(dx, dy);
            var tgo = new GameObject("Label", typeof(RectTransform));
            tgo.transform.SetParent(rt, false);
            var t = tgo.AddComponent<Text>();
            t.text = label;
            t.font = FindFont();
            t.fontSize = 22;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = new Color(0.18f, 0.24f, 0.32f);
            var tr = (RectTransform)tgo.transform;
            tr.anchorMin = new Vector2(0, 0); tr.anchorMax = new Vector2(1, 0);
            tr.pivot = new Vector2(0.5f, 1);
            tr.sizeDelta = new Vector2(0, 30);
            tr.anchoredPosition = new Vector2(0, 4);
            var outline = tgo.AddComponent<Outline>();
            outline.effectColor = new Color(1, 1, 1, 0.9f);
            outline.effectDistance = new Vector2(2, -2);
        }

        Font FindFont()
        {
            var any = GetComponentInChildren<Text>(true);
            return any != null ? any.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        static Image NewImage(string name, Transform parent, Sprite s, Color fallback)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            var img = go.AddComponent<Image>();
            img.sprite = s;
            img.color = s != null ? Color.white : fallback;
            img.raycastTarget = false;
            return img;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        // ───────────────────────── 진행 ─────────────────────────

        void ClickNode(int n)
        {
            if (phase != Phase.Playing || GameRoot.I.HasModal) return;
            if (moveTo >= 0)
            {
                if (Adjacent(moveTo, n) && n != moveTo) queued = n;
                return;
            }
            if (!Adjacent(at, n)) { Hint("바로 옆 교차로만 고를 수 있어요."); return; }
            StartMove(n);
        }

        void StartMove(int n)
        {
            moveTo = n;
            moveT = 0;
            moveDur = slowRoads.Contains(Key(at, n)) ? C.slowSegmentSeconds : C.segmentSeconds;
        }

        void Hint(string t) { hint = t; hintTimer = 1.8f; }

        void Update()
        {
            visibleOrders.Clear();
            for (int i = 0; i < orders.Count; i++) if (orders[i].Visible) visibleOrders.Add(i);
            UpdateMapVisuals();
            if (phase != Phase.Playing || GameRoot.I.HasModal) return;
            float dt = Time.unscaledDeltaTime;
            Tick(dt);
        }

        void Tick(float dt)
        {
            elapsed += dt;
            if (hintTimer > 0) hintTimer -= dt;
            foreach (var o in orders) if (!o.Visible && elapsed >= o.Spawn) o.Visible = true;
            if (moveTo >= 0)
            {
                moveT += dt / Mathf.Max(0.05f, moveDur);
                if (moveT >= 1f)
                {
                    at = moveTo; moveTo = -1;
                    Arrive(at);
                    if (queued >= 0 && Adjacent(at, queued)) { int q = queued; queued = -1; StartMove(q); }
                    else queued = -1;
                }
            }
            else if (phase == Phase.Playing && at == StoreNode) Arrive(at);
            if (phase == Phase.Playing && elapsed >= C.durationSeconds) Finish(true);
        }

        void Arrive(int n)
        {
            if (n == StoreNode)
            {
                int picked = 0;
                foreach (var o in orders) if (o.Visible && o.State == OrderState.Waiting) { o.State = OrderState.Carried; picked++; }
                if (picked > 0 && phase == Phase.Playing && elapsed > 0.5f) Hint("새 주문 " + picked + "건을 실었어요.");
                return;
            }
            int dest = Array.IndexOf(DestNodes, n);
            if (dest < 0) return;
            int done = 0;
            foreach (var o in orders)
            {
                if (o.Dest != dest || o.State != OrderState.Carried) continue;
                if (elapsed <= o.Deadline) { o.State = OrderState.OnTime; onTime++; bonus += C.onTimeBonus; }
                else { o.State = OrderState.Late; late++; bonus += C.lateBonus; }
                done++;
            }
            if (done > 0) { SoundManager.Play("job_delivery_arrive"); Hint(DestNames[dest] + "에 " + done + "건 배달!"); }   // 정시·지각은 글과 표시로 구분
        }

        void Finish(bool finished)
        {
            phase = Phase.Result;
            quitting = !finished;
            var cfg = C;
            resultBase = finished ? cfg.basePay : 0;
            resultBonus = finished ? Math.Max(0, Math.Min(cfg.bonusCap, bonus)) : 0;
            resultGarnish = Game.I.CompleteJob(resultBase + resultBonus, "delivery", finished, resultBonus, cfg.bonusCap, late > 0 ? "late" : null);
        }

        void UpdateMapVisuals()
        {
            if (!built) return;
            foreach (var kv in roads)
            {
                bool slow = slowRoads.Contains(kv.Key);
                kv.Value.color = slow ? new Color(0.93f, 0.82f, 0.72f) : new Color(0.80f, 0.82f, 0.88f);
                cones[kv.Key].SetActive(slow);
            }
            for (int n = 0; n < nodeRings.Count; n++)
            {
                bool canGo = phase == Phase.Playing && (moveTo < 0 ? Adjacent(at, n) : (Adjacent(moveTo, n) && n != moveTo));
                bool queuedHere = n == queued;
                int dest = Array.IndexOf(DestNodes, n);
                bool target = false;
                if (dest >= 0) foreach (var o in orders) if (o.Dest == dest && o.State == OrderState.Carried) target = true;
                bool waiting = false;
                if (n == StoreNode) foreach (var o in orders) if (o.Visible && o.State == OrderState.Waiting) waiting = true;
                Color col = new Color(1, 1, 1, 0.75f);
                if (target) col = new Color(1f, 0.72f, 0.62f, 1f);          // 실은 주문의 목적지
                if (waiting) col = new Color(0.6f, 0.88f, 0.72f, 1f);       // 가게에 새 주문 대기
                if (canGo) col = new Color(0.55f, 0.82f, 0.95f, 1f);
                if (queuedHere) col = new Color(1f, 0.82f, 0.4f, 1f);
                nodeRings[n].color = col;
                nodeRings[n].rectTransform.sizeDelta = canGo || queuedHere || target || waiting ? new Vector2(68, 68) : new Vector2(48, 48);
            }
            Vector2 p = moveTo >= 0 ? Vector2.Lerp(NodePos(at), NodePos(moveTo), Mathf.Clamp01(moveT)) : NodePos(at);
            rider.anchoredPosition = p + new Vector2(0, 30);
            if (moveTo >= 0)
            {
                float dx = NodePos(moveTo).x - NodePos(at).x;
                if (Mathf.Abs(dx) > 1f) rider.localScale = new Vector3(dx > 0 ? 1 : -1, 1, 1);
            }
            rider.SetAsLastSibling();
        }

        Order OrderAt(Ctx c) { return c.Index >= 0 && c.Index < visibleOrders.Count ? orders[visibleOrders[c.Index]] : null; }

        // ───────────────────────── UISource ─────────────────────────

        public override string Text(string key, Ctx c)
        {
            var cfg = C;
            switch (key)
            {
                case "d_title": return cfg.name + " 알바";
                case "d_howto": return cfg.howto;
                case "d_info": return "제한 " + cfg.durationSeconds.ToString("0") + "초 · 기본급 " + Fmt.Won(cfg.basePay) + " · 정시 +" + Fmt.Won(cfg.onTimeBonus) + " · 지연 +" + Fmt.Won(cfg.lateBonus) + " (보너스 최대 " + Fmt.Won(cfg.bonusCap) + ") · 컨디션 −" + cfg.conditionCost.ToString("0");
                case "d_time": return "남은 시간 " + Mathf.CeilToInt(Mathf.Max(0, cfg.durationSeconds - elapsed)) + "초";
                case "d_stats": return "정시 " + onTime + " · 지연 " + late + " · 보너스 " + Fmt.Won(Math.Min(cfg.bonusCap, bonus));
                case "d_hint": return hintTimer > 0 ? hint : (moveTo >= 0 ? "이동 중… 다음 교차로를 미리 눌러 둘 수 있어요." : "파란 교차로를 눌러 이동해요. 분홍 = 실은 주문의 목적지, 초록 = 가게에 새 주문.");
                case "o_dest": { var o = OrderAt(c); return o != null ? DestNames[o.Dest] : ""; }
                case "o_time":
                    {
                        var o = OrderAt(c);
                        if (o == null) return "";
                        if (o.State == OrderState.OnTime) return "정시 배달";
                        if (o.State == OrderState.Late) return "지연 배달";
                        float left = o.Deadline - elapsed;
                        return left >= 0 ? "마감까지 " + Mathf.CeilToInt(left) + "초" : "마감 " + Mathf.CeilToInt(-left) + "초 지남";
                    }
                case "o_state":
                    {
                        var o = OrderAt(c);
                        if (o == null) return "";
                        switch (o.State)
                        {
                            case OrderState.Waiting: return "가게에서 대기";
                            case OrderState.Carried: return "싣고 가는 중";
                            case OrderState.OnTime: return "+" + Fmt.Won(cfg.onTimeBonus);
                            default: return "+" + Fmt.Won(cfg.lateBonus);
                        }
                    }
                case "r_orders": return "정시 " + onTime + "건 · 지연 " + late + "건 · 미완료 " + (orders.Count - onTime - late) + "건";
                case "r_base": return Fmt.Won(resultBase);
                case "r_bonus": return Fmt.Won(resultBonus);
                case "r_total": return Fmt.Won(resultBase + resultBonus - resultGarnish) + (resultGarnish > 0 ? " (연체 상환 " + Fmt.Won(resultGarnish) + ")" : "");
                case "r_note": return quitting ? "중간에 그만둬서 오늘 알바 수입은 없어요." : "수고했어요. 이제 저녁이에요.";
            }
            return null;
        }

        public override float Value(string key, Ctx c)
        {
            if (key == "d_time_frac") return Mathf.Clamp01(1f - elapsed / Mathf.Max(1f, C.durationSeconds));
            return 0;
        }

        public override string ColorKey(string key, Ctx c)
        {
            if (key == "d_time_color") return Value("d_time_frac", c) > 0.2f ? "accent" : "warning";
            if (key == "o_color")
            {
                var o = OrderAt(c);
                if (o == null) return null;
                if (o.State == OrderState.OnTime) return "mint";
                if (o.State == OrderState.Late) return "warning";
                return o.Deadline - elapsed < 8 ? "danger" : "text";
            }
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

        public override int Count(string list) { return list == "orders" ? visibleOrders.Count : 0; }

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
                case "quit":
                    if (phase != Phase.Playing) break;
                    GameRoot.I.Confirm("근무 그만두기", "지금 그만두면 오늘 알바 수입은 0원이고, 오늘 근무 기회도 끝나요. 그만둘까요?", "그만두기", () => Finish(false));
                    break;
            }
        }
    }
}
