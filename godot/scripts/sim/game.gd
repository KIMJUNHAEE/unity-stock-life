extends RefCounted
# Runtime rules ported from Unity Assets/Scripts/Sim. State keeps Unity field names.
const Data = preload("res://scripts/core/data.gd")
const Rng = preload("res://scripts/core/hash_rng.gd")
const DotRandom = preload("res://scripts/core/dotnet_random.gd")
const PlayLog = preload("res://scripts/sim/play_log.gd")
const JOB_KINDS = ["store","office","tutor","cafe","delivery","warehouse","construction"]
const JOB_NAMES = {"store":"편의점","office":"사무보조","tutor":"과외","cafe":"카페","delivery":"배달","warehouse":"물류센터","construction":"공사장"}
signal toast(message)
signal reaction(trigger)
signal blink(seconds)
signal sound(event)
var data = Data.new()
var C: Dictionary
var S: Dictionary = {}
var gallery: Dictionary = {"Entries": {}}
var settings: Dictionary
var user_paused = false
var hidden_sim = false
var play_log_enabled = false
var save_dir = "user://saves"
var event_rng
var content_rng
var sub_accum = 0.0

func _init(storage_path: String = "user://saves"):
	save_dir=storage_path
	C = data.config
	settings = data.record("SettingsData")
	for filename in ["gallery", "settings"]:
		var file = save_dir + "/" + filename + ".json"
		if FileAccess.file_exists(file):
			var result = Data.read_json(file)
			if result is Dictionary:
				if filename == "gallery": gallery.merge(result, true)
				else: settings.merge(result, true)

func rec(type: String, values: Dictionary = {}) -> Dictionary: return data.record(type, values)
func rnd(x: float) -> int: return Data.even_round(x)
func span(r: Dictionary, rng) -> float: return rng.range_float(r.x,r.y)
func int_span(r: Dictionary, rng) -> int: return rng.range_int(int(r.x),int(r.y))
func has_flag(key: String) -> bool: return S.get("Flags", []).has(key)
func set_flag(key: String):
	if not has_flag(key): S.Flags.append(key)
func attach_rng():
	event_rng = Rng.new(Rng.h(seed_int(), Rng.str_hash("events")), int(S.EventRngCounter))
	content_rng = Rng.new(Rng.h(seed_int(), Rng.str_hash("content")), int(S.ContentRngCounter))
func seed_int() -> int:
	var text = str(S.Seed)
	if text.length() < 19 or text.begins_with("-"): return int(text)
	# Unity serializes ulong as decimal text. Parse with wrapping arithmetic.
	var result: int = 0
	for ch in text: result = result * 10 + ch.to_int()
	return result
func sync_rng():
	S.EventRngCounter = event_rng.Counter
	S.ContentRngCounter = content_rng.Counter

func new_game(seed_override = null):
	S = rec("GameState")
	var seed_value = int(C.balance.run.fixedSeed)
	if seed_override != null: seed_value = int(seed_override)
	elif seed_value == 0: seed_value = Rng.mix(Time.get_ticks_usec() ^ randi())
	S.Seed = str(seed_value)
	S.TicksPerDay = maxi(30, C.balance.market.sessionLengthTicks)
	S.Substeps = clampi(C.balance.market.substepsPerTick,1,20)
	S.SessionStartMinute = C.balance.market.sessionStartMinute
	S.Cash = int(C.balance.economy.startingCash)
	S.RunStartCash = S.Cash
	S.StartingDebt = int(C.balance.debt.startingDebt)
	S.ExtensionTicks = int(C.balance.market.extensionTicks)
	S.Condition = float(C.balance.condition.startValue)
	S.Happiness = float(C.balance.happiness.startValue)
	S.ActiveTheme = C.theme.defaultTheme
	S.UnlockedThemes.append(S.ActiveTheme)
	for id in C.shop.startingItems:
		var item = data.item(id)
		if item.is_empty(): continue
		S.OwnedItems.append(id)
		S.Equipped[item.slot] = id
	attach_rng()
	init_market()
	S.Day = 0
	S.SessionStarts.append(0)
	S.CurrentTick = 0
	S.Today = rec("DayRecord", {"Day":0})
	generate_events(0, S.TicksPerDay, 0)
	generate_events(S.TicksPerDay, S.TicksPerDay*2,0)
	S.EventsGeneratedUntil = S.TicksPerDay*2
	schedule_general_posts(0,S.TicksPerDay)
	hidden_sim = true
	while S.CurrentTick < S.TicksPerDay: step_sub()
	hidden_sim = false
	for item in S.Feed: item.Read = false
	begin_day(1)
	set_flag("intro_pending")
	save_game()

func begin_day(day: int):
	if S.Today != null and S.Today.Day > 0: S.History.append(S.Today)
	S.Day = day
	while S.SessionStarts.size() <= day: S.SessionStarts.append(S.CurrentTick)
	S.SessionStarts[day] = S.CurrentTick
	for st in S.Stocks.values():
		st.PrevClose = st.Price
		st.SessionOpen = st.Price
	S.Today = rec("DayRecord", {"Day":day,"HadLoanBefore":loan_owed()>0})
	var start = int(S.CurrentTick)
	schedule_general_posts(start,start+S.TicksPerDay)
	var from = mini(S.EventsGeneratedUntil,start+S.TicksPerDay) if S.EventsGeneratedUntil > 0 else start+S.TicksPerDay
	generate_events(from,start+S.TicksPerDay*2,start)
	S.EventsGeneratedUntil = start+S.TicksPerDay*2
	S.Phase = "morning"
	S.NextBlinkTick = 0
	user_paused = false
	sub_accum = 0
	happy_wake()

func start_evening():
	if S.Phase == "morning": S.Phase = "evening"
	save_game()

func sleep():
	if S.Phase != "night": return
	if not S.Today.NightPrepared: prepare_night()
	if play_log_enabled and not hidden_sim and C.balance.get("dev",{}).get("playLog",true):
		PlayLog.export_day(self)
	S.Condition = minf(C.balance.condition.maxValue,C.balance.condition.sleepRestore)
	S.DrainSuppressUntil = 0
	S.DrainReduceUntil = 0
	begin_day(S.Day+1)
	reaction.emit("morning_low_happiness" if S.Happiness<30 else ("morning_high_happiness" if S.Happiness>=80 else "morning"))
	save_game()

func has_save() -> bool: return FileAccess.file_exists(save_dir+"/run.json")
func save_game() -> bool:
	if S.is_empty(): return false
	sync_rng()
	return write_atomic(save_dir+"/run.json",S)
func save_meta():
	write_atomic(save_dir+"/gallery.json",gallery)
	write_atomic(save_dir+"/settings.json",settings)
func write_atomic(file: String, value) -> bool:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(file.get_base_dir()))
	var handle = FileAccess.open(file+".tmp",FileAccess.WRITE)
	if handle == null:
		toast.emit("저장 실패: " + error_string(FileAccess.get_open_error()))
		return false
	handle.store_string(JSON.stringify(value,"",false,true))
	handle.close()
	var err = DirAccess.rename_absolute(ProjectSettings.globalize_path(file+".tmp"),ProjectSettings.globalize_path(file))
	if err != OK: toast.emit("저장 실패: "+error_string(err))
	return err == OK

func merge_record(kind: String, value) -> Dictionary:
	var result = rec(kind)
	if value is Dictionary: result.merge(value,true)
	return result

func load_game(file: String = "") -> bool:
	if file.is_empty(): file = save_dir+"/run.json"
	var raw = Data.read_json(file)
	if not raw is Dictionary or not raw.has("Seed") or not raw.get("Stocks") is Dictionary or not raw.has("Cash") or not raw.has("StartingDebt") or not raw.get("SessionStarts") is Array: return false
	S = merge_record("GameState",raw)
	S.Today = merge_record("DayRecord",S.Today)
	for i in S.History.size(): S.History[i]=merge_record("DayRecord",S.History[i])
	for id in S.Stocks:
		var stock = merge_record("StockState",S.Stocks[id])
		var candles = []
		for c in stock.Candles:
			candles.append(rec("Candle",{"Tick":c[0],"O":c[1],"H":c[2],"L":c[3],"C":c[4],"V":c[5]}) if c is Array else merge_record("Candle",c))
		stock.Candles = candles
		if stock.Live is Array:
			var c=stock.Live
			stock.Live=rec("Candle",{"Tick":c[0],"O":c[1],"H":c[2],"L":c[3],"C":c[4],"V":c[5]})
		S.Stocks[id] = stock
	for id in S.Holdings: S.Holdings[id]=merge_record("Holding",S.Holdings[id])
	for i in S.JobSchedule.size(): S.JobSchedule[i]=merge_record("ScheduleDay",S.JobSchedule[i])
	if S.SaveVersion < 2:
		if S.RunStartCash == 0: S.RunStartCash = C.balance.economy.startingCash
		S.CumulativeFurnitureSpent = S.Today.FurnitureSpent
		S.CumulativeStartingDebtRepaid = S.Today.RepaidStartingDebt
		for day in S.History:
			S.CumulativeFurnitureSpent += day.FurnitureSpent
			S.CumulativeStartingDebtRepaid += day.RepaidStartingDebt
		if S.EventsGeneratedUntil == 0: S.EventsGeneratedUntil=session_start()+S.TicksPerDay*2
		S.ExtensionTicks=C.balance.market.extensionTicks
	if S.SaveVersion<3:
		if S.Today.HappyMorning<=0: S.Today.HappyMorning=S.Happiness
		S.Today.HappyMarks.clear()
		if S.Today.Settled or S.Phase=="night":
			S.Today.HappyProfitApplied=true
			S.Today.HappyMealJudged=false
	S.SaveVersion=3
	if S.JobCounts.is_empty():
		var completed=1 if S.Today.JobDone else 0
		for day in S.History:
			if day.JobDone: completed+=1
		if completed>0: S.JobCounts.store=completed
	attach_rng()
	user_paused=true
	sub_accum=0
	return true
func import_unity(file: String) -> bool:
	var old_state=S
	if not load_game(file): return false
	if not save_game():
		S=old_state
		if not S.is_empty(): attach_rng()
		return false
	var sibling_gallery=Data.read_json(file.get_base_dir()+"/gallery.json")
	if sibling_gallery is Dictionary and sibling_gallery.get("Entries") is Dictionary:
		for id in sibling_gallery.Entries:
			var incoming=sibling_gallery.Entries[id]
			if not incoming is Dictionary: continue
			if not gallery.Entries.has(id): gallery.Entries[id]=incoming
			else:
				var existing=gallery.Entries[id]
				existing.Seen=existing.get("Seen",false) or incoming.get("Seen",false)
				existing.TimesPlayed=maxi(existing.get("TimesPlayed",0),incoming.get("TimesPlayed",0))
	var sibling_settings=Data.read_json(file.get_base_dir()+"/settings.json")
	if sibling_settings is Dictionary:
		for key in settings.keys():
			if sibling_settings.has(key) and sibling_settings[key]!=null: settings[key]=sibling_settings[key]
	save_meta()
	return true

func session_start() -> int: return int(S.SessionStarts[S.Day]) if S.SessionStarts.size()>S.Day else int(S.CurrentTick)
func base_end() -> int: return session_start()+int(S.TicksPerDay)
func session_end() -> int: return base_end()+(int(S.ExtensionTicks) if S.Today.Extended else 0)
func in_extension() -> bool: return S.Today.Extended and S.CurrentTick>=base_end()
func market_open() -> bool: return not S.is_empty() and S.Phase=="evening" and not S.Today.Settled and S.CurrentTick<session_end() and S.Condition>0
func price(id) -> float: return S.Stocks.get(id,{}).get("Price",0)
func holdings_value() -> int:
	var value=0.0
	for id in S.Holdings: value+=S.Holdings[id].Qty*price(id)
	return rnd(value)
func unrealized() -> int:
	var value=0.0
	for id in S.Holdings: value+=S.Holdings[id].Qty*(price(id)-S.Holdings[id].AvgCost)
	return rnd(value)
func investable() -> int: return int(S.Cash)+holdings_value()
func loan_owed() -> int: return int(S.Loan.Principal+S.Loan.Interest) if S.get("Loan") != null else 0
func total_debt() -> int: return int(S.StartingDebt)+loan_owed()
func net_financial() -> int: return investable()-total_debt()
func life_net() -> int: return investable()-loan_owed()
func life_progress() -> int: return life_net()+int(S.CumulativeFurnitureSpent+S.CumulativeStartingDebtRepaid-S.RunStartCash)
func minute_of_tick(tick: int) -> int:
	var day=0
	for i in range(S.SessionStarts.size()-1,-1,-1):
		if tick>=S.SessionStarts[i]:
			day=i
			break
	return int(S.SessionStartMinute+tick-S.SessionStarts[day])
func clock_of(tick: int) -> String: return Data.clock(minute_of_tick(tick))

func init_market():
	var m=C.balance.market
	S.Tradable.clear()
	for id in m.tradableCompanyIds:
		if not data.company(id).is_empty() and not S.Tradable.has(id): S.Tradable.append(id)
	if S.Tradable.is_empty():
		for c in data.content.companies:
			if S.Tradable.size()>=m.tradableCompanyCount: break
			S.Tradable.append(c.id)
	S.Watchlist=S.Tradable.duplicate()
	var rng=Rng.new(Rng.h(seed_int(),Rng.str_hash("init")))
	for id in S.Tradable:
		var tune=data.find(m.companyOverrides,id)
		var p=float(tune.get("initialPrice",0))
		if p<=0: p=exp(rng.range_float(log(m.initialPriceRange.x),log(m.initialPriceRange.y)))
		p=quantize(p)
		S.Stocks[id]=rec("StockState",{"Id":id,"Price":p,"Anchor":p,"PrevClose":p,"SessionOpen":p,"VolMult":exp(rng.normal()*m.volatilityRunSpread),"VolumeMult":exp(rng.normal()*0.3),"Beta":rng.range_float(0.6,1.4)})

func tick_size(p: float) -> float:
	for r in C.balance.market.tickSizes:
		if p<r.x: return maxf(1,r.y)
	return 1
func quantize(p: float) -> float:
	var ts=tick_size(p)
	return maxf(rnd(p/ts)*ts,C.balance.market.minPrice)
func ensure_trading_started():
	if S.Today.TradingStarted or S.Phase!="evening": return
	S.Today.TradingStarted=true
	S.Today.StartCapital=investable()
	sound.emit("market_open")
func advance(dt: float, speed: float):
	if not market_open():
		sub_accum=0
		return
	ensure_trading_started()
	var sub_sec=maxf(0.05,C.balance.market.secondsPerTick)/S.Substeps
	sub_accum+=dt*speed
	var guard=0
	while sub_accum>=sub_sec and guard<400:
		guard+=1
		sub_accum-=sub_sec
		step_sub()
		if not market_open():
			sub_accum=0
			break
func advance_ticks(ticks: int):
	ensure_trading_started()
	var target=mini(session_end(),S.CurrentTick+ticks)
	var start=S.CurrentTick
	while S.CurrentTick<target and market_open(): step_sub()
	S.Today.LogAutoTicks+=S.CurrentTick-start

func step_sub():
	var tick=int(S.CurrentTick)
	var sub=int(S.SubIndex)
	if sub==0:
		for st in S.Stocks.values(): st.Live=rec("Candle",{"Tick":tick,"O":st.Price,"H":st.Price,"L":st.Price,"C":st.Price,"V":0})
		var count=S.Feed.size()
		process_pending(tick)
		if S.Feed.size()>count and not hidden_sim: sound.emit("feed_new")
	var m=C.balance.market
	var subs=float(S.Substeps)
	var sqrt_s=sqrt(subs)
	var mkt=Rng.normal_hash(Rng.h(seed_int(),Rng.str_hash("market-factor"),tick,sub))*m.marketFactorVolPerTick/sqrt_s
	for id in S.Tradable:
		var st=S.Stocks[id]
		var eff=0.0
		var attention=1.0
		for e in S.Events:
			if e.CompanyId!=id or tick<event_start(e) or tick>e.FollowTick: continue
			var effect=event_effect(e,tick)
			eff+=effect[1]/subs
			if sub==0: eff+=effect[0]
			attention=maxf(attention,event_attention(e,tick))
		var tune=data.find(m.companyOverrides,id)
		var vol=m.baseVolatilityPerTick*st.VolMult*tune.get("volatilityMult",1.0)
		var ih=Rng.str_hash(id)
		var noise=Rng.normal_hash(Rng.h(seed_int(),ih,tick,sub))*vol/sqrt_s*(1+(attention-1)*m.attentionVolBoost)
		st.Anchor*=exp(eff)
		var rev=m.meanReversionPerTick/subs*(log(st.Anchor)-log(st.Price))
		var ret=st.Beta*mkt+noise+eff+rev+m.driftPerTick/subs
		var np=quantize(st.Price*exp(ret))
		st.Price=np
		st.Live.H=maxf(st.Live.H,np)
		st.Live.L=minf(st.Live.L,np)
		st.Live.C=np
		var vn=Rng.normal_hash(Rng.h(seed_int(),Rng.str_hash("volume")^ih,tick,sub))
		var v=m.baseVolumePerTick*st.VolumeMult/subs*attention*(1+absf(ret)*m.volumeReturnSensitivity)*exp(0.45*vn)
		st.Live.V+=maxi(1,rnd(v))
	S.SubIndex+=1
	if S.SubIndex>=S.Substeps:
		for st in S.Stocks.values():
			if st.Live!=null: st.Candles.append(st.Live)
			st.Live=null
		S.SubIndex=0
		S.CurrentTick+=1
		if not hidden_sim: on_tick_end()

func event_start(e: Dictionary) -> int: return int(e.RumorTick if e.HasRumor else e.LeakStartTick)
func event_effect(e: Dictionary,t: int) -> Array:
	var jump=0.0
	var grad=0.0
	if t>=event_start(e) and t<e.OfficialTick: grad=(e.PricedIn*e.Impact+e.Hype)/maxf(1,e.OfficialTick-event_start(e))
	elif t==e.OfficialTick: jump=(1-e.PricedIn)*e.Impact*e.JumpShare-e.Hype
	elif t>e.OfficialTick and t<=e.FollowTick: grad=((1-e.PricedIn)*e.Impact*(1-e.JumpShare)+e.Reversal)/maxf(1,e.FollowTick-e.OfficialTick)
	return [jump,grad]
func event_attention(e: Dictionary,t: int) -> float:
	if t<event_start(e) or t>e.FollowTick: return 1
	if t<e.OfficialTick: return 1+e.Attention*0.5*(t-event_start(e))/maxf(1,e.OfficialTick-event_start(e))
	if t==e.OfficialTick: return 1+e.Attention*2.5
	return 1+e.Attention*1.5*(1-(t-e.OfficialTick)/maxf(1,e.FollowTick-e.OfficialTick))

func generate_events(start: int,end: int,min_rumor: int):
	var ev=C.balance.events
	var feed=C.balance.feed
	var count=event_rng.range_int(ev.perDayMin,ev.perDayMax)
	var companies=S.Tradable.duplicate()
	for i in range(companies.size()-1,0,-1):
		var j=event_rng.range_int(0,i)
		var tmp=companies[i]
		companies[i]=companies[j]
		companies[j]=tmp
	var made=0
	var length=maxi(1,end-start)
	for cid in companies:
		if made>=count: break
		var official=start+event_rng.range_int(mini(ev.officialOffsetTicks.x,length-1),mini(ev.officialOffsetTicks.y,length-1))
		var rumor_on=event_rng.next()<ev.rumorChance
		var rumor=maxi(min_rumor,official-int_span(ev.rumorLeadTicks,event_rng))
		if official-rumor<3: rumor_on=false
		var leak=official-int_span(ev.leakWindowTicks,event_rng)
		if leak<min_rumor: leak=mini(official,min_rumor)
		var follow=official+int_span(ev.followUpDelayTicks,event_rng)
		var begin=rumor if rumor_on else leak
		var overlap=false
		for old in S.Events:
			if old.CompanyId==cid and begin<=old.FollowTick+ev.minGapBetweenCompanyEvents and follow+ev.minGapBetweenCompanyEvents>=event_start(old): overlap=true
		if overlap: continue
		var outcomes=[]
		var weights=[]
		for o in data.content.events:
			if not o.company_ids.has(cid): continue
			var tune=data.find(C.balance.eventOutcomes,o.id)
			if tune.get("weight",0)<=0: continue
			outcomes.append(o)
			weights.append(tune.weight)
		var pick=event_rng.weighted(weights)
		if pick<0: continue
		var chosen=outcomes[pick]
		var tune=data.find(C.balance.eventOutcomes,chosen.id)
		var impact=span(tune.impact,event_rng)
		var priced_in=span(ev.pricedInWithRumor if rumor_on else ev.pricedInWithoutRumor,event_rng)
		var hype=0.0
		if rumor_on and event_rng.next()<ev.rumorHypeChance: hype=span(ev.rumorHype,event_rng)
		var reversal=0.0
		if impact>0: reversal=-impact*priced_in*span(ev.sellTheNewsRatio,event_rng)
		S.EventSerial+=1
		var inst=rec("EventInstance",{"Id":"EVT%04d"%S.EventSerial,"CompanyId":cid,"OutcomeId":chosen.id,"Topic":chosen.get("topic",""),"Tone":["positive","neutral","negative"][int(tune.tone)],"HasRumor":rumor_on,"RumorTick":rumor,"LeakStartTick":leak,"OfficialTick":official,"FollowTick":follow,"Impact":impact,"PricedIn":priced_in,"Hype":hype,"Reversal":reversal,"JumpShare":span(ev.officialJumpShare,event_rng),"Attention":absf(impact)*ev.attentionPerImpact+(0.3 if rumor_on else 0.0)})
		S.Events.append(inst)
		made+=1
		if rumor_on:
			var n=event_rng.range_int(feed.rumorPostsPerEventMin,feed.rumorPostsPerEventMax)
			var tk=rumor
			for k in n:
				if tk>=official: break
				add_pending(tk,"rumor_post",inst.Id)
				tk+=event_rng.range_int(5,maxi(6,int((official-rumor)/maxi(1,n))))
		add_pending(official,"official_news",inst.Id)
		add_pending(follow,"follow_news",inst.Id)
		if rumor_on:
			add_pending(official+event_rng.range_int(2,12),"fact_comments",inst.Id)
			add_pending(follow+event_rng.range_int(1,10),"fact_comments",inst.Id)
	sync_rng()

func add_pending(tick: int,type: String,event_id = null,parent_id = null):
	var index=S.Pending.size()
	while index>0 and S.Pending[index-1].Tick>tick: index-=1
	S.Pending.insert(index,rec("PendingPub",{"Tick":tick,"Type":type,"EventId":event_id,"ParentId":parent_id}))
func event_by_id(id) -> Dictionary:
	for event in S.Events:
		if event.Id==id: return event
	return {}
func feed_by_id(id) -> Dictionary:
	for i in range(S.Feed.size()-1,-1,-1):
		if S.Feed[i].Id==id: return S.Feed[i]
	return {}
func on_cooldown(t: Dictionary) -> bool: return S.TemplateLastUsed.has(t.id) and S.Day-S.TemplateLastUsed[t.id]<t.get("cooldown_sessions",0)
func pick_template(candidates: Array) -> Dictionary:
	var weights=[]
	for t in candidates: weights.append(t.get("selection_weight",1))
	var i=content_rng.weighted(weights)
	if i<0: return {}
	var chosen=candidates[i]
	S.TemplateLastUsed[chosen.id]=S.Day
	return chosen
func substitute(text,company_id) -> String:
	if text==null: return ""
	var c=data.company(company_id)
	return str(text).replace("{company_name}",c.get("company_name","어느 회사")).replace("{stock_name}",c.get("stock_name","어느 종목")).replace("{product_name}",c.get("product_name","신제품"))
func random_name(key: String, fallback: String) -> String:
	var list=C.names.get(key,[])
	return str(content_rng.pick(list)) if not list.is_empty() else fallback
func new_feed_item(kind: String,t: Dictionary,cid,tick: int) -> Dictionary:
	S.FeedSerial+=1
	var item=rec("FeedItem",{"Id":"F%05d"%S.FeedSerial,"Kind":kind,"TemplateId":t.id,"Title":substitute(t.get("title",""),cid),"Body":substitute(t.get("body",""),cid),"CompanyId":cid,"Tick":tick,"Category":t.get("category")})
	var r=C.balance.feed.newsViews if kind=="news" else C.balance.feed.postViews
	item.Views=rnd(exp(content_rng.range_float(log(maxf(1,r.x)),log(maxf(1,r.y)))))
	item.Likes=rnd(item.Views*content_rng.range_float(0.01,0.12))
	S.Feed.append(item)
	return item
func schedule_comments(post: Dictionary,tick: int):
	var f=C.balance.feed
	var n=content_rng.range_int(f.generalCommentsPerPostMin,f.generalCommentsPerPostMax)
	for i in n: add_pending(tick+content_rng.range_int(0,40),"general_comment",null,post.Id)
func schedule_general_posts(start: int,end: int):
	var f=C.balance.feed
	var n=content_rng.range_int(f.generalPostsPerDayMin,f.generalPostsPerDayMax)
	for i in n: add_pending(content_rng.range_int(start,maxi(start,end-1)),"general_post")
	sync_rng()
func process_pending(tick: int):
	var guard=0
	while not S.Pending.is_empty() and S.Pending[0].Tick<=tick and guard<500:
		guard+=1
		var pub=S.Pending.pop_front()
		var event=event_by_id(pub.EventId)
		match pub.Type:
			"rumor_post":
				if not event.is_empty(): publish_rumor(event,tick)
			"official_news","follow_news":
				if not event.is_empty(): publish_news(event,"official" if pub.Type=="official_news" else "follow_up",tick)
			"fact_comments":
				if not event.is_empty(): publish_fact_comments(event,tick)
			"general_post": publish_general(tick)
			"general_comment":
				var parent=feed_by_id(pub.ParentId)
				if not parent.is_empty(): publish_general_comment(parent,tick)
	sync_rng()
func publish_rumor(e: Dictionary,tick: int):
	var candidates=[]
	for t in data.content.community_posts:
		if t.get("kind")!="rumor_or_discussion" or t.get("topic")!=e.Topic or not t.get("allowed_phases",[]).has("rumor") or on_cooldown(t): continue
		var used=false
		for pid in e.RumorPostIds:
			var f=feed_by_id(pid)
			if not f.is_empty() and f.TemplateId==t.id: used=true
		if not used: candidates.append(t)
	var chosen=pick_template(candidates)
	if chosen.is_empty(): return
	var item=new_feed_item("post",chosen,e.CompanyId,tick)
	item.EventId=e.Id
	item.Phase="rumor"
	item.Author=random_name("nicknames","익명")
	item.Category="종목"
	e.RumorPostIds.append(item.Id)
	schedule_comments(item,tick)
func publish_news(e: Dictionary,phase: String,tick: int):
	var candidates=[]
	for t in data.content.news:
		if t.get("fact_tag")==e.OutcomeId and t.get("publish_phase")==phase and not on_cooldown(t): candidates.append(t)
	if phase=="official": e.OfficialPublished=true
	else: e.FollowPublished=true
	var chosen=pick_template(candidates)
	if chosen.is_empty(): return
	var item=new_feed_item("news",chosen,e.CompanyId,tick)
	item.EventId=e.Id
	item.Phase=phase
	item.Author=random_name("newsOutlets","가상경제")
	e.NewsIds.append(item.Id)
func has_comment(post: Dictionary,id) -> bool:
	for c in post.Comments:
		if c.TemplateId==id: return true
	return false
func add_comment(post: Dictionary,t: Dictionary,tick: int):
	post.Comments.append(rec("FeedComment",{"TemplateId":t.id,"Text":substitute(t.body,post.CompanyId),"Nick":random_name("nicknames","익명"),"Tick":tick,"Likes":content_rng.range_int(0,30)}))
func publish_fact_comments(e: Dictionary,tick: int):
	var phase="follow_up" if e.FollowPublished else "official"
	for pid in e.RumorPostIds:
		var post=feed_by_id(pid)
		if post.is_empty(): continue
		var candidates=[]
		for t in data.content.community_comments:
			if t.get("required_public_fact")!=e.OutcomeId: continue
			if not t.allowed_phases.has(phase) and not t.allowed_phases.has("any"): continue
			if t.allowed_parent_ids.has(post.TemplateId) and not has_comment(post,t.id) and not on_cooldown(t): candidates.append(t)
		var chosen=pick_template(candidates)
		if not chosen.is_empty(): add_comment(post,chosen,tick)
func publish_general(tick: int):
	var candidates=[]
	for t in data.content.community_posts:
		if t.get("kind")=="daily_or_general" and not on_cooldown(t): candidates.append(t)
	var chosen=pick_template(candidates)
	if chosen.is_empty(): return
	var item=new_feed_item("post",chosen,null,tick)
	item.Phase="any"
	item.Author=random_name("nicknames","익명")
	if item.Category==null or item.Category=="": item.Category="일반"
	schedule_comments(item,tick)
func publish_general_comment(post: Dictionary,tick: int):
	var candidates=[]
	for t in data.content.community_comments:
		if t.get("required_public_fact")!=null: continue
		if t.allowed_parent_ids.has(post.TemplateId) and not has_comment(post,t.id) and not on_cooldown(t): candidates.append(t)
	var chosen=pick_template(candidates)
	if not chosen.is_empty(): add_comment(post,chosen,tick)
func mark_read(item: Dictionary):
	if item.is_empty() or item.Read: return
	item.Read=true
	if item.Kind=="news":
		S.Today.ArticlesRead+=1
		if item.EventId!=null and not S.ReadNewsTick.has(item.EventId): S.ReadNewsTick[item.EventId]=S.CurrentTick
	else:
		S.Today.PostsRead+=1
		if item.EventId!=null and item.Phase=="rumor" and not S.ReadRumorTick.has(item.EventId): S.ReadRumorTick[item.EventId]=S.CurrentTick
func visible_feed(kind: String) -> Array:
	var result=[]
	for item in S.Feed:
		if item.Kind==kind and item.Tick<=S.CurrentTick: result.append(item)
	result.sort_custom(func(a,b): return a.Id>b.Id if a.Tick==b.Tick else a.Tick>b.Tick)
	return result

func chart_candles(id: String,timeframe: int) -> Array:
	if not S.Stocks.has(id): return []
	var st=S.Stocks[id]
	var source=st.Candles.duplicate()
	if st.Live!=null: source.append(st.Live)
	if timeframe<=1: return source
	var result=[]
	var current={}
	var bucket=-999999
	for c in source:
		var b=int(floor(float(c.Tick)/timeframe))
		if current.is_empty() or b!=bucket:
			if not current.is_empty(): result.append(current)
			current=c.duplicate()
			bucket=b
		else:
			current.H=maxf(current.H,c.H)
			current.L=minf(current.L,c.L)
			current.C=c.C
			current.V+=c.V
	if not current.is_empty(): result.append(current)
	return result

func trade_reason() -> String:
	if S.Phase=="morning": return "저녁 거래 시간이 아닙니다. 먼저 알바를 마치거나 쉬기를 선택하세요."
	if S.Phase=="night" or S.Today.Settled: return "오늘 거래는 종료되었습니다."
	if S.CurrentTick>=session_end(): return "장이 마감되었습니다."
	if S.Condition<=0: return "컨디션이 바닥났습니다. 회복하거나 거래를 마치세요."
	return ""
func fee_for(amount: int,sell: bool) -> int:
	var t=C.balance.trading
	var fee=rnd(amount*t.feeRate)
	if amount>0: fee=maxi(fee,t.minFee)
	if sell: fee+=rnd(amount*t.sellTaxRate)
	return fee
func max_buy_qty(id: String) -> int:
	var p=price(id)
	if p<=0: return 0
	var qty=int(floor(S.Cash/(p*(1+C.balance.trading.feeRate))))
	while qty>0 and rnd(p*qty)+fee_for(rnd(p*qty),false)>S.Cash: qty-=1
	return maxi(0,qty)
func buy(id: String,qty: int) -> String:
	var reason=trade_reason()
	if not reason.is_empty(): return reason
	if qty<=0: return "수량을 정하세요."
	if not S.Today.TradingStarted: return "「오늘 거래 시작」을 누르면 주문할 수 있어요."
	if not S.Tradable.has(id): return "거래할 수 없는 종목입니다."
	var p=price(id)
	var amount=rnd(p*qty)
	var fee=fee_for(amount,false)
	if amount+fee>S.Cash: return "거래 가능 현금이 부족합니다."
	happy_mark()
	S.Cash-=amount+fee
	if not S.Holdings.has(id): S.Holdings[id]=rec("Holding")
	var holding=S.Holdings[id]
	holding.AvgCost=(holding.AvgCost*holding.Qty+amount+fee)/(holding.Qty+qty)
	holding.Qty+=qty
	for event in S.Events:
		if event.CompanyId!=id: continue
		if S.ReadRumorTick.has(event.Id) and S.CurrentTick<event.OfficialTick: holding.EarlyRumorEvent=event.Id
		if S.ReadNewsTick.has(event.Id) and event.OfficialPublished and event.Tone=="positive": holding.NewsChaseEvent=event.Id
	S.Trades.append(rec("TradeRecord",{"Day":S.Day,"Tick":S.CurrentTick,"CompanyId":id,"Side":"buy","Qty":qty,"Price":p,"Amount":amount,"Fee":fee}))
	S.Today.Trades+=1
	S.Today.Buys+=1
	S.Today.FeesPaid+=fee
	happy_fee(fee)
	reaction.emit("buy_with_loan" if S.Today.TookLoan else "buy")
	sound.emit("trade_buy")
	return ""
func sell(id: String,qty: int) -> String:
	var reason=trade_reason()
	if not reason.is_empty(): return reason
	if not S.Holdings.has(id) or S.Holdings[id].Qty<=0: return "보유 수량이 없습니다."
	if qty<=0: return "수량을 정하세요."
	var holding=S.Holdings[id]
	qty=mini(qty,holding.Qty)
	if not S.Today.TradingStarted: return "「오늘 거래 시작」을 누르면 주문할 수 있어요."
	var p=price(id)
	var amount=rnd(p*qty)
	var fee=fee_for(amount,true)
	var proceeds=amount-fee
	happy_mark()
	var realized=rnd(proceeds-holding.AvgCost*qty)
	S.Cash+=proceeds
	holding.Qty-=qty
	var early=event_by_id(holding.EarlyRumorEvent)
	if not early.is_empty() and early.OfficialPublished:
		if early.Tone=="positive" and realized>0: S.Today.RumorEarlyProfit+=realized
		if early.Tone=="negative" and realized<0: S.Today.FalseRumorLoss-=realized
	if not event_by_id(holding.NewsChaseEvent).is_empty() and realized<0:
		S.Today.NewsChaseLoss-=realized
		S.Today.NewsChaseCompanyId=id
		S.Today.NewsChaseEventId=holding.NewsChaseEvent
	if holding.Qty<=0: S.Holdings.erase(id)
	S.Trades.append(rec("TradeRecord",{"Day":S.Day,"Tick":S.CurrentTick,"CompanyId":id,"Side":"sell","Qty":qty,"Price":p,"Amount":amount,"Fee":fee,"Realized":realized}))
	S.Today.Trades+=1
	S.Today.Sells+=1
	S.Today.FeesPaid+=fee
	S.Today.Realized+=realized
	happy_fee(fee)
	reaction.emit("sell_profit" if realized>0 else ("sell_loss" if realized<0 else "sell_flat"))
	sound.emit("trade_sell")
	return ""

func loan_remaining() -> int: return maxi(0,int(C.balance.loan.limit)-(int(S.Loan.Principal) if S.Loan!=null else 0))
func borrow_reason() -> String:
	var l=C.balance.loan
	if not l.enabled: return "대출 기능이 꺼져 있습니다."
	if S.Loan!=null and S.Loan.Overdue: return "연체 중에는 새로 빌릴 수 없습니다."
	if S.Phase=="night" or S.Today.Settled: return "오늘 거래가 끝난 뒤에는 빌릴 수 없습니다."
	if l.onlyBeforeTradingStarts and S.Today.TradingStarted: return "대출은 저녁 거래 시작 전에만 받을 수 있습니다."
	if l.cashThreshold>0 and S.Cash>=l.cashThreshold: return "현금이 "+Data.won(l.cashThreshold)+" 이상이면 대출을 받을 수 없습니다."
	if loan_remaining()<=0: return "남은 대출 한도가 없습니다."
	return ""
func borrow(amount: int) -> String:
	var reason=borrow_reason()
	if not reason.is_empty(): return reason
	amount=mini(amount,loan_remaining())
	if amount<=0: return "금액을 정하세요."
	if S.Loan==null: S.Loan=rec("Loan",{"TakenDay":S.Day,"DueDay":S.Day+C.balance.loan.termDays})
	S.Loan.Principal+=amount
	S.Cash+=amount
	S.Today.TookLoan=true
	S.Today.LoanAmount+=amount
	S.EverTookLoan=true
	reaction.emit("loan_taken")
	save_game()
	return ""
func repay_loan(amount: int) -> int:
	if S.Loan==null: return 0
	amount=mini(amount,mini(S.Cash,loan_owed()))
	if amount<=0: return 0
	var interest=mini(amount,S.Loan.Interest)
	S.Loan.Interest-=interest
	S.Loan.Principal-=mini(amount-interest,S.Loan.Principal)
	S.Cash-=amount
	S.Today.RepaidLoan+=amount
	if loan_owed()<=0:
		S.Loan=null
		reaction.emit("loan_cleared")
	else: reaction.emit("repay")
	return amount
func repay_starting_debt(amount: int) -> int:
	amount=mini(amount,mini(S.Cash,S.StartingDebt))
	if amount<=0: return 0
	S.StartingDebt-=amount
	S.Cash-=amount
	S.Today.RepaidStartingDebt+=amount
	S.CumulativeStartingDebtRepaid+=amount
	reaction.emit("repay_starting_debt")
	return amount
func accrue_interest():
	if S.Loan==null: return
	var l=C.balance.loan
	if S.Loan.TakenDay<S.Day:
		var interest=rnd(S.Loan.Principal*l.dailyInterestRate)
		if l.dailyInterestCap>0: interest=mini(interest,l.dailyInterestCap)
		if l.maxAccumulatedInterest>0: interest=mini(interest,maxi(0,l.maxAccumulatedInterest-S.Loan.Interest))
		S.Loan.Interest+=interest
		S.Today.InterestCharged+=interest
	if S.Day>=S.Loan.DueDay:
		S.Today.AutoRepaid+=repay_loan(loan_owed())
		if S.Loan!=null and loan_owed()>0:
			if not S.Loan.Overdue: toast.emit("대출 만기: 남은 금액이 연체되었습니다. 알바 수입 일부가 상환에 쓰입니다.")
			S.Loan.Overdue=true
func garnish_job_pay(pay: int) -> int:
	if S.Loan==null or not S.Loan.Overdue: return 0
	var garnish=mini(rnd(pay*C.balance.loan.overdueJobIncomeRatio),loan_owed())
	if garnish<=0: return 0
	S.Cash+=garnish
	var paid=repay_loan(garnish)
	S.Cash-=garnish-paid
	return paid

func stage_index() -> int:
	var stages=C.balance.condition.stages
	if S.is_empty(): return 0
	if S.Condition<=0: return maxi(0,stages.size()-1)
	for i in stages.size():
		if S.Condition>=stages[i].min: return i
	return maxi(0,stages.size()-1)
func stage() -> Dictionary: return C.balance.condition.stages[stage_index()]
func current_drain() -> float:
	if S.CurrentTick<S.DrainSuppressUntil: return 0
	var value=C.balance.condition.extensionDrainPerTick if in_extension() else C.balance.condition.drainPerTick
	if S.CurrentTick<S.DrainReduceUntil: value*=S.DrainReduceMult
	return value
func on_tick_end():
	S.Today.TicksWatched+=1
	var before=stage_index()
	S.Condition=maxf(0,S.Condition-current_drain())
	S.Today.MinCondition=minf(S.Today.MinCondition,S.Condition)
	happy_mark()
	if stage_index()>before:
		if stage().hasBlink and not S.WarnedSleepy:
			S.WarnedSleepy=true
			reaction.emit("condition_blink_warning")
			toast.emit(C.dialogue.system.blinkWarning)
			S.NextBlinkTick=S.CurrentTick+C.balance.condition.firstBlinkDelayTicks
		elif not S.WarnedTired:
			S.WarnedTired=true
			reaction.emit("condition_tired")
		else: reaction.emit("condition_down")
	if S.Condition<=0:
		if not S.Today.HappyCondEmptyApplied:
			S.Today.HappyCondEmptyApplied=true
			change_happiness(-C.balance.happiness.conditionEmpty,"컨디션 소진")
		reaction.emit("condition_empty")
		return
	if stage().hasBlink:
		if S.NextBlinkTick<=0: S.NextBlinkTick=S.CurrentTick+next_blink_interval()
		elif S.CurrentTick>=S.NextBlinkTick:
			var r=stage().blinkDurationSeconds
			var duration=r.x+(r.y-r.x)*Rng.u01(Rng.h(seed_int(),Rng.str_hash("blink"),int(S.CurrentTick)))
			blink.emit(duration)
			S.NextBlinkTick=S.CurrentTick+next_blink_interval()
	else: S.NextBlinkTick=0
func next_blink_interval() -> int:
	var r=stage().blinkIntervalTicks
	return maxi(2,rnd(r.x+(r.y-r.x)*Rng.u01(Rng.h(seed_int(),Rng.str_hash("blink-int"),int(S.CurrentTick)))))
func item_uses(key: String) -> int: return int(S.Today.ItemUses.get(key,0))
func meal_done() -> bool: return S.Today.MealKind!=null and S.Today.MealKind!="" or item_uses("meal")>0
func recovery_reason(key: String) -> String:
	var item=data.find(C.balance.condition.items,key)
	if item.is_empty(): return "알 수 없는 항목입니다."
	if item_uses(key)>=item.limitPerNight: return item.name+"은(는) 오늘 더 쓸 수 없습니다."
	if item.isMeal and meal_done(): return "오늘 기본 식사는 이미 했어요. 급한 회복은 간식·음료로 할 수 있어요."
	if S.Cash<item.price: return "현금이 부족합니다."
	return ""
func use_recovery(key: String) -> String:
	var reason=recovery_reason(key)
	if not reason.is_empty(): return reason
	var item=data.find(C.balance.condition.items,key)
	var used=item_uses(key)
	S.Cash-=item.price
	S.Today.ItemUses[key]=used+1
	var decay=pow(item.repeatDecay,used)
	var before=S.Condition
	var raw=S.Condition+item.restore*decay
	S.Condition=minf(C.balance.condition.maxValue,raw)
	var wasted=maxf(0,raw-C.balance.condition.maxValue)
	var when = S.Phase
	if S.Phase=="night": when="장 마감 뒤"
	elif S.Phase=="evening":
		if not S.Today.TradingStarted: when="개장 전"
		elif not S.Today.Settled: when="장중 %s (시장 %d분)"%[clock_of(S.CurrentTick),S.CurrentTick-session_start()]
	S.Today.LogFood.append("%s · %s · %s · %.1f→%.1f%s"%[item.name,when,Data.won(item.price),before,S.Condition," · 버려짐 %.1f"%wasted if wasted>0.05 else ""])
	S.Today.LogWastedRestore+=wasted
	var suppress=rnd(item.suppressDrainTicks*decay)
	if suppress>0: S.DrainSuppressUntil=maxi(S.DrainSuppressUntil,S.CurrentTick)+suppress
	if item.reduceDrainTicks>0:
		S.DrainReduceUntil=S.CurrentTick+item.reduceDrainTicks
		S.DrainReduceMult=item.reduceDrainMult
	if key=="meal": set_flag("meal_today_"+str(S.Day))
	if item.isMeal: S.Today.MealKind=key
	if item.happiness!=0 and (not item.happinessFirstOnly or used==0): change_happiness(item.happiness,item.name)
	reaction.emit("use_"+key)
	sound.emit("ui_success")
	return ""
func change_happiness(delta: float,reason: String) -> float:
	if S.is_empty() or delta==0: return 0
	var before=S.Happiness
	if delta<0:
		var room=maxf(0,C.balance.happiness.dailyNegativeCap-S.Today.HappyNegUsed)
		var planned=minf(-delta,room)
		if planned<=0: return 0
		S.Today.HappyNegUsed+=planned
		S.Happiness=maxf(0,S.Happiness-planned)
	else: S.Happiness=minf(C.balance.happiness.maxValue,S.Happiness+delta)
	if not reason.is_empty(): S.Today.HappyLog.append(reason+" "+("+" if delta>0 else "")+str(delta))
	return S.Happiness-before
func happy_wake():
	var t=S.Today
	t.HappyMorning=S.Happiness
	t.HappyBase=maxi(life_net(),C.balance.happiness.baseFloor)
	t.HappyPnl=0.0
	t.HappyPnlMin=0.0
	t.HappyLossTier=0
	t.HappyMarks.clear()
	for id in S.Stocks: t.HappyMarks[id]=price(id)
func happy_mark():
	if S.is_empty() or hidden_sim: return
	var t=S.Today
	if t.HappyBase<=0: t.HappyBase=maxi(life_net(),C.balance.happiness.baseFloor)
	for id in S.Stocks:
		if t.HappyMarks.has(id) and S.Holdings.has(id) and S.Holdings[id].Qty>0: t.HappyPnl+=S.Holdings[id].Qty*(price(id)-t.HappyMarks[id])
		t.HappyMarks[id]=price(id)
	happy_check_loss()
func happy_fee(fee: int):
	if hidden_sim or fee<=0: return
	S.Today.HappyPnl-=fee
	happy_check_loss()
func happy_check_loss():
	var t=S.Today
	t.HappyPnlMin=minf(t.HappyPnlMin,t.HappyPnl)
	if t.HappyBase<=0: return
	var ratio=maxf(0,-t.HappyPnlMin)/t.HappyBase
	var tier=0
	var total=0.0
	var tiers=C.balance.happiness.lossTiers
	for i in tiers.size():
		if ratio>=tiers[i].minRatio:
			tier=i+1
			total=tiers[i].total
	if tier<=t.HappyLossTier: return
	var already=tiers[int(t.HappyLossTier)-1].total if t.HappyLossTier>0 and t.HappyLossTier<=tiers.size() else 0.0
	t.HappyLossTier=tier
	change_happiness(-(total-already),"투자 손실 %.1f%%"%(ratio*100))
func happy_settle():
	if S.Today.HappyProfitApplied: return
	happy_mark()
	S.Today.HappyProfitApplied=true
	if S.Today.HappyBase>0 and S.Today.HappyPnl>=S.Today.HappyBase*C.balance.happiness.profitRatio: change_happiness(C.balance.happiness.profitBonus,"오늘 투자 수익")
func happy_meal_judgement():
	if S.Today.HappyMealJudged: return
	S.Today.HappyMealJudged=true
	if meal_done():
		S.MissedMealStreak=0
		return
	S.MissedMealStreak+=1
	var h=C.balance.happiness
	var penalty=h.missedMeal
	if S.MissedMealStreak>=h.missedMealStreakDays: penalty+=h.missedMealStreakExtra
	change_happiness(-penalty,"연속 결식" if S.MissedMealStreak>=3 else "결식")
func do_life_action(key: String) -> String:
	var a=data.find(C.balance.happiness.lifeActions,key)
	if a.is_empty(): return "알 수 없는 행동입니다."
	if S.Phase!="night": return "생활 행동은 거래를 마친 뒤에 할 수 있어요."
	if S.Today.LifeAction!=null and S.Today.LifeAction!="": return "오늘 생활 행동은 이미 했어요."
	if S.Cash<a.price: return "현금이 부족합니다."
	S.Cash-=a.price
	S.Today.LifeAction=key
	S.Condition=minf(C.balance.condition.maxValue,S.Condition+a.condition)
	change_happiness(a.happiness,a.name)
	reaction.emit("life_"+key)
	save_game()
	return ""
func skip_job():
	S.Today.JobSkipped=true
	S.Today.MorningChoice="rest"
	if not S.Today.HappyRestApplied:
		S.Today.HappyRestApplied=true
		change_happiness(C.balance.happiness.restBonus,"아침 휴식")
	start_evening()
func extension_due() -> bool:
	if S.is_empty() or S.ExtensionTicks<=0 or S.Phase!="evening" or S.Today.Settled: return false
	if S.Today.Extended or S.Today.ExtensionDeclined or not S.Today.TradingStarted: return false
	return S.CurrentTick>=base_end()-maxi(0,C.balance.market.extensionOfferBeforeTicks) and S.Condition>0
func accept_extension():
	if S.Today.Extended or S.ExtensionTicks<=0: return
	S.Today.Extended=true
	S.Today.ExtensionDeclined=false
	if not S.Today.HappyExtensionApplied:
		S.Today.HappyExtensionApplied=true
		change_happiness(-C.balance.happiness.extension,"연장 거래")
	save_game()
func decline_extension():
	if S.Today.Extended: return
	S.Today.ExtensionDeclined=true
	save_game()

func job_config(kind: String) -> Dictionary: return C.job if kind=="store" else C.job.get(kind,{})
func job_name(kind: String) -> String: return job_config(kind).get("name",JOB_NAMES.get(kind,kind))
func job_unlock_day(kind: String) -> int: return int(job_config(kind).get("unlockDay",1 if kind=="store" else 99))
func job_cost(kind: String) -> float: return job_config(kind).get("conditionCost",10)
func week_of(day: int) -> int: return int((maxi(1,day)-1)/int(C.job.schedule.weekDays))
func schedule_of(day: int) -> Dictionary:
	ensure_schedule_week(week_of(day))
	for sd in S.JobSchedule:
		if sd.Day==day: return sd
	return {}
func jobs_on(day: int) -> Array: return schedule_of(day).get("Jobs",["store"])
func can_plan_day(day: int) -> bool:
	if day<S.Day: return false
	if day==S.Day and (S.Phase!="morning" or S.Today.JobDone or S.Today.JobSkipped): return false
	return jobs_on(day).size()>1
func plan_job(day: int,kind: String):
	if not can_plan_day(day): return
	var sd=schedule_of(day)
	if not sd.Jobs.has(kind): return
	sd.Preferred=null if sd.Preferred==kind else kind
func planned_job(day: int):
	var sd=schedule_of(day)
	return sd.Preferred if sd.get("Preferred")!=null and sd.get("Jobs",[]).has(sd.Preferred) else null
func schedule_label(day: int) -> String:
	var labels=[]
	for kind in jobs_on(day): labels.append(JOB_NAMES.get(kind,kind))
	return " / ".join(labels)
func ensure_schedule_week(week: int):
	var first=week*int(C.job.schedule.weekDays)+1
	for sd in S.JobSchedule:
		if sd.Day==first: return
	S.JobSchedule.append_array(generate_pair_week(week,seed_int()))
	S.JobSchedule.sort_custom(func(a,b): return a.Day<b.Day)
func generate_pair_week(week: int,seed_value: int) -> Array:
	var c=C.job.schedule
	var n=int(c.weekDays)
	var first=week*n+1
	var h=seed_value^((week+7)*Rng.NORMAL_SALT)
	h=h^Rng.urshift(h,31)
	h*=Rng.MUL1
	h=h^Rng.urshift(h,29)
	var rng=DotRandom.new(h&0x7fffffff)
	var prev_pair=""
	for sd in S.JobSchedule:
		if sd.Day==first-1 and sd.Jobs.size()==2: prev_pair=sd.Jobs[0]+"|"+sd.Jobs[1]
	var best=[]
	var best_score=2147483647
	for attempt in 800:
		if best_score<=0: break
		var days=[]
		var offers={}
		var last=prev_pair
		var penalty=0
		for i in n:
			var day=first+i
			var sd=rec("ScheduleDay",{"Day":day,"Rule":2})
			if day==1 and c.firstDayKind!=null and c.firstDayKind!="":
				sd.Jobs.append(c.firstDayKind)
				days.append(sd)
				offers[c.firstDayKind]=offers.get(c.firstDayKind,0)+1
				last=""
				continue
			var low=[]
			var high=[]
			var all=[]
			for kind in JOB_KINDS:
				if day<job_unlock_day(kind): continue
				all.append(kind)
				if job_cost(kind)<=c.lowCostMax: low.append(kind)
				elif job_cost(kind)>=c.highCostMin: high.append(kind)
			var a=""
			var b=""
			if not low.is_empty() and not high.is_empty():
				a=low[rng.next(low.size())]
				b=high[rng.next(high.size())]
			elif all.size()>=2:
				a=all[rng.next(all.size())]
				b=all[rng.next(all.size())]
				while b==a: b=all[rng.next(all.size())]
			else:
				sd.Jobs.append(all[0] if not all.is_empty() else "store")
				days.append(sd)
				last=""
				continue
			if JOB_KINDS.find(a)>JOB_KINDS.find(b):
				var tmp=a
				a=b
				b=tmp
			sd.Jobs=[a,b]
			var pair=a+"|"+b
			if pair==last: penalty+=10
			last=pair
			offers[a]=offers.get(a,0)+1
			offers[b]=offers.get(b,0)+1
			days.append(sd)
		for count in offers.values():
			if count>c.maxOffersPerWeek: penalty+=5*(count-c.maxOffersPerWeek)
		for kind in JOB_KINDS:
			if first+n-1>=job_unlock_day(kind) and offers.get(kind,0)==0: penalty+=20
		if penalty<best_score:
			best_score=penalty
			best=days
	return best
func complete_job(pay: int,kind: String,finished: bool=true,bonus: int=0,mistake=null,elapsed: float=-1) -> int:
	if S.Today.JobDone or S.Phase!="morning": return 0
	S.Today.LogJobSeconds=elapsed
	S.Today.JobBonus=bonus
	S.Today.JobBonusCap=job_config(kind).get("bonusCap",0)
	S.Today.JobMistake=mistake
	var garnish=garnish_job_pay(pay) if pay>0 else 0
	S.Cash+=pay-garnish
	S.Today.JobDone=true
	S.Today.JobKind=kind
	S.Today.JobQuit=not finished
	S.Today.JobPay=pay
	S.Today.JobGarnish=garnish
	S.Today.MorningChoice=kind
	if finished: S.JobCounts[kind]=S.JobCounts.get(kind,0)+1
	S.Condition=maxf(0,S.Condition-job_cost(kind))
	S.Today.JobEndCondition=S.Condition
	start_evening()
	return garnish

func prepare_settlement():
	if S.Today.SettlementPrepared or S.Today.Settled: return
	S.Today.SettlementPrepared=true
	if S.Phase=="morning": S.Phase="evening"
	accrue_interest()
	save_game()
func finalize_settlement() -> Array:
	prepare_settlement()
	if S.Today.Settled: return []
	S.Today.Settled=true
	S.Today.EndedEarly=S.Today.TradingStarted and S.CurrentTick<session_end()
	S.Today.LogSessionEndMinute=minute_of_tick(S.CurrentTick) if S.Today.TradingStarted else -1
	S.Today.LogCloseCondition=S.Condition
	if S.Today.TradingStarted: sound.emit("market_close")
	S.Today.EndInvestable=investable()
	S.Today.EndNetFinancial=net_financial()
	S.Today.EndLifeProgress=life_progress()
	S.CumulativeRealized+=S.Today.Realized
	if S.Today.Trades>0: S.ConsecutiveProfitNights=S.ConsecutiveProfitNights+1 if S.Today.Realized>0 else 0
	happy_settle()
	var stats=compute_stats()
	var new_themes=[]
	for theme in C.theme.themes:
		if S.UnlockedThemes.has(theme.key): continue
		if theme.unlock.items.is_empty() or eval_condition(theme.unlock,stats):
			S.UnlockedThemes.append(theme.key)
			new_themes.append(theme)
	reaction.emit("settle_no_trade" if S.Today.Trades==0 else ("settle_profit" if S.Today.Realized>0 else ("settle_loss" if S.Today.Realized<0 else "settle_flat")))
	S.Phase="night"
	save_game()
	save_meta()
	return new_themes
func compute_stats() -> Dictionary:
	var t=S.Today
	var d={"day":S.Day,"nights_played":S.History.size()+1,"cash":S.Cash,"realized_today":t.Realized,"trades_today":t.Trades,"buys_today":t.Buys,"sells_today":t.Sells,"fees_today":t.FeesPaid,"start_capital":t.StartCapital,"return_today":float(t.Realized)/t.StartCapital if t.StartCapital>0 else NAN,"took_loan_today":int(t.TookLoan),"loan_amount_today":t.LoanAmount,"had_loan_before_today":int(t.HadLoanBefore),"loan_balance":loan_owed(),"loan_overdue":int(S.Loan!=null and S.Loan.Overdue),"loan_cleared_today":int(t.HadLoanBefore and S.Loan==null),"repaid_loan_today":t.RepaidLoan,"repaid_starting_debt_today":t.RepaidStartingDebt,"interest_today":t.InterestCharged,"starting_debt_remaining":S.StartingDebt,"ever_took_loan":int(S.EverTookLoan),"investable_assets":investable(),"holdings_value":holdings_value(),"unrealized_pnl":unrealized(),"net_financial_assets":net_financial(),"net_financial_assets_excluding_starting_debt":life_net(),"cumulative_realized_profit":S.CumulativeRealized,"consecutive_profit_nights":S.ConsecutiveProfitNights,"condition":S.Condition,"condition_stage":stage_index(),"min_condition_today":t.MinCondition,"meal_used_today":item_uses("meal"),"snack_used_today":item_uses("snack"),"drinks_used_today":item_uses("energy_drink"),"ended_early":int(t.EndedEarly),"session_ticks_watched":t.TicksWatched,"session_length":session_end()-session_start(),"rumor_early_profit_today":t.RumorEarlyProfit,"false_rumor_loss_today":t.FalseRumorLoss,"news_chase_loss_today":t.NewsChaseLoss,"articles_read_today":t.ArticlesRead,"posts_read_today":t.PostsRead,"job_done_today":int(t.JobDone),"job_pay_today":t.JobPay,"furniture_owned":S.OwnedItems.size(),"furniture_spent_today":t.FurnitureSpent,"forced_liquidations_today":0,"story_milestones_unlocked":S.StoryUnlocked.size(),"life_net_funds":life_net(),"life_progress":life_progress(),"cumulative_furniture_spent":S.CumulativeFurnitureSpent,"cumulative_starting_debt_repaid":S.CumulativeStartingDebtRepaid,"extended_today":int(t.Extended),"rested_today":int(t.MorningChoice=="rest"),"met_today":int(str(t.MorningChoice).begins_with("meet:")),"meetings_done":S.MeetingsDone.size(),"review_opened_today":int(t.ReviewOpened),"happiness":S.Happiness,"happiness_morning":t.HappyMorning,"meal_done_today":int(meal_done()),"missed_meal_streak":S.MissedMealStreak,"life_action_done_today":int(t.LifeAction!=null and t.LifeAction!="")}
	return d
func eval_condition(cond,stats: Dictionary) -> bool:
	if cond==null: return false
	if cond is Array:
		if cond.is_empty(): return false
		for c in cond:
			if not eval_condition(c,stats): return false
		return true
	if not cond is Dictionary: return false
	if cond.has("items"):
		if cond.items.is_empty(): return false
		if cond.mode==0: return eval_condition(cond.items,stats)
		for c in cond.items:
			if eval_condition(c,stats): return true
		return false
	if cond.has("all"): return eval_condition(cond.all,stats)
	if cond.has("any"):
		for c in cond.any:
			if eval_condition(c,stats): return true
		return false
	if cond.has("not"): return not eval_condition(cond["not"],stats)
	if cond.has("flag"): return has_flag(cond.flag)
	var key=cond.get("stat")
	if key==null or cond.get("value")==null or not stats.has(key) or is_nan(float(stats[key])): return false
	var left=float(stats[key])
	var right=float(cond.value)
	var op=cond.get("op",">=")
	if op is float or op is int: op=[">=",">","<=","<","==","!="][int(op)]
	match op:
		">=": return left>=right
		">": return left>right
		"<=": return left<=right
		"<": return left<right
		"==": return absf(left-right)<1e-9
		"!=": return absf(left-right)>=1e-9
	return false
func unlock_scene(id: String):
	if gallery.Entries.has(id): return
	gallery.Entries[id]=rec("GalleryEntry",{"Id":id,"FirstDay":S.Day,"FirstUnlockedAt":Time.get_date_string_from_system(),"Seen":false})
	S.Today.CutscenesUnlocked.append(id)
func prepare_night() -> Dictionary:
	if S.Phase!="night": return {}
	if S.Today.NightPrepared: return {"scene":S.Today.CutscenePlayed,"story":S.Today.NightStoryMilestone,"new":S.Today.NightCutsceneIsNew}
	happy_meal_judgement()
	var stats=compute_stats()
	var story=check_story_milestone(stats)
	var best={}
	var best_new=false
	var priority=-2147483648
	for scene in C.cutscenes.scenes:
		if not scene.enabled or not scene.repeatable and gallery.Entries.has(scene.id): continue
		if not eval_condition(scene.conditions,stats): continue
		var is_new=not gallery.Entries.has(scene.id)
		if is_new: unlock_scene(scene.id)
		if best.is_empty() or is_new and not best_new or is_new==best_new and scene.priority>priority:
			best=scene
			best_new=is_new
			priority=scene.priority
	S.Today.CutscenePlayed=best.id if not best.is_empty() else C.cutscenes.defaultScene.id
	S.Today.NightStoryMilestone=story
	S.Today.NightCutsceneIsNew=best_new
	S.Today.NightPrepared=true
	save_game()
	save_meta()
	return {"scene":S.Today.CutscenePlayed,"story":story,"new":best_new}
func check_story_milestone(stats: Dictionary):
	var milestones=data.content.story_milestones.duplicate()
	milestones.sort_custom(func(a,b): return a.order<b.order)
	for m in milestones:
		if S.StoryUnlocked.has(m.id): continue
		var prev=m.get("requires_previous_milestone")
		if prev!=null and (not S.StoryUnlocked.has(prev) or not S.StoryChoices.has(prev)): return null
		var required=m.get("requirements",{})
		if required.is_empty(): return null
		for key in required:
			if required[key]==null: return null
			var stat=key.trim_suffix("_min")
			if stat=="cumulative_realized_net_profit": stat="cumulative_realized_profit"
			if not stats.has(stat) or (stats[stat]>required[key] if key.ends_with("_max") else stats[stat]<required[key]): return null
		S.StoryUnlocked.append(m.id)
		S.StoryUnlockedDay[m.id]=S.Day
		return m.id
	return null
func buy_item(id: String) -> String:
	var item=data.item(id)
	if item.is_empty(): return "알 수 없는 가구입니다."
	if S.OwnedItems.has(id): return "이미 보유하고 있어요."
	if S.Cash<item.price: return "현금이 부족합니다."
	S.Cash-=item.price
	S.Today.FurnitureSpent+=item.price
	S.CumulativeFurnitureSpent+=item.price
	S.OwnedItems.append(id)
	S.Equipped[item.slot]=id
	S.Today.LogPurchases.append(item.name+" "+Data.won(item.price))
	if item.price>0 and not S.Today.HappyFurnitureApplied:
		S.Today.HappyFurnitureApplied=true
		change_happiness(C.balance.happiness.firstFurniture,"새 가구")
	sound.emit("ui_success")
	save_game()
	return ""
func equip_item(id: String):
	var item=data.item(id)
	if not item.is_empty() and S.OwnedItems.has(id):
		S.Equipped[item.slot]=id
		save_game()
func day_record(day: int) -> Dictionary:
	if day==S.Day: return S.Today
	for record in S.History:
		if record.Day==day: return record
	return {}
func day_of_tick(tick: int) -> int:
	for day in range(S.SessionStarts.size()-1,-1,-1):
		if tick>=S.SessionStarts[day]: return day
	return 0
func day_tick_range(day: int) -> Array:
	var start=int(S.SessionStarts[day]) if day<S.SessionStarts.size() else int(S.CurrentTick)
	var end=int(S.SessionStarts[day+1]) if day+1<S.SessionStarts.size() and day<S.Day else int(S.CurrentTick)
	return [start,maxi(start,end)]
func next_goal_item() -> Dictionary:
	var best={}
	for item in C.shop.items:
		if S.OwnedItems.has(item.id): continue
		if best.is_empty() or item.price<best.price: best=item
	return best
func available_meeting() -> Dictionary:
	if S.is_empty() or S.Phase!="morning" or S.Today.JobDone or S.Today.JobSkipped: return {}
	var stats=compute_stats()
	for meeting in C.cutscenes.meetings:
		if not meeting.enabled or S.MeetingsDone.has(meeting.id) or S.Day<meeting.minDay: continue
		if meeting.requiresSeenScene!=null and meeting.requiresSeenScene!="" and not gallery.Entries.has(meeting.requiresSeenScene): continue
		if not meeting.conditions.items.is_empty() and not eval_condition(meeting.conditions,stats): continue
		if not data.scene(meeting.sceneId).is_empty(): return meeting
	return {}
func choose_meeting(meeting: Dictionary):
	S.Today.JobSkipped=true
	S.Today.MorningChoice="meet:"+meeting.id
	if not S.MeetingsDone.has(meeting.id): S.MeetingsDone.append(meeting.id)
	if not gallery.Entries.has(meeting.sceneId): gallery.Entries[meeting.sceneId]=rec("GalleryEntry",{"Id":meeting.sceneId,"FirstDay":S.Day,"FirstUnlockedAt":Time.get_date_string_from_system()})
	start_evening()
	save_meta()
func prepare_job_snap() -> Dictionary:
	var t=S.Today
	if not t.JobDone or t.JobQuit or t.JobSnapPlayed or t.JobKind==null or t.JobKind=="": return {}
	var snap=data.find(C.job.snaps,t.JobKind,"kind")
	if snap.is_empty(): return {}
	var scene=data.scene(snap.sceneId)
	if scene.is_empty() or not scene.enabled: return {}
	var first=not S.JobSnapKindsSeen.has(t.JobKind)
	if not first and S.Day-S.JobSnapLastDay<C.job.snapRepeatGapDays: return {}
	var lines=[]
	var perform=t.JobBonusCap>0 and t.JobBonus>=t.JobBonusCap*C.job.snapPerformRatio
	var text=snap.linePerform if perform and snap.linePerform!=null and snap.linePerform!="" else snap.lineNormal
	if text!=null and text!="": lines.append({"speaker":"서하","text":text,"expression":"happy" if perform and S.Happiness>=25 else "normal"})
	if t.JobEndCondition>=0 and t.JobEndCondition<C.job.snapTiredBelow and snap.lineTired!=null and snap.lineTired!="": lines.append({"speaker":"서하","text":snap.lineTired,"expression":"tired"})
	var mistake=t.JobMistake!=null and t.JobMistake!="" and (snap.mistakeKind==null or snap.mistakeKind=="" or str(snap.mistakeKind).split(",").has(t.JobMistake))
	if mistake and snap.lineMistake!=null and snap.lineMistake!="" and lines.size()<3: lines.append({"speaker":"서하","text":snap.lineMistake,"expression":"normal"})
	if lines.is_empty(): return {}
	t.JobSnapPlayed=true
	if first: S.JobSnapKindsSeen.append(t.JobKind)
	S.JobSnapLastDay=S.Day
	if not gallery.Entries.has(scene.id): gallery.Entries[scene.id]=rec("GalleryEntry",{"Id":scene.id,"FirstDay":S.Day,"FirstUnlockedAt":Time.get_date_string_from_system()})
	save_meta()
	save_game()
	var result=scene.duplicate(true)
	result.lines=lines
	return result
