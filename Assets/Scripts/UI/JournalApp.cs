using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace StockGame
{
    /// <summary>
    /// 투자일지 앱. 지난 날짜를 포함한 복기(그날 실제로 진행한 캔들·매매 위치·그 시점까지 공개된 글·실현/평가 손익)와
    /// 매매마다 이유 한 줄 메모. 결과로 판단을 채점하지 않고, 미래 정보·내부 확률은 보여 주지 않는다 (복기 규칙과 같음).
    /// 글자: jr_title, jr_summary, jr_empty, jr_day_label, jr_tab_label, jr_time, jr_text, jr_trade_text, jr_trade_note, jr_memo_target, jr_hint
    /// 참거짓: jr_day_selected, jr_tab_selected, jr_memo_open, jr_has_trades / 색: jr_color
    /// 목록: jr_days, jr_tabs, jr_events, jr_trades / 행동: jr_day, jr_tab, jr_memo, jr_memo_save, jr_memo_cancel
    /// </summary>
    public class JournalApp : UISource
    {
        [Tooltip("메모 입력칸 (자동 연결)")] public InputField memoInput;

        int day = -1;
        string symbol;
        int memoTrade = -1;   // S.Trades 안의 인덱스
        readonly List<int> days = new List<int>();
        readonly List<ReviewEntry> entries = new List<ReviewEntry>();
        readonly List<int> trades = new List<int>();

        GameState S { get { return Game.I.S; } }

        void OnEnable()
        {
            if (S == null) return;
            day = -1;
            memoTrade = -1;
        }

        void Update() { Rebuild(); }

        void Rebuild()
        {
            var g = Game.I;
            if (S == null) return;
            days.Clear();
            for (int d = S.Day; d >= 1; d--) days.Add(d);
            if (day < 1 || day > S.Day) day = LatestTradedDay();
            if (symbol == null || !S.Tradable.Contains(symbol)) symbol = FirstTradedSymbol(day);
            ReviewChartState.Symbol = symbol;
            ReviewChartState.Day = day;
            entries.Clear();
            if (symbol != null) entries.AddRange(g.ReviewEntries(symbol, day));
            trades.Clear();
            for (int i = 0; i < S.Trades.Count; i++) if (S.Trades[i].Day == day && S.Trades[i].CompanyId == symbol) trades.Add(i);
        }

        int LatestTradedDay()
        {
            return S.Trades.Count > 0 ? S.Trades[S.Trades.Count - 1].Day : S.Day;
        }

        string FirstTradedSymbol(int d)
        {
            foreach (var t in S.Trades) if (t.Day == d && S.Tradable.Contains(t.CompanyId)) return t.CompanyId;
            return S.Tradable.Count > 0 ? S.Tradable[0] : null;
        }

        DayRecord RecordOf(int d)
        {
            if (S.Today != null && S.Today.Day == d) return S.Today;
            foreach (var r in S.History) if (r.Day == d) return r;
            return null;
        }

        TradeRecord TradeAt(Ctx c) { return c.Index >= 0 && c.Index < trades.Count ? S.Trades[trades[c.Index]] : null; }

        public override string Text(string key, Ctx c)
        {
            var g = Game.I;
            if (S == null) return null;
            switch (key)
            {
                case "jr_title": return day + "일차 · " + (symbol != null ? Game.CompanyName(symbol) : "") + (day == S.Day && !S.Today.Settled ? "  (오늘, 진행 중)" : "");
                case "jr_summary": return symbol != null ? g.ReviewSummary(symbol, day).Replace("남은 보유", day == S.Day ? "남은 보유" : "지금 남은 보유") : "";
                case "jr_empty": return entries.Count == 0 ? "이 날은 이 종목을 매매하지 않았고, 공개된 관련 글도 없었어요." : "";
                case "jr_hint": return "그날 실제로 진행한 차트와, 그 시점까지 공개된 글만 보여 줘요. 메모는 원할 때만 남기면 돼요.";
                case "jr_day_label":
                    {
                        if (c.Index < 0 || c.Index >= days.Count) return "";
                        int d = days[c.Index];
                        var r = RecordOf(d);
                        string tail = r == null ? "" : (r.Trades > 0 ? "체결 " + r.Trades + " · 실현 " + Fmt.SignedWon(r.Realized) : (r.JobSkipped ? "휴식" : "거래 없음"));
                        return d + "일차" + (d == S.Day ? " (오늘)" : "") + "\n<size=15>" + tail + "</size>";
                    }
                case "jr_tab_label": return c.Index < S.Tradable.Count ? Game.CompanyName(S.Tradable[c.Index]) : "";
                case "jr_time": return c.Index < entries.Count ? g.ClockOfTick(entries[c.Index].Tick) : "";
                case "jr_text": return c.Index < entries.Count ? entries[c.Index].Text : "";
                case "jr_trade_text":
                    {
                        var t = TradeAt(c);
                        if (t == null) return "";
                        return g.ClockOfTick(t.Tick) + "  " + (t.Side == "buy" ? "매수 " : "매도 ") + Fmt.N(t.Qty) + "주 · " + Fmt.N(t.Price) + "원" + (t.Side == "sell" ? " · 실현 " + Fmt.SignedWon(t.Realized) : "");
                    }
                case "jr_trade_note": { var t = TradeAt(c); return t == null ? "" : (string.IsNullOrEmpty(t.Note) ? "<color=#9AA3B2>메모 없음</color>" : "“" + t.Note + "”"); }
                case "jr_memo_target":
                    {
                        if (memoTrade < 0 || memoTrade >= S.Trades.Count) return "";
                        var t = S.Trades[memoTrade];
                        return t.Day + "일차 " + g.ClockOfTick(t.Tick) + " · " + Game.CompanyName(t.CompanyId) + " " + (t.Side == "buy" ? "매수" : "매도") + " " + Fmt.N(t.Qty) + "주";
                    }
            }
            return null;
        }

        public override bool Flag(string key, Ctx c)
        {
            if (S == null) return false;
            switch (key)
            {
                case "jr_day_selected": return c.Index >= 0 && c.Index < days.Count && days[c.Index] == day;
                case "jr_tab_selected": return c.Index >= 0 && c.Index < S.Tradable.Count && S.Tradable[c.Index] == symbol;
                case "jr_memo_open": return memoTrade >= 0;
                case "jr_has_trades": return trades.Count > 0;
            }
            return false;
        }

        public override string ColorKey(string key, Ctx c)
        {
            if (key != "jr_color" || c.Index < 0 || c.Index >= entries.Count) return null;
            switch (entries[c.Index].Kind)
            {
                case "buy": return "up";
                case "sell": return "down";
                default: return entries[c.Index].Read ? "text" : "text_dim";
            }
        }

        public override int Count(string list)
        {
            if (S == null) return 0;
            switch (list)
            {
                case "jr_days": return days.Count;
                case "jr_tabs": return S.Tradable.Count;
                case "jr_events": return entries.Count;
                case "jr_trades": return trades.Count;
            }
            return 0;
        }

        public override void Act(string action, Ctx c)
        {
            if (S == null) return;
            Rebuild();
            switch (action)
            {
                case "jr_day": if (c.Index >= 0 && c.Index < days.Count) { day = days[c.Index]; symbol = FirstTradedSymbol(day); memoTrade = -1; } break;
                case "jr_tab": if (c.Index >= 0 && c.Index < S.Tradable.Count) { symbol = S.Tradable[c.Index]; memoTrade = -1; } break;
                case "jr_memo":
                    if (c.Index >= 0 && c.Index < trades.Count)
                    {
                        memoTrade = trades[c.Index];
                        if (memoInput != null) { memoInput.text = S.Trades[memoTrade].Note ?? ""; memoInput.ActivateInputField(); }
                    }
                    break;
                case "jr_memo_save":
                    if (memoTrade >= 0 && memoTrade < S.Trades.Count)
                    {
                        string note = memoInput != null ? memoInput.text.Trim() : "";
                        if (note.Length > 60) note = note.Substring(0, 60);
                        S.Trades[memoTrade].Note = note.Length > 0 ? note : null;
                        Game.I.Save();
                        GameRoot.I.Toast(note.Length > 0 ? "메모를 남겼어요." : "메모를 지웠어요.");
                    }
                    memoTrade = -1;
                    break;
                case "jr_memo_cancel": memoTrade = -1; break;
            }
        }
    }
}
