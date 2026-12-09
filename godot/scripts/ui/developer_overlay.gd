extends RefCounted

const Data = preload("res://scripts/core/data.gd")
var root
var game
var show_events = false
var reload_errors: Array = []

func _init(main):
	root = main
	game = main.g

func toggle(source: String):
	root.source_roots[source].visible = not root.source_roots[source].visible

func reload(force: bool):
	var report = game.data.reload_content(force)
	if not report.errors.is_empty():
		reload_errors = report.errors
		for message in reload_errors: root.toast("[데이터 오류] " + message)
	elif force or not report.changed.is_empty():
		reload_errors.clear()
		root.toast("설정과 데이터를 다시 불러왔습니다 (F5)" if force else "데이터 다시 불러옴: " + ", ".join(report.changed))

func act(source: String, action: String):
	if action == "close":
		root.source_roots[source].hide()
		return
	if action == "reload":
		reload(true)
		return
	if source != "DebugPanel" or game.S.is_empty(): return
	var s: Dictionary = game.S
	s.Today.LogDebugUsed = true
	match action:
		"cash_100k": s.Cash += 100000
		"cash_1m": s.Cash += 1000000
		"cond_100": s.Condition = 100
		"cond_15": s.Condition = 15
		"skip_job":
			if s.Phase == "morning": game.skip_job()
		"adv_30": game.advance_ticks(30)
		"adv_end": game.advance_ticks(100000)
		"settle":
			if s.Phase != "night":
				game.prepare_settlement()
				root.go("SettlementScreen")
		"save":
			if game.save_game(): root.toast("저장했습니다")
		"reset_gallery":
			root.confirm("갤러리 초기화", "회차와 무관한 컷신 수집 기록을 모두 지웁니다.", "지우기", func():
				game.gallery = {"Entries": {}}
				game.save_meta())
		"toggle_events": show_events = not show_events

func flag(key: String) -> bool:
	if game.S.is_empty(): return false
	match key:
		"has_run": return true
		"show_events": return show_events
		"morning": return game.S.Phase == "morning"
		"market_open": return game.market_open()
		"not_night": return game.S.Phase != "night"
	return false

func text(source: String, key: String, index: int):
	if source == "InfoOverlay":
		if key != "info": return null
		var files: Array[String] = []
		for path in game.data.content_files.values(): files.append("· " + path)
		return "편집 방법\n· 화면 배치·색·이미지: Godot 씬 트리에서 UI 노드를 선택해 수정\n· 수치·문구: res://data/game_config.json\n· F5 다시 읽기 · F12 디버그 · Space 시장 일시정지 · Esc 창 닫기\n\n저장 위치: %s\n\n%s\n%s" % [ProjectSettings.globalize_path(game.save_dir), "\n".join(files), "\n".join(reload_errors)]
	if key == "events_label": return "사건 목록 숨기기" if show_events else "사건 목록 보기 (스포일러)"
	var s: Dictionary = game.S
	if s.is_empty(): return "게임을 시작하면 더 많은 항목이 보입니다." if key == "info" else ""
	if key == "info": return "시드 %s · 틱 %d/%d · 대기 피드 %d" % [s.Seed, s.CurrentTick, game.session_end(), s.Pending.size()]
	var i = s.Events.size() - 1 - index
	if index < 0 or i < 0: return ""
	var event: Dictionary = s.Events[i]
	match key:
		"e_line1": return "%s %s · %s (%s)" % [event.Id, game.data.company_name(event.CompanyId), event.OutcomeId, event.Tone]
		"e_line2": return "소문 %s · 공식 %d일 %s" % ["%d일 %s" % [game.day_of_tick(event.RumorTick), game.clock_of(event.RumorTick)] if event.HasRumor else "없음", game.day_of_tick(event.OfficialTick), game.clock_of(event.OfficialTick)]
		"e_line3": return "효과 %.2f%% · 선반영 %.0f%% · 기대감 %.2f%%" % [(exp(event.Impact) - 1) * 100, event.PricedIn * 100, event.Hype * 100]
	return null
