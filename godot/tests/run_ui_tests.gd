extends SceneTree
var failures=[]
var view
func _initialize(): call_deferred("run")
func check(name: String,ok: bool):
	print("PASS " if ok else "FAIL ",name)
	if not ok: failures.append(name)
func button(source: String,action: String,index: int=-2):
	view.refresh_ui()
	view.refresh_ui()
	for node in view.controls:
		if not node is Button or node.source!=source or not node.is_visible_in_tree() or node.disabled: continue
		if node.unity_components.get("BindButton",{}).get("action")!=action: continue
		if index!=-2 and node.list_index!=index: continue
		var position=node.get_global_rect().get_center()
		var move=InputEventMouseMotion.new()
		move.position=position
		move.global_position=position
		root.push_input(move,true)
		var down=InputEventMouseButton.new()
		down.button_index=MOUSE_BUTTON_LEFT
		down.button_mask=MOUSE_BUTTON_MASK_LEFT
		down.position=position
		down.global_position=position
		down.pressed=true
		root.push_input(down,true)
		var up=down.duplicate()
		up.pressed=false
		up.button_mask=0
		root.push_input(up,true)
		await process_frame
		return
	check(source+"/"+action,false)
func run():
	root.size=Vector2i(1920,1080)
	view=load("res://scenes/main.tscn").instantiate()
	view.g=view.Game.new("user://port_tests/ui_"+str(Time.get_ticks_usec())+"/saves")
	view.g.C.balance.run.fixedSeed=12345
	root.add_child(view)
	await process_frame
	await button("TitleScreen","new")
	check("intro",view.screen=="CutscenePlayer")
	await button("CutscenePlayer","skip")
	check("home",view.screen=="HomeScreen")
	await button("HomeScreen","go_job")
	check("store_intro",view.screen=="JobScreen")
	await button("JobScreen","start")
	view.jobs.update(1.0)
	await process_frame
	for i in range(view.jobs.counter().size()): await button("JobScreen","scan",0)
	if not view.jobs.customer.is_empty():
		var p=0
		for i in view.g.C.job.payments.size():
			if view.g.C.job.payments[i].id==view.jobs.customer.payment.id: p=i
		await button("JobScreen","pay",p)
		if view.jobs.customer.step=="change":
			var change=view.jobs.customer.changes.find(view.jobs.customer.paid-view.jobs.customer.total)
			await button("JobScreen","chg",change)
	check("served_customer",view.jobs.served==1)
	view.jobs.update(120.0)
	await button("JobScreen","done")
	if view.screen=="CutscenePlayer": await button("CutscenePlayer","skip")
	check("job_result",view.g.S.Today.JobPay>=60000 and view.g.S.Condition==90)
	await button("HomeScreen","computer")
	check("market_wait",view.market_speed()==0)
	await button("DesktopScreen","start_trading")
	await button("ModalLayer","b",1)
	if view.ui.overlay=="tutorial": await button("DesktopScreen","tut_skip")
	check("market_started",view.g.S.Today.TradingStarted and view.market_speed()==1)
	await button("StockApp","sp",2)
	check("stock_4x",view.market_speed()==4)
	await button("DesktopScreen","open:browser")
	if view.ui.overlay=="tutorial": await button("DesktopScreen","tut_skip")
	check("browser_035",is_equal_approx(view.market_speed(),0.35))
	await button("BrowserApp","site:news")
	await button("BrowserApp","n_open",0)
	check("article_read",view.g.S.Today.ArticlesRead==1)
	await button("BrowserApp","site:community")
	await button("BrowserApp","p_open",0)
	check("community_read",view.g.S.Today.PostsRead==1 and not view.ui.post_selection.is_empty())
	await button("DesktopScreen","condition")
	check("recovery_035",is_equal_approx(view.market_speed(),0.35))
	await button("DesktopScreen","cp_close")
	await button("DesktopScreen","open:finance")
	check("finance_1x",view.market_speed()==1)
	await button("DesktopScreen","open:stock")
	await button("StockApp","tf",1)
	check("five_minute_chart",view.ui.timeframe==5 and view.g.chart_candles(view.ui.symbol,5).size()<view.g.chart_candles(view.ui.symbol,1).size())
	await button("StockApp","tf",2)
	check("fifteen_minute_chart",view.ui.timeframe==15 and view.g.chart_candles(view.ui.symbol,15).size()<view.g.chart_candles(view.ui.symbol,5).size())
	await button("StockApp","tf",0)
	check("one_minute_chart",view.ui.timeframe==1)
	var chart: Control
	for node in view.controls:
		if node.source=="StockApp" and node.unity_components.has("CandleChart") and node.is_visible_in_tree(): chart=node.get_child(-1)
	check("chart_input_target",chart!=null)
	if chart!=null:
		var center=chart.get_global_rect().get_center()
		var wheel=InputEventMouseButton.new()
		wheel.button_index=MOUSE_BUTTON_WHEEL_UP
		wheel.position=center
		wheel.global_position=center
		wheel.pressed=true
		var initial=view.ui.visible_candles
		root.push_input(wheel,true)
		var wheel_release=wheel.duplicate()
		wheel_release.pressed=false
		root.push_input(wheel_release,true)
		check("chart_wheel",view.ui.visible_candles<initial)
		var grab=wheel.duplicate()
		grab.button_index=MOUSE_BUTTON_LEFT
		grab.button_mask=MOUSE_BUTTON_MASK_LEFT
		root.push_input(grab,true)
		var drag=InputEventMouseMotion.new()
		drag.button_mask=MOUSE_BUTTON_MASK_LEFT
		drag.relative=Vector2(120,0)
		drag.position=center+drag.relative
		drag.global_position=drag.position
		root.push_input(drag,true)
		grab.position=drag.position
		grab.global_position=drag.position
		grab.pressed=false
		grab.button_mask=0
		root.push_input(grab,true)
		check("chart_drag",view.ui.scroll_back>0)
	await button("StockApp","buy")
	check("trade_buy",view.g.S.Trades.size()==1)
	await button("StockApp","tab:holdings")
	check("holdings_tab",view.ui.stock_tab=="holdings" and view.ui.list_count("StockApp","holdings")==1)
	await button("StockApp","h_chart",0)
	await button("StockApp","sell")
	check("trade_sell",view.g.S.Trades.size()==2)
	await button("StockApp","tab:history")
	check("fills_tab",view.ui.stock_tab=="history" and view.ui.list_count("StockApp","history")==2)
	await button("DesktopScreen","open:journal")
	await button("JournalApp","jr_memo",0)
	var journal=view.source_roots.JournalApp
	var memo=view.by_ref(journal.unity_components.JournalApp.memoInput)
	memo.text="시장 공개 기사 확인"
	await button("JournalApp","jr_memo_save")
	check("journal_memo",view.g.S.Trades[0].Note=="시장 공개 기사 확인")
	await button("DesktopScreen","open:stock")
	await button("DesktopScreen","pause")
	check("pause_cover",view.market_speed()==0 and view.ui.flag("DesktopScreen","paused_cover",-1,""))
	await button("DesktopScreen","resume")
	view.notification(Node.NOTIFICATION_APPLICATION_FOCUS_OUT)
	var focus_tick=view.g.S.CurrentTick
	var focus_subindex=view.g.S.SubIndex
	view._process(2.0)
	check("focus_out_cover",view.g.user_paused and view.market_speed()==0 and view.ui.flag("DesktopScreen","paused_cover",-1,"") and view.g.S.CurrentTick==focus_tick and view.g.S.SubIndex==focus_subindex)
	await button("DesktopScreen","resume")
	await button("DesktopScreen","menu")
	await button("DesktopScreen","end_day")
	await button("ModalLayer","b",1)
	check("settlement",view.screen=="SettlementScreen")
	await button("SettlementScreen","review_open")
	check("settlement_review",view.ui.review_open and view.g.S.Today.ReviewOpened and view.ui.list_count("SettlementScreen","rv_events")>=2)
	await button("SettlementScreen","review_close")
	await button("SettlementScreen","confirm")
	await button("HomeScreen","sleep")
	if not view.modal.is_empty(): await button("ModalLayer","b",1)
	if view.screen=="CutscenePlayer": await button("CutscenePlayer","skip")
	check("day_two",view.g.S.Day==2 and view.g.S.Condition==100 and view.screen=="HomeScreen")
	var log_root=view.g.save_dir.get_base_dir()+"/playlogs"
	var found_log=false
	var folders=DirAccess.get_directories_at(log_root) if DirAccess.dir_exists_absolute(log_root) else PackedStringArray()
	for folder in folders:
		var dir=log_root+"/"+folder
		if FileAccess.file_exists(dir+"/day_01.json") and FileAccess.file_exists(dir+"/days.md") and FileAccess.file_exists(dir+"/days.csv"):
			found_log=true
	check("play_log_exports",found_log)
	print("UI_RESULT ",JSON.stringify(failures))
	view.queue_free()
	await process_frame
	quit(0 if failures.is_empty() else 1)
