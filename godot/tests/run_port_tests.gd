extends SceneTree
const Game=preload("res://scripts/sim/game.gd")
const HashRng=preload("res://scripts/core/hash_rng.gd")
var failures=[]
var checks=[]
func _initialize(): call_deferred("run")
func check(name: String,ok: bool,detail=null):
	checks.append({"name":name,"pass":ok,"detail":detail})
	if not ok: failures.append(name)
	print("PASS " if ok else "FAIL ",name," ",detail if detail!=null else "")
func same_json(a,b) -> bool:
	return JSON.stringify(JSON.parse_string(JSON.stringify(a)))==JSON.stringify(JSON.parse_string(JSON.stringify(b)))
func snapshot(g,name: String):
	g.write_atomic("res://tests/results/godot_reference/"+name+".json",g.S)
func run():
	var g=Game.new("user://port_tests/runtime_"+str(Time.get_ticks_usec()))
	print("HASH ",HashRng.mix(0)," ",HashRng.str_hash("events")," ",HashRng.h(12345,7))
	g.new_game(12345)
	check("new_cash",g.S.Cash==3000000,g.S.Cash)
	check("new_debt",g.S.StartingDebt==300000000,g.S.StartingDebt)
	check("day1",g.S.Day==1 and g.S.CurrentTick==180,g.S.CurrentTick)
	check("first_store",g.jobs_on(1)==["store"],g.jobs_on(1))
	snapshot(g,"start")
	var paid=g.complete_job(60000,"store",true)
	check("job_pay",g.S.Cash==3060000 and paid==0,g.S.Cash)
	check("job_condition",is_equal_approx(g.S.Condition,90),g.S.Condition)
	check("job_duplicate",g.complete_job(60000,"store",true)==0 and g.S.Cash==3060000)
	check("preparation",not g.S.Today.TradingStarted)
	g.ensure_trading_started()
	check("buy",g.buy(g.S.Tradable[0],10).is_empty())
	g.advance_ticks(30)
	check("sell",g.sell(g.S.Tradable[0],5).is_empty())
	check("food",g.use_recovery("meal").is_empty())
	check("one_meal",not g.use_recovery("home_basic").is_empty())
	snapshot(g,"midday")
	g.save_game()
	var before=g.S.duplicate(true)
	var loaded=Game.new(g.save_dir)
	check("load",loaded.load_game())
	check("cash_resume",loaded.S.Cash==before.Cash,[loaded.S.Cash,before.Cash])
	check("seed_resume",loaded.S.Seed==before.Seed)
	check("weekly_resume",same_json(loaded.S.JobSchedule,before.JobSchedule))
	g.advance_ticks(150)
	loaded.advance_ticks(150)
	var resumed=true
	for id in g.S.Tradable:
		var a=g.S.Stocks[id]
		var b=loaded.S.Stocks[id]
		resumed=resumed and a.Price==b.Price and a.Candles.size()==b.Candles.size()
		for i in a.Candles.size():
			for key in ["Tick","O","H","L","C","V"]: resumed=resumed and a.Candles[i][key]==b.Candles[i][key]
	check("market_resume",resumed)
	check("publication_resume",same_json(g.S.Feed,loaded.S.Feed))
	g.prepare_settlement()
	var cash=g.S.Cash
	g.prepare_settlement()
	check("settlement_once",g.S.Cash==cash)
	g.finalize_settlement()
	check("night",g.S.Phase=="night")
	g.prepare_night()
	g.sleep()
	check("next_day",g.S.Day==2 and g.S.Phase=="morning")
	check("sleep_restore",g.S.Condition==100)
	var original_week=g.S.JobSchedule.duplicate(true)
	var future=g.jobs_on(3)[0]
	g.plan_job(3,future)
	check("future_plan",g.planned_job(3)==future and not g.S.Today.JobDone and g.S.Condition==100)
	for day in range(2,8):
		var kind=g.jobs_on(day)[0]
		g.complete_job(g.job_config(kind).basePay,kind)
		g.advance_ticks(180)
		g.finalize_settlement()
		g.sleep()
	check("week_two",g.S.Day==8 and g.jobs_on(8).size()==2 and g.S.History.size()==7)
	check("previous_week_preserved",g.S.JobSchedule[0].Jobs==original_week[0].Jobs and g.planned_job(3)==future)
	snapshot(g,"week2")
	var unity_fixture="res://tests/results/unity_reference/midday.json"
	if FileAccess.file_exists(unity_fixture):
		var before_import=FileAccess.get_sha256(unity_fixture)
		var imported=Game.new(g.save_dir+"/import")
		check("unity_import",imported.import_unity(unity_fixture))
		check("unity_import_read_only",before_import==FileAccess.get_sha256(unity_fixture))
		check("unity_import_fields",imported.S.Seed=="12345" and imported.S.Cash==before.Cash and imported.S.StartingDebt==before.StartingDebt and imported.S.CurrentTick==before.CurrentTick and imported.S.Holdings[g.S.Tradable[0]].Qty==5 and same_json(imported.S.JobSchedule,before.JobSchedule))
		var fixture_dir=g.save_dir+"/unity_copy_fixture"
		var fixture_run=fixture_dir+"/run.json"
		g.write_atomic(fixture_run,g.data.read_json(unity_fixture))
		g.write_atomic(fixture_dir+"/gallery.json",{"Entries":{"CS_daily_first_night":{"Id":"CS_daily_first_night","Seen":true,"TimesPlayed":2,"FirstDay":1,"FirstUnlockedAt":"2026-11-25"}}})
		g.write_atomic(fixture_dir+"/settings.json",{"OrderConfirm":true,"ShowNewsMarkers":false})
		var paths=[fixture_run,fixture_dir+"/gallery.json",fixture_dir+"/settings.json"]
		var hashes=paths.map(func(path): return FileAccess.get_sha256(path))
		var with_meta=Game.new(g.save_dir+"/import_meta")
		var imported_meta=with_meta.import_unity(fixture_run)
		var reopened=Game.new(with_meta.save_dir)
		check("unity_meta_preserved",imported_meta and reopened.gallery.Entries.CS_daily_first_night.TimesPlayed==2 and reopened.gallery.Entries.CS_daily_first_night.Seen and reopened.settings.OrderConfirm and not reopened.settings.ShowNewsMarkers)
		check("unity_meta_read_only",hashes==paths.map(func(path): return FileAccess.get_sha256(path)))
	check_progress()
	print("MODEL_RESULT ",JSON.stringify({"checks":checks,"failures":failures}))
	var output={"checks":checks,"failures":failures,"kind":"automatic model tests, not human play","seed":"12345","engine":Engine.get_version_info()}
	var f=FileAccess.open("res://tests/results/model_tests.json",FileAccess.WRITE)
	if f: f.store_string(JSON.stringify(output,"\t"))
	quit(0 if failures.is_empty() else 1)

func check_progress():
	var g=Game.new("user://port_tests/progress_"+str(Time.get_ticks_usec()))
	g.new_game(12345)
	check("loan_cash_threshold",not g.borrow(300000).is_empty())
	g.S.Cash=100000
	g.skip_job()
	check("loan_before_trading",g.borrow(300000).is_empty() and g.S.Cash==400000 and g.loan_owed()==300000)
	g.ensure_trading_started()
	check("loan_during_trading_blocked",not g.borrow(100000).is_empty())
	var start=g.S.CurrentTick
	var seconds=g.C.balance.market.secondsPerTick
	g.advance(seconds*4+0.001,0.35)
	check("elapsed_market_time_035",g.S.CurrentTick==start+1)
	g.advance_ticks(g.S.TicksPerDay-g.C.balance.market.extensionOfferBeforeTicks-(g.S.CurrentTick-start))
	check("extension_offer",g.extension_due())
	var before_happiness=g.S.Happiness
	g.accept_extension()
	check("extension_accept",g.session_end()==g.base_end()+60 and g.S.Happiness==before_happiness-g.C.balance.happiness.extension and not g.extension_due())
	g.advance_ticks(g.C.balance.market.extensionOfferBeforeTicks)
	var before_condition=g.S.Condition
	g.advance_ticks(1)
	check("extension_drain",g.in_extension() and is_equal_approx(before_condition-g.S.Condition,g.C.balance.condition.extensionDrainPerTick))
	g.finalize_settlement()
	check("same_day_no_interest",g.S.Today.InterestCharged==0)
	var happiness=g.S.Happiness
	check("free_night_recovery",g.do_life_action("walk").is_empty() and g.S.Happiness==happiness+4 and not g.do_life_action("rest").is_empty())
	g.prepare_night()
	var missed=g.S.MissedMealStreak
	var after_night=g.S.Happiness
	g.prepare_night()
	check("meal_penalty_once",missed==1 and g.S.Happiness==after_night)
	g.sleep()
	g.prepare_settlement()
	g.prepare_settlement()
	check("next_day_interest_once",g.S.Loan.Interest==3000 and g.S.Today.InterestCharged==3000)
	var principal=g.S.Loan.Principal
	check("interest_repaid_first",g.repay_loan(10000)==10000 and g.S.Loan.Interest==0 and g.S.Loan.Principal==principal-7000)
	var life_before=g.life_progress()
	check("starting_debt_repayment",g.repay_starting_debt(50000)==50000 and g.S.StartingDebt==299950000 and g.life_progress()==life_before)
	var furniture=g.next_goal_item()
	life_before=g.life_progress()
	check("furniture_progress",g.buy_item(furniture.id).is_empty() and g.S.OwnedItems.has(furniture.id) and g.S.Equipped[furniture.slot]==furniture.id and g.life_progress()==life_before)
	g.S.Happiness=90
	g.S.Today.HappyNegUsed=0
	g.change_happiness(-22,"테스트 손실")
	g.change_happiness(-20,"테스트 결식")
	check("happiness_daily_cap",g.S.Happiness==60 and g.S.Today.HappyNegUsed==30)
	g.S.CumulativeRealized=10000
	g.S.Cash+=4000000
	check("first_story",g.check_story_milestone(g.compute_stats())=="STORY_01_first_goal")
	g.S.StoryChoices["STORY_01_first_goal"]="first_goal_a"
	check("unset_story_blocked",g.check_story_milestone(g.compute_stats())==null)
	g.unlock_scene("CS_daily_first_night")
	g.gallery.Entries.CS_daily_first_night.Seen=true
	g.settings.ShowNewsMarkers=false
	g.save_meta()
	check("gallery_settings_persist",g.data.read_json(g.save_dir+"/gallery.json").Entries.CS_daily_first_night.Seen and not g.data.read_json(g.save_dir+"/settings.json").ShowNewsMarkers)
