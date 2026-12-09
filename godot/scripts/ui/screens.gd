extends RefCounted
const Data=preload("res://scripts/core/data.gd")
var main
var g
var gallery_open=false
var shop_open=false
var schedule_open=false
var care_mode=""
var shop_slot="desk"
var active=""
var minimized=false
var running=[]
var overlay=""
var speed=1.0
var tutorial_key=""
var tutorial_step=0
var end_prompt=-1
var extension_prompt=-1
var condition_prompt=-1
var stock_tab="trade"
var symbol=""
var timeframe=1
var visible_candles=60
var scroll_back=0
var qty=1
var review_open=false
var review_symbol=""
var browser_site="home"
var news_selection=""
var post_selection=""
var only_watch=false
var album_category="all"
var borrow_amount=100000
var journal_day=1
var memo_open=false
var memo_trade=-1
var story_id=""
const GUIDE_LABELS=["편의점에 출근하거나, 오늘은 쉬기","컴퓨터를 켜서 바탕화면 보기","인터넷에서 기사 하나, 게시글 하나 읽기","증권 앱에서 직접 사 보거나, 지켜보기만 하기","결산하고 오늘의 결과 확인하기","가구를 살지 아껴 둘지 정하고 잠자기"]
const GUIDE_IDS=["job","computer","read","stock","settle","sleep"]

func _init(root):
	main=root
	g=root.g
func state() -> Dictionary: return g.S
func guide_done() -> Array:
	var today=g.S.Today
	return [today.JobDone or today.JobSkipped,g.has_flag("guide_computer"),today.ArticlesRead>=1 and today.PostsRead>=1,today.Trades>0 or today.TicksWatched>=15,today.Settled,false]
func update_guide():
	if g.S.Day!=1 or g.has_flag("guide_hidden"): return
	var done=guide_done()
	for i in done.size():
		var key="guide_done_"+GUIDE_IDS[i]
		if done[i] and not g.has_flag(key):
			g.set_flag(key)
			main.toast("할 일 완료: "+GUIDE_LABELS[i]+"\n다음: "+GUIDE_LABELS[done.find(false)])
func guide_text(key: String) -> String:
	var done=guide_done()
	var next=done.find(false)
	match key:
		"guide_title": return "오늘 할 일  %d/%d"%[done.count(true),done.size()]
		"guide_now": return "▶ "+GUIDE_LABELS[next]
		"guide_next":
			for i in range(next+1,done.size()):
				if not done[i]: return "다음: "+GUIDE_LABELS[i]
		"guide_list":
			var lines=[]
			for i in done.size(): lines.append(("●  " if done[i] else "▶  " if i==next else "○  ")+GUIDE_LABELS[i])
			return "\n".join(lines)
	return ""
func enter_home():
	shop_open=false
	schedule_open=false
	care_mode=""
func index_at(list: Array,index: int, fallback = null): return list[index] if index>=0 and index<list.size() else fallback
func app_name(id: String) -> String: return g.data.find(g.C.theme.apps,id).get("name",id)
func open_app(id: String):
	if id=="journal" and (active!="journal" or minimized):
		journal_day=int(g.S.Trades.back().Day if not g.S.Trades.is_empty() else g.S.Day)
		memo_open=false
		review_symbol=first_traded_symbol(journal_day)
	if not running.has(id): running.append(id)
	active=id
	minimized=false
	if id in ["stock","browser"] and not g.has_flag("tutorial_"+id):
		var tutorial=g.data.find(g.C.dialogue.tutorial,id)
		if not tutorial.get("lines",[]).is_empty():
			tutorial_key=id
			tutorial_step=0
			overlay="tutorial"
func tutorial_line() -> Dictionary:
	return index_at(g.data.find(g.C.dialogue.tutorial,tutorial_key).get("lines",[]),tutorial_step,{})
func update_desktop():
	var S=state()
	if S.is_empty(): return
	var desktop=main.source_roots.get("DesktopScreen")
	if desktop!=null:
		var fields=desktop.unity_components.DesktopScreen
		for id in ["stock","browser","finance","album","settings","journal"]:
			var key="app"+id.capitalize()
			var node=main.by_ref(fields.get(key,{}))
			if node!=null: node.visible=active==id and not minimized and running.has(id)
	if overlay=="tutorial" and tutorial_line().is_empty():
		g.set_flag("tutorial_"+tutorial_key)
		overlay=""
	if symbol=="" or not S.Stocks.has(symbol): symbol=index_at(S.Watchlist,0,"")
	if review_symbol=="": review_symbol=symbol
	if S.Phase=="evening" and not S.Today.Settled and S.Condition<=0 and condition_prompt!=S.Day and main.modal.is_empty():
		condition_prompt=S.Day
		g.user_paused=true
		main.show_modal("컨디션 소진","더 이상 집중할 수 없어요. 시장은 멈춰 있습니다.\n회복 수단을 쓰고 이어가거나, 오늘 거래를 마칠 수 있어요.",[{"label":"회복하기","callback":func(): overlay="condition";condition_prompt=-1},{"label":"오늘 거래 종료","callback":open_settlement}])
	if g.extension_due() and extension_prompt!=S.Day and main.modal.is_empty() and overlay=="":
		extension_prompt=S.Day
		main.show_modal("연장 거래","곧 오늘 장이 마감돼요 (24:00).\n원하면 %s까지 %d분 더 거래할 수 있어요. 연장 구간은 컨디션이 분당 %.2f씩 줄어요.\n연장하지 않아도 보유 주식은 다음 날로 넘어가고, 연장 중에도 언제든 결산할 수 있어요."%[Data.clock(S.SessionStartMinute+S.TicksPerDay+S.ExtensionTicks),S.ExtensionTicks,g.C.balance.condition.extensionDrainPerTick],[{"label":"기본 마감대로","callback":g.decline_extension},{"label":"연장 신청","callback":g.accept_extension}])
	if S.Phase=="evening" and not S.Today.Settled and S.CurrentTick>=g.session_end() and end_prompt!=S.Day and main.modal.is_empty():
		end_prompt=S.Day
		g.reaction.emit("session_end")
		main.show_modal("연장 거래 마감" if S.Today.Extended else "장 마감","오늘의 거래 세션이 끝났습니다. 보유 주식은 다음 날로 넘어갑니다.",[{"label":"조금 더 둘러보기","callback":func(): pass},{"label":"결산하기","callback":open_settlement}])
func start_new():
	g.new_game()
	active=""
	running=[]
	symbol=""
	end_prompt=-1
	extension_prompt=-1
	condition_prompt=-1
	main.modal={}
	if not g.C.dialogue.intro.lines.is_empty(): main.play_scene(g.C.dialogue.intro,false,func(): g.S.Flags.erase("intro_pending");main.go("HomeScreen"))
	else: main.go("HomeScreen")
func start_trading():
	g.ensure_trading_started()
	g.user_paused=false
	open_app("stock")
	g.save_game()
func open_settlement():
	g.prepare_settlement()
	review_open=false
	main.modal={}
	overlay=""
	main.go("SettlementScreen")
func after_job():
	var snap=g.prepare_job_snap()
	if snap.is_empty(): main.go("HomeScreen")
	else: main.play_scene(snap,false,func(): main.go("HomeScreen"))
func go_bed():
	var already_prepared=g.S.Today.NightPrepared
	var result=g.prepare_night()
	if not already_prepared and not g.S.Today.CutscenesUnlocked.is_empty():
		g.sound.emit("unlock")
		for id in g.S.Today.CutscenesUnlocked:
			if id!=result.get("scene"): main.toast("새 장면 해금: "+g.data.scene(id).get("title",id)+" (밤의 기록에서 다시 보기)")
	if result.get("story")!=null and not g.S.StoryChoices.has(result.story):
		story_id=result.story
		main.go("StoryScreen")
		return
	var scene=g.data.scene(result.get("scene"))
	var skip=g.settings.SkipDefaultBedtime and scene.get("id")==g.C.cutscenes.defaultScene.id
	var entry=g.gallery.Entries.get(scene.get("id",""),{})
	if g.settings.AutoSkipSeenCutscenes and not result.get("new",false) and entry.get("Seen",false): skip=true
	if scene.is_empty() or skip:
		g.sleep()
		main.go("HomeScreen")
	else: main.play_scene(scene,false,func(): g.sleep();main.go("HomeScreen"))
func on_bed():
	var S=state()
	if S.Phase=="night":
		if S.Today.NightPrepared or g.meal_done(): go_bed()
		else: main.show_modal("아직 저녁을 안 먹었어요","안 먹고 자면 행복도가 줄어요. 무료 비상식도 있어요.",[{"label":"식사 챙기기","callback":func(): care_mode="food"},{"label":"그냥 잠자기","callback":go_bed}])
	elif S.Phase=="evening": main.confirm("오늘 거래 종료","보유 주식과 부채를 확인하고 결산으로 넘어갑니다.","결산하기",open_settlement)
	else: main.toast("아침에는 알바를 하거나 쉬기를 선택하세요.")
func care_items() -> Array:
	if care_mode=="job": return g.jobs_on(g.S.Day)
	if care_mode=="life": return g.C.balance.happiness.lifeActions
	var result=[]
	for item in g.C.balance.condition.items:
		if item.isMeal: result.append(item)
	return result
func shop_items() -> Array:
	var result=[]
	for item in g.C.shop.items:
		if item.slot==shop_slot: result.append(item)
	return result
func schedule_first() -> int: return g.week_of(g.S.Day+(1 if g.S.Phase=="night" else 0))*int(g.C.job.schedule.weekDays)+1
func current_line() -> Dictionary: return index_at(main.scene_data.get("lines",[]),main.scene_line,{})
func portrait(expression,standing: bool=false):
	var e=g.data.find(g.C.dialogue.expressions,str(expression) if expression!=null else "normal")
	if e.is_empty(): e=g.data.find(g.C.dialogue.expressions,"normal")
	return g.data.texture(e.get("standing" if standing else "portrait"))
func current_image():
	var line=current_line()
	var tex=g.data.texture(line.get("image"))
	return tex if tex!=null else g.data.texture(main.scene_data.get("image"))
func happiness_stage() -> String:
	var h=g.S.Happiness
	return "만족" if h>=70 else ("평상" if h>=40 else ("우울한 기분" if h>=20 else "기운 없음"))
func change_text(st: Dictionary) -> String:
	if st.is_empty(): return ""
	var diff=st.Price-st.PrevClose
	return "%s %s (%s)"%[arrow(diff),Data.won(absf(diff)).trim_suffix("원"),pct(diff/st.PrevClose if st.PrevClose>0 else 0)]
func arrow(diff: float) -> String: return "▲" if diff>0 else ("▼" if diff<0 else "-")
func pct(value: float) -> String: return ("+" if value>0 else "")+"%.2f%%"%(value*100)
func updown(diff: float) -> String: return "up" if diff>0 else ("down" if diff<0 else "text_dim")

func text(source: String,key: String,index: int,list: String):
	if source=="AlbumView": return album_text(key,index,list)
	if source=="TitleScreen":
		return {"title":"두근두근 트레이딩","subtitle":"","new_label":"새 게임","root":"버전 0.1 · Ctrl+I Unity 저장 가져오기"}.get(key)
	if source=="CutscenePlayer":
		var line=current_line()
		match key:
			"title": return main.scene_data.get("title","")
			"speaker": return line.get("speaker","")
			"text": return str(line.get("text","")).left(int(main.scene_chars))
			"progress": return "%d / %d  ▶ 클릭"%[main.scene_line+1,main.scene_data.get("lines",[]).size()]
			"replay_label": return "다시 보기" if main.scene_replay else ""
			"screen_headline","screen_caption":
				var details=cutscene_overlay()
				return details.get(key,"")
			"image_hint": return ""
		return null
	if state().is_empty(): return null
	var S=state()
	var t=S.Today
	if source=="HomeScreen":
		if key.begins_with("slotname:"): return g.data.find(g.C.shop.slots,key.get_slice(":",1),"id").get("name","")
		if key.begins_with("sch_"): return schedule_text(key)
		match key:
			"day_phase": return "%d일차 · %s"%[S.Day,{"morning":"아침","evening":"저녁 준비","night":"밤 · 생활 시간"}.get(S.Phase,S.Phase)]
			"cash": return Data.won(S.Cash)
			"holdings": return Data.won(g.holdings_value())
			"investable": return Data.won(g.investable())
			"starting_debt": return Data.won(S.StartingDebt)
			"loan": return Data.won(g.loan_owed())
			"condition_text": return "컨디션  %d · %s"%[round(S.Condition),g.stage().name]
			"happiness_text": return "행복도  %d · %s"%[round(S.Happiness),happiness_stage()]
			"door_label": return "아침 알바 ("+g.schedule_label(S.Day)+")" if S.Phase=="morning" else "문"
			"bed_label": return "잠자기" if S.Phase=="night" else "침대"
			"sleep_label": return "잠자기 → %d일차  (내일 %s)"%[S.Day+1,g.schedule_label(S.Day+1)]
			"job_label": return "아침 알바: "+g.job_name(g.jobs_on(S.Day)[0]) if g.jobs_on(S.Day).size()==1 else "아침 알바 고르기 ("+g.schedule_label(S.Day)+")"
			"computer_label": return "컴퓨터 켜기 (장 시작 전)" if S.Phase=="morning" else ("컴퓨터 켜기 (거래 준비)" if not t.TradingStarted else ("컴퓨터로 돌아가기 (거래 계속)" if not t.Settled else "컴퓨터 켜기 (기록 보기)"))
			"food_label": return "식사 완료" if g.meal_done() else "식사하기 (아직 안 먹음)"
			"life_label": return "생활 행동 (산책·휴식·취미)" if t.LifeAction==null or t.LifeAction=="" else "생활 행동 완료"
			"goal":
				var goal=g.next_goal_item()
				return goal.name+" · "+Data.won(goal.price)+("  (구매 가능)" if S.Cash>=goal.price else "") if not goal.is_empty() else ""
			"care_title": return {"food":"오늘의 식사","job":"오늘 아침 알바 고르기","life":"마감 후 생활 행동"}.get(care_mode,"")
			"care_note": return "하루 한 번, 한 종류만 먹을 수 있어요. 안 먹고 자면 행복도가 6 줄어요. 비상식은 무료예요." if care_mode=="food" else ("하나만 할 수 있고, 끝까지 근무하면 실수해도 기본급은 받아요." if care_mode=="job" else "하루에 하나만 고를 수 있어요.")
			"ci_name","ci_desc","ci_effect","ci_price": return care_text(key,index)
			"shop_cash": return "현금 "+Data.won(S.Cash)
			"slot_name": return index_at(g.C.shop.slots,index,{}).get("name","")
			"i_name","i_desc","i_price":
				var item=index_at(shop_items(),index,{})
				if item.is_empty(): return ""
				return item.name if key=="i_name" else (item.description if key=="i_desc" else ("보유 중" if S.OwnedItems.has(item.id) else Data.won(item.price)+"   ·   구매 후 남는 현금 "+Data.won(S.Cash-item.price)))
			"standing_label": return "윤서하 입상 ("+main.expression()+")"
			"bubble_text": return main.bubble
			"guide_title","guide_now","guide_next": return guide_text(key)
			"meet_label": return g.available_meeting().get("buttonLabel","")
	elif source=="DesktopScreen":
		if key.begins_with("appname:"): return app_name(key.get_slice(":",1))
		match key:
			"topleft": return "%d일차 · %s   |   %s"%[S.Day,"아침" if S.Phase=="morning" else ("밤" if S.Phase=="evening" else "밤 (결산 완료)"),g.clock_of(S.CurrentTick)]
			"condition_chip": return "컨디션 %d · %s"%[round(S.Condition),g.stage().name]
			"market_status":
				if S.Phase=="morning": return "장 시작 전"
				if t.Settled or S.Phase=="night": return "오늘 거래 종료"
				if S.CurrentTick>=g.session_end(): return "장 마감"
				if not t.TradingStarted: return "개장 준비 · 시장 정지"
				if main.market_speed()==g.C.balance.market.browseSpeed: return ("회복 품목 고르는 중" if overlay=="condition" else "정보 탐색 중")+" · 시장 ×0.35 진행"
				if main.market_speed()>0: return "연장 거래 중" if g.in_extension() else ("거래 진행 중" if active=="stock" else "거래 진행 중 · 시장 ×1")
				return "일시정지 (Space)" if g.user_paused else "시장 정지"
			"pause_label": return "▶ 재개" if g.user_paused else "❚❚ 정지"
			"window_title": return app_name(active)
			"bubble_text": return main.bubble
			"run_name": return app_name(index_at(running,index,""))
			"cp_value": return "%d / %d · %s"%[round(S.Condition),g.C.balance.condition.maxValue,g.stage().name]
			"cp_now": return "지금: "+g.stage().effectText
			"cp_next":
				var next=index_at(g.C.balance.condition.stages,g.stage_index()+1,{})
				return "다음 단계(%s, %d 미만): %s"%[next.name,next.min,next.effectText] if not next.is_empty() else ""
			"cp_cash": return "회복 (현금 "+Data.won(S.Cash)+")"
			"it_name","it_desc":
				var item=index_at(g.C.balance.condition.items,index,{})
				if item.is_empty(): return ""
				return item.name+" · "+Data.won(item.price) if key=="it_name" else item.description+"  (오늘 %d/%d)"%[g.item_uses(item.key),item.limitPerNight]
			"tut_text": return tutorial_line().get("text","")
			"tut_step": return "안내 %d / %d  (시장 정지 중)"%[tutorial_step+1,g.data.find(g.C.dialogue.tutorial,tutorial_key).get("lines",[]).size()]
			"tut_next_label": return "시작하기" if tutorial_step+1>=g.data.find(g.C.dialogue.tutorial,tutorial_key).get("lines",[]).size() else "다음"
			"guide_title","guide_list": return guide_text(key)
	elif source=="StockApp": return stock_text(key,index,list)
	elif source=="BrowserApp": return browser_text(key,index,list)
	elif source=="FinanceApp": return finance_text(key,index,list)
	elif source=="SettlementScreen": return settlement_text(key,index,list)
	elif source=="AlbumView": return album_text(key,index,list)
	elif source=="SettingsApp": return settings_text(key,index,list)
	elif source=="JournalApp": return journal_text(key,index,list)
	elif source=="StoryScreen":
		var milestone=g.data.find(data_story(),story_id,"id")
		return {"title":milestone.get("title",""),"subtitle":"새 이야기 구간","placeholder":g.C.dialogue.system.storyPlaceholder,"ch_label":index_at(milestone.get("choices",[]),index,{}).get("label","")}.get(key)
	return null

func care_text(key: String,index: int) -> String:
	var items=care_items()
	if index<0 or index>=items.size(): return ""
	if care_mode=="job":
		var kind=items[index]
		var c=g.job_config(kind)
		match key:
			"ci_name": return g.job_name(kind)+("  · 계획한 알바" if g.planned_job(g.S.Day)==kind else "")
			"ci_desc": return "퇴근 컨디션 %d → 기본 장 마감 예상 %d\n%s"%[maxf(0,g.S.Condition-c.conditionCost),maxf(0,g.S.Condition-c.conditionCost-g.S.TicksPerDay*g.C.balance.condition.drainPerTick),c.get("description","손님 상품을 스캔하고 결제·거스름돈을 처리해요.")]
			"ci_effect": return "기본급 %s · 보너스 최대 %s · 컨디션 −%d · %d초"%[Data.won(c.basePay),Data.won(c.bonusCap),c.conditionCost,c.durationSeconds]
			"ci_price": return "완료 %d회"%g.S.JobCounts.get(kind,0)
	var item=items[index]
	match key:
		"ci_name": return item.name
		"ci_desc": return item.description
		"ci_effect": return "컨디션 +%d · 행복도 +%d"%[item.get("restore",item.get("condition",0)),item.happiness]
		"ci_price": return Data.won(item.price) if item.price>0 else "무료"
	return ""
func schedule_text(key: String) -> String:
	var first=schedule_first()
	if key=="sch_title": return "%s  ·  %d주차 (%d~%d일차)"%[g.C.job.schedule.title,g.week_of(first)+1,first,first+int(g.C.job.schedule.weekDays)-1]
	if key=="sch_note": return g.C.job.schedule.note
	if key=="sch_total": return "이번 주 알바 수입 계획: "+week_plan_text(first)
	var parts=key.split(":")
	if parts.size()<2: return ""
	var day=first+int(parts[1])
	var jobs=g.jobs_on(day)
	if key.begins_with("sch_opt"):
		var kind=index_at(jobs,int(parts[2]),"")
		if kind=="": return ""
		var c=g.job_config(kind)
		if key.begins_with("sch_opt_info:"): return "기본급 %.1f만 · 최대 %.1f만\n컨디션 −%d · 마감 예상 %d"%[c.basePay/10000.0,(c.basePay+c.bonusCap)/10000.0,c.conditionCost,maxf(0,100-c.conditionCost-g.S.TicksPerDay*g.C.balance.condition.drainPerTick)]
		return g.job_name(kind)+("  (계획)" if g.planned_job(day)==kind else "")
	if parts[0]=="sch_day": return "%d일차%s"%[day,"  · 오늘" if day==g.S.Day else ("  · 내일" if day==g.S.Day+1 else "")]
	if parts[0]=="sch_state":
		var rec=g.day_record(day)
		if not rec.is_empty() and rec.JobDone: return "그만둠" if rec.JobQuit else "완료 · "+g.JOB_NAMES.get(rec.JobKind,"")
		if day<g.S.Day or not rec.is_empty() and rec.JobSkipped: return "쉼"
		var planned=g.planned_job(day)
		return "계획: "+g.JOB_NAMES[planned] if planned!=null else ("눌러서 미리 고르기" if g.can_plan_day(day) else "")
	return ""
func week_plan_text(first: int) -> String:
	var minimum=0
	var maximum=0
	var earned=0
	var planned=0
	for day in range(first,first+int(g.C.job.schedule.weekDays)):
		var rec=g.day_record(day)
		if not rec.is_empty() and (rec.JobDone or day<g.S.Day):
			var pay=rec.JobPay if rec.JobDone else 0
			earned+=pay
			minimum+=pay
			maximum+=pay
			continue
		var jobs=g.jobs_on(day)
		var kind=jobs[0] if jobs.size()==1 else g.planned_job(day)
		if kind==null: continue
		planned+=1
		minimum+=g.job_config(kind).basePay
		maximum+=g.job_config(kind).basePay+g.job_config(kind).bonusCap
	return "%s ~ %s  (지금까지 받은 급여 %s · 남은 날 중 정한 날 %d일, 고르지 않은 날은 빼고 셈)"%[Data.won(minimum),Data.won(maximum),Data.won(earned),planned]

const OPTIONS={"reactions":"Reactions","skip_seen":"AutoSkipSeenCutscenes","skip_default":"SkipDefaultBedtime","exact":"ShowExactConditions","markers":"ShowNewsMarkers","confirm":"OrderConfirm"}
const TEXT_SPEEDS=[0.5,1.0,1.5,2.0,4.0]
func flag(source: String,key: String,index: int,list: String) -> bool:
	if source=="TitleScreen": return g.has_save() if key=="has_save" else gallery_open if key=="gallery_open" else false
	if source=="CutscenePlayer":
		match key:
			"has_image": return current_image()!=null
			"no_image": return current_image()==null
			"character_layer": return main.scene_data.get("useCharacterLayer",false)
			"has_portrait": return false
			"replay": return main.scene_replay
			"has_speaker": return current_line().get("speaker")!=null and current_line().get("speaker")!=""
			"has_lines": return not main.scene_data.get("lines",[]).is_empty()
			"screen_overlay": return not cutscene_overlay().is_empty() and current_image()!=null
		return false
	if source=="SettingsApp":
		if key.begins_with("opt:"): return g.settings.get(OPTIONS.get(key.get_slice(":",1),""),false)
		if key=="ts_selected": return g.settings.TextSpeed==index_at(TEXT_SPEEDS,index,-1)
		var theme=index_at(g.C.theme.themes,index,{})
		var unlocked=not theme.is_empty() and not g.S.is_empty() and g.S.UnlockedThemes.has(theme.key)
		var is_active=not theme.is_empty() and g.S.get("ActiveTheme",g.C.theme.defaultTheme)==theme.key
		if key=="th_unlocked": return unlocked
		if key=="th_locked": return not unlocked
		if key=="th_active": return is_active
		if key=="th_can_apply": return unlocked and not is_active
		if key.begins_with("vol_can_down:"): return channel(key.get_slice(":",1))>0.001
		if key.begins_with("vol_can_up:"): return channel(key.get_slice(":",1))<0.999
	if source=="AlbumView":
		var scene=index_at(album_scenes(),index,{})
		if key=="has_run": return not g.S.is_empty()
		if key=="s_locked": return not scene.is_empty() and not g.gallery.Entries.has(scene.id)
		if key=="s_new": return not scene.is_empty() and g.gallery.Entries.has(scene.id) and not g.gallery.Entries[scene.id].Seen
		if key=="cat_selected": return index_at(album_categories(),index,{}).get("key","")==album_category
		if key=="st_open": return g.S.get("StoryUnlocked",[]).has(index_at(data_story(),index,{}).get("id"))
	if g.S.is_empty(): return false
	var S=state()
	var t=S.Today
	if source=="HomeScreen":
		var parts=key.split(":")
		if parts[0]=="slot_visible":
			return S.Equipped.has(parts[1]) or g.data.find(g.C.shop.slots,parts[1],"id").get("showEmpty",false)
		if parts[0]=="sch_today": return schedule_first()+int(parts[1])==S.Day
		if parts[0] in ["sch_opt_has","sch_opt_can"]:
			var day=schedule_first()+int(parts[1])
			return int(parts[2])<g.jobs_on(day).size() and (parts[0]=="sch_opt_has" or g.can_plan_day(day))
		var during_market=S.Phase=="evening" and t.TradingStarted and not t.Settled
		match key:
			"morning","evening","night": return S.Phase==key
			"not_morning": return S.Phase!="morning"
			"has_meeting": return not g.available_meeting().is_empty()
			"guide_visible": return S.Day==1 and not g.has_flag("guide_hidden")
			"has_loan": return S.Loan!=null
			"has_goal": return not g.next_goal_item().is_empty()
			"bubble": return main.bubble_time>0
			"shop_open": return shop_open
			"care_open": return care_mode!=""
			"schedule_open": return schedule_open
			"life_allowed": return S.Phase=="night"
			"shop_allowed","food_allowed": return not during_market
			"market_paused_home": return during_market and g.market_open()
			"slot_selected": return index_at(g.C.shop.slots,index,{}).get("id")==shop_slot
			"ci_can":
				var item=index_at(care_items(),index,null)
				if item==null: return false
				if care_mode=="job": return S.Phase=="morning" and not t.JobDone and g.jobs_on(S.Day).has(item)
				return S.Cash>=item.price and (not g.meal_done() if care_mode=="food" else S.Phase=="night" and (t.LifeAction==null or t.LifeAction==""))
			"i_equipped","i_owned","i_buyable","i_can_buy":
				var item=index_at(shop_items(),index,{})
				if item.is_empty(): return false
				match key:
					"i_equipped": return S.Equipped.get(item.slot)==item.id
					"i_owned": return S.OwnedItems.has(item.id) and S.Equipped.get(item.slot)!=item.id
					"i_buyable": return not S.OwnedItems.has(item.id)
					"i_can_buy": return not S.OwnedItems.has(item.id) and S.Cash>=item.price
	elif source=="DesktopScreen":
		match key:
			"window_open": return active!="" and not minimized and running.has(active)
			"can_pause": return g.market_open()
			"bubble": return main.bubble_time>0
			"ov_condition": return overlay=="condition"
			"ov_menu": return overlay=="menu"
			"ov_tutorial": return overlay=="tutorial"
			"can_start_trading": return S.Phase=="evening" and not t.TradingStarted and not t.Settled and S.Condition>0
			"paused_cover": return g.user_paused and g.market_open() and t.TradingStarted and overlay!="tutorial" and active!="settings"
			"can_end_day": return S.Phase!="night" and not t.Settled
			"guide_visible": return S.Day==1 and not g.has_flag("guide_hidden")
			"run_active": return index_at(running,index)==active and not minimized
			"it_can":
				var item=index_at(g.C.balance.condition.items,index,{})
				return not item.is_empty() and S.Phase!="night" and g.recovery_reason(item.key).is_empty()
	elif source=="StockApp":
		if key.begins_with("tab_is:"): return stock_tab==key.get_slice(":",1)
		match key:
			"has_reason": return not g.trade_reason().is_empty()
			"can_buy": return g.trade_reason().is_empty() and symbol!="" and qty>0 and qty<=g.max_buy_qty(symbol)
			"can_sell": return g.trade_reason().is_empty() and qty>0 and qty<=S.Holdings.get(symbol,{}).get("Qty",0)
			"has_holding": return S.Holdings.has(symbol)
			"chart_scrolled": return scroll_back>0
			"markers_on": return g.settings.ShowNewsMarkers
			"no_holdings": return S.Holdings.is_empty()
			"no_history": return S.Trades.is_empty()
			"w_selected": return index_at(S.Watchlist,index)==symbol
			"sp_selected": return index_at(g.C.balance.market.speedOptions,index,-1)==speed
			"tf_selected": return index_at([1,5,15],index,-1)==timeframe
	elif source=="BrowserApp":
		if key.begins_with("site_is:"): return browser_site==key.get_slice(":",1)
		match key:
			"only_watch": return only_watch
			"news_has_sel": return not g.feed_by_id(news_selection).is_empty()
			"news_no_sel": return g.feed_by_id(news_selection).is_empty()
			"post_has_sel": return not g.feed_by_id(post_selection).is_empty()
			"post_no_sel": return g.feed_by_id(post_selection).is_empty()
			"news_empty": return feed_list("news").is_empty()
			"posts_empty": return feed_list("post").is_empty()
			"nd_has_stock","pd_has_stock": return S.Stocks.has(g.feed_by_id(news_selection if key=="nd_has_stock" else post_selection).get("CompanyId"))
			"n_unread","p_unread","n_selected","p_selected":
				var f=index_at(feed_list("news" if key.begins_with("n_") else "post"),index,{})
				return not f.is_empty() and (not f.Read if key.ends_with("unread") else f.Id==(news_selection if key.begins_with("n_") else post_selection))
	elif source=="SettlementScreen":
		if key=="review_open": return review_open
		if key=="has_loan": return S.Loan!=null
		if key=="has_repaid": return t.RepaidLoan+t.RepaidStartingDebt>0
		if key=="can_repay": return S.Cash>0
		if key=="rv_tab_selected": return index_at(S.Tradable,index)==review_symbol
	elif source=="FinanceApp":
		if key=="has_loan": return S.Loan!=null
		if key=="no_loan": return S.Loan==null
		if key=="has_reason": return not g.borrow_reason().is_empty()
		if key=="can_borrow": return g.borrow_reason().is_empty()
		if key=="can_repay_debt": return S.Cash>0 and S.StartingDebt>0
		if key=="can_repay_loan": return S.Cash>0 and g.loan_owed()>0
		if key=="am_selected": return index_at(Data.numbers(g.C.balance.loan.amountOptions),index)==borrow_amount
	elif source=="JournalApp":
		if key=="jr_empty": return review_entries(journal_day,review_symbol).is_empty()
		if key=="jr_has_trades": return not journal_trades().is_empty()
		if key=="jr_memo_open": return memo_open
		if key=="jr_day_selected": return journal_day==int(S.Day)-index
		if key=="jr_tab_selected": return index_at(S.Tradable,index)==review_symbol
	return false

func value(source: String,key: String,_index: int,_list: String) -> float:
	if g.S.is_empty(): return 0
	if key in ["condition","cp_frac"]: return g.S.Condition/g.C.balance.condition.maxValue
	if key=="happiness": return g.S.Happiness/g.C.balance.happiness.maxValue
	if source=="FinanceApp" and key=="debt_frac": return 1-float(g.S.StartingDebt)/maxf(1,g.C.balance.debt.startingDebt)
	return 0
func color(source: String,key: String,index: int,list: String):
	if source=="ModalLayer": return "accent" if key=="b_color" else "text_on_accent"
	if source=="SettingsApp":
		var t=index_at(g.C.theme.themes,index,{})
		if not t.is_empty(): return g.data.theme_color("desktop_top" if key=="th_top" else "desktop_bottom",t.key)
	if g.S.is_empty(): return null
	var S=state()
	if source=="HomeScreen":
		if key=="loan_color": return "danger" if S.Loan!=null and S.Loan.Overdue else "text"
		if key=="happiness_color": return "mint" if S.Happiness>=40 else ("warning" if S.Happiness>=20 else "danger")
		if key.begins_with("sch_color:"): return "panel_alt" if schedule_first()+int(key.get_slice(":",1))<S.Day else "#F7F8FC"
		if key.begins_with("sch_opt_color:"):
			var day=schedule_first()+int(key.get_slice(":",1))
			var kind=index_at(g.jobs_on(day),int(key.get_slice(":",2)),"")
			return "selected" if g.planned_job(day)==kind else "#FFFFFF"
	if source=="DesktopScreen" and key=="status_dot": return "mint_text" if main.market_speed()>0 else "warning"
	if source=="StockApp":
		var id=symbol
		if key=="w_color": id=index_at(S.Watchlist,index,"")
		if key=="h_color": id=index_at(S.Holdings.keys(),index,"")
		if key in ["change_color","w_color"]: return updown(g.price(id)-S.Stocks.get(id,{}).get("PrevClose",0))
		if key in ["pnl_color","h_color"]: return updown(g.price(id)-S.Holdings.get(id,{}).get("AvgCost",g.price(id)))
		var trade=index_at(S.Trades,S.Trades.size()-1-index,{})
		if key=="t_side_color": return "down" if trade.get("Side")=="sell" else "up"
		if key=="t_real_color": return updown(trade.get("Realized",0))
	if source=="BrowserApp":
		var f=index_at(feed_list("news" if key.begins_with("n_") else "post"),index,{})
		if key=="p_cat_color": return "pink" if f.get("CompanyId")!=null else "mint"
		return "text_dim" if f.get("Read",false) else "text"
	if source=="SettlementScreen" and key=="r_color": return index_at(settlement_rows(list),index,["","","text"])[2]
	if key=="net_color": return updown(g.net_financial())
	if key=="loan_due_color": return "danger" if S.Loan!=null and S.Loan.Overdue else "text"
	return null
func sprite(source: String,key: String,index: int,_list: String):
	if source=="CutscenePlayer":
		if key=="image": return current_image()
		if key=="standing":
			var own=g.data.texture(main.scene_data.get("characterOverride"))
			return own if own!=null else portrait(current_line().get("expression","normal"),true)
		return null
	if source=="BrowserApp": return g.data.texture(g.C.names.sites.news.logo if key=="news_logo" else g.C.names.sites.community.logo)
	if source=="AlbumView": return g.data.texture(index_at(album_scenes(),index,{}).get("image"))
	if source=="DesktopScreen":
		if key.begins_with("icon:"): return g.data.texture(g.data.find(g.C.theme.apps,key.get_slice(":",1)).get("icon"))
		if key=="window_icon": return g.data.texture(g.data.find(g.C.theme.apps,active).get("icon"))
		if key=="wallpaper": return g.data.texture(g.data.find(g.C.theme.themes,g.S.get("ActiveTheme",g.C.theme.defaultTheme)).get("wallpaper"))
		if key=="tut_portrait": return portrait(tutorial_line().get("expression","normal"))
		if key=="portrait": return portrait(main.expression())
	if g.S.is_empty(): return null
	if source=="HomeScreen":
		if key.begins_with("slot:"): return g.data.texture(g.data.item(g.S.Equipped.get(key.get_slice(":",1))).get("image"))
		if key=="standing": return portrait(main.expression(),true)
		if key=="room_bg": return g.data.texture(g.C.shop.roomDay if g.S.Phase=="morning" else g.C.shop.roomNight)
		if key=="i_image": return g.data.texture(index_at(shop_items(),index,{}).get("image"))
	return null
func list_count(source: String,key: String) -> int:
	if source=="SettingsApp": return TEXT_SPEEDS.size() if key=="speeds" else g.C.theme.themes.size() if key=="themes" else 0
	if source=="AlbumView": return album_categories().size() if key=="cats" else album_scenes().size() if key=="scenes" else data_story().size() if key=="story" and not g.S.is_empty() else 0
	if g.S.is_empty(): return 0
	match source:
		"HomeScreen": return {"slots":g.C.shop.slots.size(),"items":shop_items().size(),"care_items":care_items().size()}.get(key,0)
		"DesktopScreen": return running.size() if key=="running" else g.C.balance.condition.items.size() if key=="items" else 0
		"StockApp": return {"watch":g.S.Watchlist.size(),"speeds":g.C.balance.market.speedOptions.size(),"tfs":3,"holdings":g.S.Holdings.size(),"history":g.S.Trades.size()}.get(key,0)
		"BrowserApp": return feed_list("news").size() if key=="news" else feed_list("post").size() if key=="posts" else comments().size() if key=="comments" else 0
		"FinanceApp": return Data.numbers(g.C.balance.loan.amountOptions).size() if key=="amounts" else Data.numbers(g.C.balance.debt.repayOptions).size() if key=="debt_repay" else Data.numbers(g.C.balance.loan.repayOptions).size() if key=="loan_repay" else 0
		"SettlementScreen": return settlement_rows(key).size() if key in ["left","right"] else g.S.Tradable.size() if key=="rv_tabs" else review_entries(g.S.Day,review_symbol).size() if key=="rv_events" else Data.numbers(g.C.balance.debt.repayOptions).size() if key=="debt_repay" else Data.numbers(g.C.balance.loan.repayOptions).size() if key=="loan_repay" else 0
		"JournalApp": return int(g.S.Day) if key=="jr_days" else g.S.Tradable.size() if key=="jr_tabs" else review_entries(journal_day,review_symbol).size() if key=="jr_events" else journal_trades().size() if key=="jr_trades" else 0
		"StoryScreen": return g.data.find(data_story(),story_id,"id").get("choices",[]).size() if key=="choices" else 0
	return 0

func act(source: String,action: String,index: int,list: String):
	if source=="TitleScreen":
		match action:
			"new":
				if g.has_save(): main.confirm("새 게임","기존 회차 진행은 사라집니다. 컷신 수집 기록은 유지됩니다.","새로 시작",start_new)
				else: start_new()
			"continue":
				if g.load_game(): main.go("HomeScreen")
			"gallery": gallery_open=true
			"gallery_close": gallery_open=false
			"quit": main.get_tree().quit()
		return
	if source=="SettingsApp":
		settings_act(action,index)
		return
	if source=="AlbumView":
		if action=="cat": album_category=index_at(album_categories(),index,{}).get("key","all")
		if action=="s_play":
			var scene=index_at(album_scenes(),index,{})
			if not scene.is_empty() and g.gallery.Entries.has(scene.id):
				var screen=main.screen
				main.play_scene(scene,true,func(): main.go(screen))
		return
	if g.S.is_empty(): return
	var S=state()
	if source=="HomeScreen":
		if action.begins_with("sch_pick:"):
			var day=schedule_first()+int(action.get_slice(":",1))
			var kind=index_at(g.jobs_on(day),int(action.get_slice(":",2)),"")
			g.plan_job(day,kind)
			g.save_game()
			return
		match action:
			"go_job","hot_door":
				if S.Phase!="morning": main.toast("오늘 알바는 이미 지나갔어요.")
				elif g.jobs_on(S.Day).size()==1: main.jobs.begin(g.jobs_on(S.Day)[0])
				else: care_mode="job"
			"skip_job": main.confirm("오늘은 쉬기","알바 수입 없이 저녁으로 넘어갑니다.\n근무 피로가 없어 수면으로 회복한 컨디션을 그대로 유지해요.","쉬기",g.skip_job)
			"computer","hot_computer": main.go("DesktopScreen")
			"end_day","sleep","hot_bed": on_bed()
			"open_shop": shop_open=true
			"close_shop": shop_open=false
			"open_schedule":
				schedule_open=true
				care_mode=""
			"close_schedule": schedule_open=false
			"open_food": care_mode="food"
			"open_life": care_mode="life"
			"close_care": care_mode=""
			"ci_use":
				var item=index_at(care_items(),index,null)
				if item==null: return
				if care_mode=="job":
					care_mode=""
					main.jobs.begin(item)
				elif not main.fail(g.use_recovery(item.key) if care_mode=="food" else g.do_life_action(item.key)):
					g.save_game()
					care_mode=""
			"save_title":
				g.save_game()
				main.go("TitleScreen")
			"slot_tab": shop_slot=index_at(g.C.shop.slots,index,{}).get("id",shop_slot)
			"i_buy":
				var item=index_at(shop_items(),index,{})
				if not item.is_empty(): main.fail(g.buy_item(item.id))
			"i_equip":
				var item=index_at(shop_items(),index,{})
				if not item.is_empty(): g.equip_item(item.id)
			"guide_hide":
				g.set_flag("guide_hidden")
				g.save_game()
			"meet":
				var meeting=g.available_meeting()
				if not meeting.is_empty(): main.confirm(meeting.buttonLabel,"오늘은 출근하지 않고 짧게 만나고 옵니다.\n수입은 없고 근무 피로도 없어요.","다녀오기",func(): g.choose_meeting(meeting);main.play_scene(g.data.scene(meeting.sceneId),false,func(): main.go("HomeScreen")))
	elif source=="DesktopScreen":
		if action.begins_with("open:"):
			open_app(action.get_slice(":",1))
			update_desktop()
			return
		match action:
			"minimize": minimized=true
			"close":
				running.erase(active)
				active=running.back() if not running.is_empty() else ""
				minimized=active==""
			"menu": overlay="" if overlay=="menu" else "menu"
			"menu_close","cp_close": overlay=""
			"settings": open_app("settings")
			"home","go_home":
				overlay=""
				main.go("HomeScreen")
			"condition": overlay="condition"
			"pause":
				if g.market_open(): g.user_paused=not g.user_paused
			"resume": g.user_paused=false
			"start_trading":
				if S.Phase=="evening" and not S.Today.TradingStarted: main.confirm("오늘 거래 시작","21:00 장을 열어요. 시작하면 준비 단계로 돌아갈 수 없고, 증권 앱에서 시간이 흐르기 시작해요.","거래 시작",start_trading)
			"pause_save_home":
				g.save_game()
				overlay=""
				main.go("HomeScreen")
			"pause_settings":
				overlay=""
				open_app("settings")
			"run":
				var id=index_at(running,index,"")
				if id==active and not minimized: minimized=true
				else:
					active=id
					minimized=false
			"it_use":
				var item=index_at(g.C.balance.condition.items,index,{})
				if not item.is_empty(): main.fail(g.use_recovery(item.key))
			"end_day":
				overlay=""
				main.confirm("오늘 거래 종료","보유 주식과 부채를 확인하고 결산·상환·컷신으로 넘어갑니다. 창을 닫는 것과는 다릅니다.","결산하기",open_settlement)
			"tut_next": tutorial_step+=1
			"tut_skip": tutorial_step=g.data.find(g.C.dialogue.tutorial,tutorial_key).get("lines",[]).size()
			"guide_hide": g.set_flag("guide_hidden")
		update_desktop()
	elif source=="StockApp": stock_act(action,index)
	elif source=="BrowserApp": browser_act(action,index)
	elif source=="FinanceApp": finance_act(action,index)
	elif source=="SettlementScreen":
		match action:
			"confirm":
				var themes=g.finalize_settlement()
				if not themes.is_empty(): g.sound.emit("unlock")
				for theme in themes: main.toast("새 컴퓨터 테마 해금: "+theme.name)
				main.go("HomeScreen")
				main.toast("생활 시간이에요. 가구·생활 행동을 고르고 잠자리에 들면 오늘 밤 장면이 이어져요." if g.meal_done() else "생활 시간이에요. 아직 저녁을 안 먹었어요. 식사·생활 행동 뒤 잠자리에 들면 밤 장면이 이어져요.")
			"back": main.go("HomeScreen")
			"review_open":
				review_open=true
				S.Today.ReviewOpened=true
				review_symbol=first_traded_symbol(int(S.Day))
			"review_close": review_open=false
			"rv_tab": review_symbol=index_at(S.Tradable,index,review_symbol)
			"debt_repay": g.repay_starting_debt(index_at(Data.numbers(g.C.balance.debt.repayOptions),index,0))
			"loan_repay": g.repay_loan(index_at(Data.numbers(g.C.balance.loan.repayOptions),index,0))
			"loan_all": g.repay_loan(g.loan_owed())
	elif source=="JournalApp": journal_act(action,index,list)
	elif source=="StoryScreen":
		if action=="ch":
			var milestone=g.data.find(data_story(),story_id,"id")
			var choice=index_at(milestone.get("choices",[]),index,{})
			if not choice.is_empty():
				S.StoryChoices[story_id]=choice.id
				g.save_game()
				story_id=""
				var scene=g.data.scene(choice.get("scene_id"))
				if scene.is_empty(): go_bed()
				else: main.play_scene(scene,false,go_bed)

func stock_text(key: String,index: int,_list: String):
	var S=state()
	if symbol=="": symbol=index_at(S.Watchlist,0,"")
	var st=S.Stocks.get(symbol,{})
	var holding=S.Holdings.get(symbol,{})
	var price=g.price(symbol)
	var amount=g.rnd(price*qty)
	match key:
		"cash": return "거래 가능 현금  "+Data.won(S.Cash)
		"name": return g.data.company_name(symbol)
		"price","cur_price": return Data.won(price)
		"change": return change_text(st)
		"markers_label": return "기사 표시 ✓" if g.settings.ShowNewsMarkers else "기사 표시"
		"hold_qty": return "%d주"%holding.get("Qty",0)
		"hold_avg": return Data.won(holding.AvgCost) if not holding.is_empty() else "-"
		"hold_pnl": return Data.signed_won((price-holding.AvgCost)*holding.Qty)+" ("+pct(price/holding.AvgCost-1 if holding.AvgCost>0 else 0)+")" if not holding.is_empty() else "-"
		"qty": return "%d주"%qty
		"amount": return Data.won(amount)
		"fees": return "%d / %d원"%[g.fee_for(amount,false),g.fee_for(amount,true)]
		"need": return Data.won(amount+g.fee_for(amount,false))
		"receive": return Data.won(maxi(0,amount-g.fee_for(amount,true)))
		"max_buy": return "최대 매수 가능 %d주"%g.max_buy_qty(symbol)
		"reason": return g.trade_reason()
		"hold_summary": return "보유 평가액 %s   ·   평가손익 %s"%[Data.won(g.holdings_value()),Data.signed_won(g.unrealized())]
		"today_summary": return "오늘 실현 순손익 %s (수수료 반영) · 오늘 체결 %d건"%[Data.signed_won(S.Today.Realized),S.Today.Trades]
		"market_note": return g.C.dialogue.system.marketNote
		"sp_label": return "×"+str(index_at(g.C.balance.market.speedOptions,index,1))
		"tf_label": return "%d분"%index_at([1,5,15],index,1)
	if key.begins_with("w_"):
		var id=index_at(S.Watchlist,index,"")
		var stock=S.Stocks.get(id,{})
		if stock.is_empty(): return ""
		match key:
			"w_name": return g.data.company_name(id)
			"w_price": return Data.won(stock.Price)
			"w_change": return arrow(stock.Price-stock.PrevClose)+" "+pct((stock.Price-stock.PrevClose)/stock.PrevClose if stock.PrevClose>0 else 0)
			"w_qty": return "%d주"%S.Holdings[id].Qty if S.Holdings.has(id) else ""
	if key.begins_with("h_"):
		var id=index_at(S.Holdings.keys(),index,"")
		var h=S.Holdings.get(id,{})
		if h.is_empty(): return ""
		match key:
			"h_name": return g.data.company_name(id)
			"h_qty": return "%d주"%h.Qty
			"h_avg": return Data.won(h.AvgCost)
			"h_price": return Data.won(g.price(id))
			"h_value": return Data.won(g.price(id)*h.Qty)
			"h_pnl": return Data.signed_won((g.price(id)-h.AvgCost)*h.Qty)
			"h_rate": return pct(g.price(id)/h.AvgCost-1 if h.AvgCost>0 else 0)
	if key.begins_with("t_"):
		var t=index_at(S.Trades,S.Trades.size()-1-index,{})
		if t.is_empty(): return ""
		return {"t_time":"%d일 %s"%[t.Day,g.clock_of(t.Tick)],"t_name":g.data.company_name(t.CompanyId),"t_side":"▼ 매도" if t.Side=="sell" else "▲ 매수","t_qty":"%d주"%t.Qty,"t_price":Data.won(t.Price),"t_amount":Data.won(t.Amount),"t_fee":Data.won(t.Fee),"t_realized":Data.signed_won(t.Realized) if t.Side=="sell" else "-"}.get(key)
	return null
func stock_act(action: String,index: int):
	if action.begins_with("tab:"):
		stock_tab=action.get_slice(":",1)
		return
	match action:
		"w_select":
			symbol=index_at(g.S.Watchlist,index,symbol)
			scroll_back=0
		"h_chart":
			symbol=index_at(g.S.Holdings.keys(),index,symbol)
			scroll_back=0
			stock_tab="trade"
		"sp": speed=index_at(g.C.balance.market.speedOptions,index,1)
		"tf":
			timeframe=index_at([1,5,15],index,1)
			scroll_back=0
		"zoom_in": visible_candles=maxi(g.C.theme.chart.minVisibleCandles,int(visible_candles/1.3))
		"zoom_out": visible_candles=mini(g.C.theme.chart.maxVisibleCandles,int(visible_candles*1.3)+1)
		"markers":
			g.settings.ShowNewsMarkers=not g.settings.ShowNewsMarkers
			g.save_meta()
		"chart_latest": scroll_back=0
		"qty_minus": qty=maxi(0,qty-1)
		"qty_plus": qty+=1
		"qty_10": qty+=10
		"qty_100": qty+=100
		"qty_max": qty=maxi(g.max_buy_qty(symbol),g.S.Holdings.get(symbol,{}).get("Qty",0))
		"qty_hold": qty=g.S.Holdings.get(symbol,{}).get("Qty",0)
		"buy","sell": do_order(action=="buy")
func do_order(buy: bool):
	if g.user_paused or main.market_speed()<=0: return
	var id=symbol
	var q=qty
	var exec=func():
		var err=g.buy(id,q) if buy else g.sell(id,q)
		if not main.fail(err): main.toast(("매수 체결: " if buy else "매도 체결: ")+g.data.company_name(id)+" %d주 @ %s"%[q,Data.won(g.S.Trades.back().Price)])
	if g.settings.OrderConfirm: main.confirm("매수 확인" if buy else "매도 확인",g.data.company_name(id)+" %d주\n현재가 %s · 금액 %s · 수수료 %s\n확인 창이 열린 동안 시장은 멈춰 있습니다."%[q,Data.won(g.price(id)),Data.won(g.rnd(g.price(id)*q)),Data.won(g.fee_for(g.rnd(g.price(id)*q),not buy))],"매수" if buy else "매도",exec)
	else: exec.call()

func feed_list(kind: String) -> Array:
	var result=[]
	for item in g.visible_feed(kind):
		if not only_watch or item.CompanyId!=null and g.S.Watchlist.has(item.CompanyId): result.append(item)
	return result
func comments() -> Array:
	var result=[]
	for c in g.feed_by_id(post_selection).get("Comments",[]):
		if c.Tick<=g.S.CurrentTick: result.append(c)
	result.sort_custom(func(a,b): return a.Tick<b.Tick)
	return result
func feed_meta(item: Dictionary) -> String:
	if item.is_empty(): return ""
	return str(item.Author)+" · "+str(g.day_of_tick(item.Tick))+"일차 "+g.clock_of(item.Tick)+(" · "+g.data.company_name(item.CompanyId) if item.CompanyId!=null else "")
func browser_text(key: String,index: int,_list: String):
	var n=g.C.names.sites.news
	var c=g.C.names.sites.community
	match key:
		"tab_news","tab_community":
			var unread=0
			for f in g.visible_feed("news" if key=="tab_news" else "post"):
				if not f.Read: unread+=1
			return (n.name if key=="tab_news" else c.name)+("  •%d"%unread if unread>0 else "")
		"url": return "about:home" if browser_site=="home" else n.url if browser_site=="news" else c.url
		"clock": return "게임 내 시각 %d일차 %s%s"%[g.S.Day,g.clock_of(g.S.CurrentTick)," · 시장 느리게 진행 중 (×0.35)" if main.market_speed()>0 else " · 시장 정지 중"]
		"news_name": return n.name
		"news_tagline": return n.tagline
		"comm_name": return c.name
		"comm_tagline": return c.tagline
		"hint": return g.C.dialogue.system.browserHint
		"cm_meta","cm_text":
			var comment=index_at(comments(),index,{})
			if comment.is_empty(): return ""
			return comment.Text if key=="cm_text" else "%s · %s · 추천 %d"%[comment.Nick,g.clock_of(comment.Tick),comment.Likes]
		"pd_comment_count": return "댓글 %d"%comments().size()
	var f={}
	if key.begins_with("n_"): f=index_at(feed_list("news"),index,{})
	elif key.begins_with("p_"): f=index_at(feed_list("post"),index,{})
	elif key.begins_with("nd_"): f=g.feed_by_id(news_selection)
	elif key.begins_with("pd_"): f=g.feed_by_id(post_selection)
	if f.is_empty(): return ""
	if key.ends_with("title"):
		var suffix=""
		if key=="p_title":
			var count=0
			for comment in f.Comments:
				if comment.Tick<=g.S.CurrentTick: count+=1
			if count>0: suffix="  [%d]"%count
		return f.Title+suffix
	if key.ends_with("body"): return f.Body
	if key.ends_with("meta"): return feed_meta(f)+(" · 조회 %d"%f.Views if key.begins_with("nd_") or key.begins_with("pd_") else "")
	if key=="p_stats": return "조회 %d · 추천 %d"%[f.Views,f.Likes]
	if key=="p_cat": return f.Category if f.Category!=null else "일반"
	if key=="nd_company": return "관련 기업: %s (%s)"%[g.data.company_name(f.CompanyId),g.data.company(f.CompanyId).get("business","")]
	if key=="pd_chart_label": return g.data.company_name(f.CompanyId)+" 차트"
	return null
func browser_act(action: String,index: int):
	if action.begins_with("site:"):
		browser_site=action.get_slice(":",1)
		return
	match action:
		"toggle_watch": only_watch=not only_watch
		"n_open","p_open":
			var item=index_at(feed_list("news" if action=="n_open" else "post"),index,{})
			if item.is_empty(): return
			if action=="n_open": news_selection=item.Id
			else: post_selection=item.Id
			g.mark_read(item)
		"nd_chart","pd_chart":
			var item=g.feed_by_id(news_selection if action=="nd_chart" else post_selection)
			if not item.is_empty() and item.CompanyId!=null:
				symbol=item.CompanyId
				scroll_back=0
				stock_tab="trade"
				open_app("stock")

func settlement_rows(list: String) -> Array:
	var S=state()
	var t=S.Today
	if list=="right": return [["현금",Data.won(S.Cash),"text"],["투자 가능 자산",Data.won(g.investable()),"text"],["추가 대출 잔액",Data.won(g.loan_owed()) if S.Loan!=null else "없음","danger" if S.Loan!=null and S.Loan.Overdue else "text"],["남은 시작 부채",Data.won(S.StartingDebt),"text_dim"],["생활 진척 (구매·상환 포함)",Data.signed_won(g.life_progress()),"text_dim"]]
	var rows=[]
	rows.append(["알바 수입"+(" ("+g.job_name(t.JobKind)+")" if t.JobDone and t.JobKind!=null else ""),("중도 포기 · 0원" if t.JobQuit else Data.won(t.JobPay)) if t.JobDone else ("쉼" if t.JobSkipped else "-"),"text"])
	if t.JobGarnish>0: rows.append(["  └ 연체 대출 자동 상환","−"+Data.won(t.JobGarnish),"text_dim"])
	rows.append(["거래 실현 순손익 (수수료 반영)",Data.signed_won(t.Realized),updown(t.Realized)])
	rows.append(["  └ 오늘 낸 거래 수수료",Data.won(t.FeesPaid),"text_dim"])
	if t.StartCapital>0: rows.append(["  └ 거래 시작 자금 대비",pct(float(t.Realized)/t.StartCapital),"text_dim"])
	rows.append(["보유 주식 평가액",Data.won(g.holdings_value()),"text"])
	rows.append(["  └ 미실현 평가손익",Data.signed_won(g.unrealized()),"text_dim"])
	for field in [["LoanAmount","오늘 받은 대출 (수익 아님)"],["InterestCharged","대출 이자 (오늘 부과)"],["AutoRepaid","만기 자동 상환"],["FurnitureSpent","생활 구매 (거래 손실 아님)"]]:
		if t[field[0]]>0: rows.append([field[1],Data.won(t[field[0]]),"text"])
	var items_cost=0
	for key in t.ItemUses: items_cost+=t.ItemUses[key]*g.data.find(g.C.balance.condition.items,key).get("price",0)
	if items_cost>0: rows.append(["식사·간식·음료",Data.won(items_cost),"text"])
	if t.TradingStarted and S.CurrentTick<g.session_end(): rows.append(["장 마감 전 거래 종료","예 (%d분 지켜봄)"%t.TicksWatched,"text_dim"])
	rows.append(["","","text_dim"])
	rows.append(["행복도 ("+happiness_stage()+")","아침 %d → 지금 %d (%+d)"%[round(t.HappyMorning),round(S.Happiness),round(S.Happiness-t.HappyMorning)],"warning" if S.Happiness<t.HappyMorning else "text"])
	if not t.HappyLog.is_empty(): rows.append(["  └ 오늘 변화"," · ".join(t.HappyLog.slice(maxi(0,t.HappyLog.size()-3))),"text_dim"])
	rows.append(["오늘 식사",g.data.find(g.C.balance.condition.items,str(t.MealKind)).get("name","먹음") if g.meal_done() else "아직 · 생활 시간에 챙겨요 (무료 비상식 있음)","text" if g.meal_done() else "warning"])
	rows.append(["컨디션","%d / 100 · 잠자면 회복"%round(S.Condition),"text_dim"])
	return rows
func settlement_text(key: String,index: int,list: String):
	var t=g.S.Today
	match key:
		"title": return "%d일차 결산"%g.S.Day
		"subtitle": return "오늘 체결 %d건"%t.Trades if t.Trades>0 else "오늘은 매매하지 않았어요"
		"repaid_today": return "오늘 상환: 대출 %s · 시작 부채 %s"%[Data.won(t.RepaidLoan),Data.won(t.RepaidStartingDebt)]
		"footnote": return "확정 후에는 오늘 거래를 다시 열 수 없습니다. 보유 주식은 다음 날로 넘어갑니다."
		"r_label","r_value": return index_at(settlement_rows(list),index,["",""])[0 if key=="r_label" else 1]
		"label": return Data.won(index_at(Data.numbers(g.C.balance.loan.repayOptions if list=="loan_repay" else g.C.balance.debt.repayOptions),index,0)).trim_suffix("원")
		"rv_title": return "%d일차 복기 · %s"%[g.S.Day,g.data.company_name(review_symbol)]
		"rv_summary": return review_summary(g.S.Day,review_symbol)
		"rv_note": return "그날 실제로 진행한 차트와 이미 공개됐던 글, 내 매매만 보여 줘요. 결과만으로 판단을 채점하지 않아요."
		"rv_empty": return "이 종목은 오늘 매매도, 공개된 관련 글도 없었어요." if review_entries(g.S.Day,review_symbol).is_empty() else ""
		"rv_tab_label": return g.data.company_name(index_at(g.S.Tradable,index,""))
		"rv_time","rv_text":
			var e=index_at(review_entries(g.S.Day,review_symbol),index,{})
			return "" if e.is_empty() else g.clock_of(e.Tick) if key=="rv_time" else e.Text
	return null

func finance_text(key: String,index: int,_list: String):
	var S=state()
	var loan=S.Loan if S.Loan!=null else {"Principal":0,"Interest":0,"DueDay":0,"Overdue":false}
	match key:
		"cash_label": return "현금 "+Data.won(S.Cash)
		"investable": return Data.won(g.investable())
		"total_debt": return Data.won(g.total_debt())
		"net": return Data.signed_won(g.net_financial())
		"debt_title": return "시작 부채 상환"
		"debt_amount": return Data.won(S.StartingDebt)
		"debt_progress": return "상환한 금액 "+Data.won(g.C.balance.debt.startingDebt-S.StartingDebt)
		"debt_note": return "실제로 갚은 만큼 생활 진척에 보존됩니다."
		"loan_principal": return Data.won(loan.Principal)
		"loan_interest": return Data.won(loan.Interest)
		"loan_owed": return Data.won(g.loan_owed())
		"loan_due": return "%d일차 만기%s"%[loan.DueDay," (연체)" if loan.Overdue else ""]
		"loan_rules": return "한도 %s · 하루 이자 %.1f%% · 최초 대출에서 %d일 · 연체 시 급여 %.0f%% 자동 상환"%[Data.won(g.C.balance.loan.limit),g.C.balance.loan.dailyInterestRate*100,g.C.balance.loan.termDays,g.C.balance.loan.overdueJobIncomeRatio*100]
		"borrow_reason": return g.borrow_reason()
		"borrow_preview": return "빌릴 금액 %s · 남은 한도 %s"%[Data.won(borrow_amount),Data.won(g.loan_remaining())]
		"am_label": return Data.won(index_at(Data.numbers(g.C.balance.loan.amountOptions),index,0))
		"dr_label": return Data.won(index_at(Data.numbers(g.C.balance.debt.repayOptions),index,0))
		"lr_label": return Data.won(index_at(Data.numbers(g.C.balance.loan.repayOptions),index,0))
	return null
func finance_act(action: String,index: int):
	match action:
		"am": borrow_amount=index_at(Data.numbers(g.C.balance.loan.amountOptions),index,borrow_amount)
		"borrow": main.confirm("추가 투자 대출","%s을 빌립니다. 원금과 이자·만기를 확인하세요."%Data.won(borrow_amount),"빌리기",func(): main.fail(g.borrow(borrow_amount)))
		"dr": g.repay_starting_debt(index_at(Data.numbers(g.C.balance.debt.repayOptions),index,0))
		"lr": g.repay_loan(index_at(Data.numbers(g.C.balance.loan.repayOptions),index,0))
		"repay_debt_all": g.repay_starting_debt(g.S.StartingDebt)
		"repay_loan_all": g.repay_loan(g.loan_owed())
	g.save_game()

func channel(key: String) -> float:
	var prop={"master":"MasterVolume","bgm":"BgmVolume","sfx":"SfxVolume"}.get(key,"MasterVolume")
	var v=g.settings[prop]
	if v<0: v=g.C.sound.get(key+"Default",1.0)
	return clampf(v,0,1)
func muted(key: String) -> bool: return g.settings[{"master":"MasterMute","bgm":"BgmMute","sfx":"SfxMute"}.get(key,"MasterMute")]
func settings_text(key: String,index: int,_list: String):
	if key.begins_with("vol_val:"): return "꺼짐" if muted(key.get_slice(":",1)) else "%d%%"%round(channel(key.get_slice(":",1))*100)
	if key.begins_with("vol_mute_label:"): return "소리 켜기" if muted(key.get_slice(":",1)) else "음소거"
	if key=="ts_label": return "×"+str(index_at(TEXT_SPEEDS,index,1))
	if key=="snd_note":
		var connected=0
		for slot in g.C.sound.slots:
			if slot.clip.get("fileID",0)!=0: connected+=1
		var count=g.C.sound.slots.size()
		return "연결된 음원 %d / %d"%[connected,count] if connected>0 else "아직 연결된 음원이 없어요 (예약 %d종). 음원을 넣으면 이 설정대로 들려요."%count
	var t=index_at(g.C.theme.themes,index,{})
	if t.is_empty(): return ""
	if key=="th_name": return t.name
	if key=="th_desc": return t.description if flag("SettingsApp","th_unlocked",index,"") else "잠김 · "+str(t.get("unlockHint","조건 달성 시 해금"))
	if key=="th_button": return "사용 중" if flag("SettingsApp","th_active",index,"") else "적용"
	return null
func settings_act(action: String,index: int):
	if action.begins_with("opt:"):
		var prop=OPTIONS.get(action.get_slice(":",1),"")
		if prop!="": g.settings[prop]=not g.settings[prop]
	elif action=="ts": g.settings.TextSpeed=index_at(TEXT_SPEEDS,index,1)
	elif action=="th_apply":
		var t=index_at(g.C.theme.themes,index,{})
		if not t.is_empty() and g.S.get("UnlockedThemes",[]).has(t.key):
			g.S.ActiveTheme=t.key
			g.save_game()
	elif action.begins_with("vol_"):
		var key=action.get_slice(":",1)
		var prefix={"master":"Master","bgm":"Bgm","sfx":"Sfx"}.get(key,"Master")
		if action.begins_with("vol_mute"): g.settings[prefix+"Mute"]=not g.settings[prefix+"Mute"]
		else: g.settings[prefix+"Volume"]=clampf(round((channel(key)+(g.C.sound.volumeStep if action.begins_with("vol_up") else -g.C.sound.volumeStep))*100)/100,0,1)
	g.save_meta()
func album_categories() -> Array:
	var out=[{"key":"all","name":"전체"}]
	var seen=[]
	for scene in g.C.cutscenes.scenes:
		if not scene.countsForCollection or scene.category==null or seen.has(scene.category): continue
		seen.append(scene.category)
		out.append({"key":scene.category,"name":scene.category})
	return out
func album_scenes() -> Array:
	var out=[]
	for scene in g.C.cutscenes.scenes:
		if scene.countsForCollection and (album_category=="all" or scene.category==album_category): out.append(scene)
	return out
func data_story() -> Array: return g.data.content.story_milestones
func album_text(key: String,index: int,_list: String):
	if key=="cat_name": return index_at(album_categories(),index,{}).get("name","")
	if key=="progress":
		var total=0
		var got=0
		for s in g.C.cutscenes.scenes:
			if not s.countsForCollection: continue
			total+=1
			if g.gallery.Entries.has(s.id): got+=1
		return "수집 %d / %d"%[got,total]
	if key in ["st_title","st_state"]:
		var milestone=index_at(data_story(),index,{})
		if milestone.is_empty() or g.S.is_empty(): return ""
		if key=="st_title": return "%d. %s"%[milestone.order,milestone.title]
		if g.S.StoryChoices.has(milestone.id): return "선택: "+str(g.data.find(milestone.choices,g.S.StoryChoices[milestone.id],"id").get("label",""))
		if g.S.StoryUnlocked.has(milestone.id): return "열림"
		return "조건 미정 (data/story_milestones.json)" if milestone.requirements.values().has(null) else "잠김"
	var scene=index_at(album_scenes(),index,{})
	if scene.is_empty(): return ""
	var unlocked=g.gallery.Entries.has(scene.id)
	if key=="s_title": return scene.title if unlocked or not scene.secret else "비밀 장면"
	if key=="s_sub":
		if unlocked:
			var entry=g.gallery.Entries[scene.id]
			return "%s\n최초 %d일차 · %s"%[scene.conditionText,entry.FirstDay,entry.FirstUnlockedAt]
		return str(scene.conditionText) if g.settings.ShowExactConditions else "힌트: "+str(scene.hint)
	return null
func day_trades(day: int) -> Array:
	var result=[]
	for t in g.S.Trades:
		if t.Day==day: result.append(t)
	return result
func first_traded_symbol(day: int) -> String:
	var trades=day_trades(day)
	return trades[0].CompanyId if not trades.is_empty() else index_at(g.S.Tradable,0,"")
func journal_trades() -> Array:
	return day_trades(journal_day).filter(func(t): return t.CompanyId==review_symbol)
func review_entries(day: int,id: String) -> Array:
	var result=[]
	var range_ticks=g.day_tick_range(day)
	for f in g.S.Feed:
		if f.CompanyId==id and f.Tick>=range_ticks[0] and f.Tick<range_ticks[1] and f.Tick<=g.S.CurrentTick:
			result.append({"Tick":f.Tick,"Text":("[뉴스] " if f.Kind=="news" else "[커뮤니티] ")+f.Title+(" · 읽음" if f.Read else " · 읽지 않음"),"Kind":f.Kind,"Read":f.Read})
	for t in day_trades(day):
		if t.CompanyId==id: result.append({"Tick":t.Tick,"Text":("매수 " if t.Side=="buy" else "매도 ")+"%d주 @ %s · 수수료 %s"%[t.Qty,Data.won(t.Price),Data.won(t.Fee)]+(" · 실현 "+Data.signed_won(t.Realized) if t.Side=="sell" else ""),"Kind":t.Side,"Read":true})
	result.sort_custom(func(a,b): return a.Tick<b.Tick)
	return result
func review_summary(day: int,id: String) -> String:
	var count=0
	var realized=0
	var fees=0
	for t in day_trades(day):
		if t.CompanyId==id:
			count+=1
			realized+=t.Realized
			fees+=t.Fee
	return "체결 %d건 · 실현 순손익 %s · 수수료 %s"%[count,Data.signed_won(realized),Data.won(fees)]
func journal_text(key: String,index: int,_list: String):
	match key:
		"jr_title": return "%d일차 · %s%s"%[journal_day,g.data.company_name(review_symbol),"  (오늘, 진행 중)" if journal_day==g.S.Day and not g.S.Today.Settled else ""]
		"jr_hint": return "그날 공개된 정보와 실제 매매 기록을 돌아봐요."
		"jr_summary": return review_summary(journal_day,review_symbol)
		"jr_day_label":
			var day=int(g.S.Day)-index
			var record=g.day_record(day)
			var tail="" if record.is_empty() else ("체결 %d · 실현 %s"%[record.Trades,Data.signed_won(record.Realized)] if record.Trades>0 else "휴식" if record.JobSkipped else "거래 없음")
			return "%d일차%s\n%s"%[day," (오늘)" if day==g.S.Day else "",tail]
		"jr_tab_label": return g.data.company_name(index_at(g.S.Tradable,index,""))
		"jr_time","jr_text":
			var e=index_at(review_entries(journal_day,review_symbol),index,{})
			return "" if e.is_empty() else g.clock_of(e.Tick) if key=="jr_time" else e.Text
		"jr_trade_text","jr_trade_note":
			var t=index_at(journal_trades(),index,{})
			if t.is_empty(): return ""
			return str(t.Note) if key=="jr_trade_note" and t.Note!=null else ("" if key=="jr_trade_note" else "%s · %s %d주 · %s"%[g.clock_of(t.Tick),"매수" if t.Side=="buy" else "매도",t.Qty,g.data.company_name(t.CompanyId)])
		"jr_memo_target": return "매매 이유 한 줄 (선택)"
	return null
func journal_act(action: String,index: int,_list: String):
	match action:
		"jr_day":
			journal_day=int(g.S.Day)-index
			review_symbol=first_traded_symbol(journal_day)
		"jr_tab": review_symbol=index_at(g.S.Tradable,index,review_symbol)
		"jr_memo":
			memo_trade=index
			memo_open=true
			var node=main.source_roots.get("JournalApp")
			var input=main.by_ref(node.unity_components.JournalApp.memoInput) if node!=null else null
			if input!=null:
				var note=index_at(journal_trades(),index,{}).get("Note","")
				input.text=str(note) if note!=null else ""
		"jr_memo_cancel": memo_open=false
		"jr_memo_save":
			var t=index_at(journal_trades(),memo_trade,{})
			var node=main.source_roots.get("JournalApp")
			var input=main.by_ref(node.unity_components.JournalApp.memoInput) if node!=null else null
			if not t.is_empty() and input!=null:
				t.Note=input.text.left(60)
				g.save_game()
			memo_open=false

func cutscene_overlay() -> Dictionary:
	if g.S.is_empty() or main.scene_replay or not main.scene_data.get("screenOverlay",false): return {}
	var id=g.S.Today.NewsChaseCompanyId
	if id==null or not g.S.Stocks.has(id): return {}
	var selected={}
	for item in g.visible_feed("news"):
		if item.EventId!=g.S.Today.NewsChaseEventId: continue
		if selected.is_empty() or item.Phase=="official" and selected.Phase!="official" or item.Phase==selected.Phase and item.Tick<selected.Tick: selected=item
	return {"symbol":id,"screen_headline":"[뉴스] %s  ·  %s 게시"%[selected.Title,g.clock_of(selected.Tick)] if not selected.is_empty() else "","screen_caption":"%s · %d일차"%[g.data.company_name(id),g.S.Day]}

func draw_chart(chart):
	if g.S.is_empty(): return
	var review=chart.chart_config.get("reviewMode",false)
	var id=review_symbol if review else symbol
	var owner=chart.get_parent().source
	var review_day=int(g.S.Day) if owner!="JournalApp" else journal_day
	if owner=="CutscenePlayer": id=cutscene_overlay().get("symbol",id)
	if id=="": id=index_at(g.S.Tradable,0,"")
	var candles=g.chart_candles(id,1 if review else timeframe)
	if review:
		var ticks=g.day_tick_range(review_day)
		candles=candles.filter(func(c): return c.Tick>=ticks[0] and c.Tick<ticks[1])
	if candles.is_empty(): return
	var count=maxi(30,candles.size()) if review else visible_candles
	if not review: scroll_back=clampi(scroll_back,0,maxi(0,candles.size()-5))
	var end=candles.size() if review else candles.size()-scroll_back
	var start=maxi(0,end-count)
	var selected=candles.slice(start,end)
	var axis=chart.chart_config.get("axisWidth",92)
	var time_height=chart.chart_config.get("timeHeight",28)
	var ratio=chart.chart_config.get("priceRatio",0.76)
	var width=maxf(1,chart.size.x-axis)
	var height=maxf(1,chart.size.y-time_height)
	var price_height=height*ratio
	var volume_height=height-price_height-8
	var lo=INF
	var hi=-INF
	var vmax=1.0
	for c in selected:
		lo=minf(lo,c.L)
		hi=maxf(hi,c.H)
		vmax=maxf(vmax,c.V)
	var holding=g.S.Holdings.get(id,{})
	if not holding.is_empty() and not review:
		lo=minf(lo,holding.AvgCost)
		hi=maxf(hi,holding.AvgCost)
	var current=g.price(id)
	var pad=maxf((hi-lo)*(0.1 if review else 0.08),2 if review else g.tick_size(current)*2)
	lo-=pad
	hi+=pad
	var yof=func(p): return price_height-(p-lo)/(hi-lo)*price_height
	var font=main.get_theme_default_font()
	var dim=main.palette("text_dim")
	for k in range(5):
		var p=lo+(hi-lo)*k/4.0
		var y=yof.call(p)
		chart.draw_line(Vector2(0,y),Vector2(width,y),main.palette("grid"),1)
		chart.draw_string(font,Vector2(width+8,y+6),Data.won(g.quantize(p)).trim_suffix("원"),HORIZONTAL_ALIGNMENT_LEFT,-1,17,dim)
	var cw=width/count
	var offset=maxf(0,count-selected.size())*cw if not review else 0.0
	var bw=maxf(1,cw*chart.chart_config.get("bodyWidth",0.68))
	var prev_day=-1
	for i in selected.size():
		var c=selected[i]
		var x=offset+i*cw
		if not review:
			var day=g.day_of_tick(c.Tick)
			if prev_day>=0 and day!=prev_day:
				chart.draw_line(Vector2(x,0),Vector2(x,height),Color(dim,0.4),1)
				chart.draw_string(font,Vector2(x+4,16),"%d일차"%day,HORIZONTAL_ALIGNMENT_LEFT,-1,15,dim)
			prev_day=day
		var cc=main.palette("up" if c.C>=c.O else "down")
		var yo=yof.call(c.O)
		var yc=yof.call(c.C)
		chart.draw_line(Vector2(x+cw/2,yof.call(c.H)),Vector2(x+cw/2,yof.call(c.L)),cc,1.2)
		chart.draw_rect(Rect2(x+(cw-bw)/2,minf(yo,yc),bw,maxf(1.2,absf(yc-yo))),cc)
		var vh=c.V/vmax*volume_height
		chart.draw_rect(Rect2(x+(cw-bw)/2,height-vh,bw,vh),Color(cc,0.5))
		if i%maxi(1,int(count/6))==0: chart.draw_string(font,Vector2(x,chart.size.y-7),g.clock_of(c.Tick),HORIZONTAL_ALIGNMENT_LEFT,-1,17,dim)
	if not holding.is_empty() and not review:
		var y=yof.call(holding.AvgCost)
		if y>=0 and y<=price_height:
			chart.draw_dashed_line(Vector2(0,y),Vector2(width,y),main.palette("avg_line"),1,6)
			chart.draw_string(font,Vector2(5,y-5),"평균 "+Data.won(holding.AvgCost),HORIZONTAL_ALIGNMENT_LEFT,-1,17,main.palette("avg_line"))
	if not review:
		var y=clampf(yof.call(current),0,price_height)
		var accent=main.palette("accent_dark")
		chart.draw_dashed_line(Vector2(0,y),Vector2(width,y),Color(accent,0.8),1.2,6)
		chart.draw_rect(Rect2(width+4,y-12,axis-9,25),accent)
		chart.draw_string(font,Vector2(width+9,y+6),Data.won(current).trim_suffix("원"),HORIZONTAL_ALIGNMENT_LEFT,-1,17,Color.WHITE)
	var mouse=chart.get_local_mouse_position()
	var hovering=Rect2(Vector2.ZERO,chart.size).has_point(mouse)
	var tooltip=main.by_ref(chart.chart_config.get("tooltipText",{}))
	if tooltip is Label: tooltip.text=""
	if g.settings.ShowNewsMarkers or review:
		for item in g.S.Feed:
			if item.CompanyId!=id or item.Tick>g.S.CurrentTick or item.Tick<selected[0].Tick or item.Tick>=selected.back().Tick+(1 if review else timeframe): continue
			if not review and item.Kind!="news": continue
			var i=0
			for j in selected.size():
				if selected[j].Tick<=item.Tick: i=j
			var x=offset+i*cw+cw/2
			var cc=main.palette("news_marker" if item.Kind=="news" else "warning")
			chart.draw_line(Vector2(x,30),Vector2(x,price_height),Color(cc,0.35),1)
			chart.draw_rect(Rect2(x-9,4,18,22),cc)
			chart.draw_string(font,Vector2(x-6,21),"N" if item.Kind=="news" else "C",HORIZONTAL_ALIGNMENT_LEFT,-1,16,Color.WHITE)
			if tooltip is Label and hovering and absf(mouse.x-x)<12 and mouse.y<30: tooltip.text=item.Title
	if review:
		for t in day_trades(review_day):
			if t.CompanyId!=id: continue
			var i=0
			for j in selected.size():
				if selected[j].Tick<=t.Tick: i=j
			var x=offset+i*cw+cw/2
			var y=yof.call(t.Price)
			var cc=main.palette("up" if t.Side=="buy" else "down")
			chart.draw_circle(Vector2(x,y),4,cc)
			chart.draw_string(font,Vector2(x,y-10),"매수" if t.Side=="buy" else "매도",HORIZONTAL_ALIGNMENT_LEFT,-1,16,cc)
	var hover=main.by_ref(chart.chart_config.get("hoverText",{}))
	if hover is Label:
		hover.text=""
		var i=int(floor((mouse.x-offset)/cw))
		if hovering and mouse.x<width and i>=0 and i<selected.size():
			var c=selected[i]
			hover.text="%d일차 %s  시 %s  고 %s  저 %s  종 %s  거래량 %d"%[g.day_of_tick(c.Tick),g.clock_of(c.Tick),Data.won(c.O),Data.won(c.H),Data.won(c.L),Data.won(c.C),c.V]
			chart.draw_rect(Rect2(offset+i*cw,0,cw,height),Color(dim,0.08))
	var lid=0.0
	if main.blink_time>0 and not review:
		var progress=1.0-main.blink_time/maxf(0.01,main.blink_duration)
		var edge=maxf(0.01,g.C.balance.condition.blinkCloseFraction)
		lid=clampf(minf(progress,1.0-progress)/edge,0,1)
		var half=chart.size.y*0.5*lid
		chart.draw_rect(Rect2(0,0,chart.size.x,half),main.palette("eyelid"))
		chart.draw_rect(Rect2(0,chart.size.y-half,chart.size.x,half),main.palette("eyelid"))
	var eyelid_label=main.by_ref(chart.chart_config.get("eyelidText",{}))
	if eyelid_label is Label: eyelid_label.visible=lid>0.6
func chart_input(chart,event):
	if not main.modal.is_empty() or g.user_paused or overlay=="tutorial" or chart.chart_config.get("reviewMode",false): return
	if event is InputEventMouseButton and event.pressed:
		if event.button_index==MOUSE_BUTTON_LEFT: chart.drag_accum=0.0
		if event.button_index==MOUSE_BUTTON_WHEEL_DOWN: visible_candles=clampi(int(visible_candles*1.15),g.C.theme.chart.minVisibleCandles,g.C.theme.chart.maxVisibleCandles)
		if event.button_index==MOUSE_BUTTON_WHEEL_UP: visible_candles=clampi(int(visible_candles/1.15),g.C.theme.chart.minVisibleCandles,g.C.theme.chart.maxVisibleCandles)
	elif event is InputEventMouseMotion and event.button_mask&MOUSE_BUTTON_MASK_LEFT:
		var cw=maxf(1,(chart.size.x-chart.chart_config.get("axisWidth",92))/visible_candles)
		chart.drag_accum+=event.relative.x
		var steps=int(chart.drag_accum/cw)
		scroll_back=maxi(0,scroll_back+steps)
		chart.drag_accum-=steps*cw
