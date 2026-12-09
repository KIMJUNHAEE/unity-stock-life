extends RefCounted

const Data = preload("res://scripts/core/data.gd")
const COLUMNS = [
	"일차", "기록 파일", "시드·설정 해시", "제안 2종", "선택 직종", "근무 실제 초",
	"기본급", "실제 성과·보너스", "공제", "실제 수령액", "실수 유형", "퇴근 컨디션",
	"음식 종류·사용 시장 분·비용·회복 전후", "버려진 회복량", "장 종료 시장 분",
	"실제 읽기·거래 시간", "종료 컨디션·행복도와 사유", "실현·평가 손익", "구매·상환", "장면",
	"다음 선택 이유", "관련 AC·증거", "눈 감김 (시각·배속·실제 초·가려진 분)", "자동 진행 표시",
]

static func export_day(game):
	var seed = "%016x" % game.seed_int() if game.seed_int() >= 0 else "%08x%08x" % [game.seed_int() >> 32 & 0xffffffff, game.seed_int() & 0xffffffff]
	var run_dir = game.save_dir.get_base_dir() + "/playlogs/run_" + seed
	var base_name = "day_%02d" % game.S.Day
	var filename = base_name + ".json"
	var attempt = 2
	while FileAccess.file_exists(run_dir + "/" + filename):
		filename = "%s_try%d.json" % [base_name, attempt]
		attempt += 1
	var row = day_row(game)
	row[COLUMNS[1]] = filename
	if not game.write_atomic(run_dir + "/" + filename, row): return
	write_tables(run_dir, seed)

static func day_row(game) -> Dictionary:
	var s: Dictionary = game.S
	var day: Dictionary = s.Today
	var offers: Array[String] = []
	for kind in game.jobs_on(day.Day): offers.append(game.job_name(kind))
	var job_name: String = game.job_name(day.JobKind) if day.JobKind != null else ""
	var job = day.get("MorningChoice")
	if day.JobDone: job = job_name + (" (중도 포기)" if day.JobQuit else "")
	elif day.JobSkipped: job = "쉬기"
	elif job == null: job = "근무 안 함"
	var purchases: Array[String] = []
	if not day.LogPurchases.is_empty(): purchases.append("가구 " + "·".join(day.LogPurchases))
	if day.TookLoan: purchases.append("대출 " + Data.won(day.LoanAmount))
	if day.RepaidLoan > 0: purchases.append("대출 상환 " + Data.won(day.RepaidLoan))
	if day.AutoRepaid > 0: purchases.append("자동 상환 " + Data.won(day.AutoRepaid))
	if day.RepaidStartingDebt > 0: purchases.append("시작 부채 상환 " + Data.won(day.RepaidStartingDebt))
	if day.LifeAction != null and day.LifeAction != "": purchases.append("생활 " + day.LifeAction)
	var scenes: Array[String] = []
	if day.JobSnapPlayed: scenes.append("퇴근 장면(%s)" % job_name)
	if day.CutscenePlayed != null and day.CutscenePlayed != "": scenes.append(day.CutscenePlayed + (" (새로 봄)" if day.NightCutsceneIsNew else ""))
	if day.NightStoryMilestone != null and day.NightStoryMilestone != "": scenes.append("구간 " + day.NightStoryMilestone)
	var end_clock = "거래 시작 안 함"
	if day.LogSessionEndMinute >= 0:
		end_clock = "%s (시장 %d분%s%s)" % [Data.clock(day.LogSessionEndMinute), day.LogSessionEndMinute - s.SessionStartMinute, ", 조기 종료" if day.EndedEarly else "", ", 연장" if day.Extended else ""]
	var automation: Array[String] = []
	if day.LogAutoTicks > 0: automation.append("강제 진행 %d분" % day.LogAutoTicks)
	if day.LogDebugUsed: automation.append("디버그 패널 사용")
	var values = [
		day.Day, "", "%s / 설정 트리 SHA256 %s" % [s.Seed, FileAccess.get_sha256("res://data/game_config.json")],
		" · ".join(offers), job, "%.1f" % day.LogJobSeconds if day.LogJobSeconds >= 0 else "",
		Data.won(maxi(0, day.JobPay - day.JobBonus) if not day.JobQuit else 0) if day.JobDone else "",
		"%s / 상한 %s" % [Data.won(day.JobBonus), Data.won(day.JobBonusCap)] if day.JobDone else "",
		Data.won(day.JobGarnish) if day.JobDone else "", Data.won(day.JobPay - day.JobGarnish) if day.JobDone else "",
		day.JobMistake, "%.1f" % day.JobEndCondition if day.JobEndCondition >= 0 else "",
		" / ".join(day.LogFood) if not day.LogFood.is_empty() else ("결식" if day.MealKind == null or day.MealKind == "" else ""),
		"%.1f" % day.LogWastedRestore, end_clock,
		"읽기 %.0f초 · 거래 %.0f초 · 수동 정지 %.0f초" % [day.LogReadSeconds, day.LogTradeSeconds, day.LogPausedSeconds],
		"장 종료 컨디션 %.1f · 행복도 %.1f→%.1f (%s)" % [day.LogCloseCondition, day.HappyMorning, s.Happiness, ", ".join(day.HappyLog)],
		"실현 %s · 평가 %s · 수수료 %s · 매수 %d/매도 %d" % [Data.won(day.Realized), Data.won(game.unrealized()), Data.won(day.FeesPaid), day.Buys, day.Sells],
		" / ".join(purchases), " / ".join(scenes), "", "AC-010·AC-012·AC-016 / EV-MANUAL-7D-001",
		" / ".join(day.LogBlinks), " · ".join(automation),
	]
	var row = {}
	for i in COLUMNS.size(): row[COLUMNS[i]] = values[i] if values[i] != null else ""
	return row

static func write_tables(run_dir: String, seed: String):
	var csv = FileAccess.open(run_dir + "/days.csv", FileAccess.WRITE)
	var markdown = FileAccess.open(run_dir + "/days.md", FileAccess.WRITE)
	if csv == null or markdown == null:
		push_warning("직접 플레이 일별 표 저장 실패")
		return
	csv.store_string("\ufeff")
	csv.store_csv_line(PackedStringArray(COLUMNS))
	markdown.store_line("# 직접 플레이 일별 기록 (run_%s)\n\n증거 ID EV-MANUAL-7D-001 · AC-006·AC-010·AC-011·AC-012·AC-016\n\n다음 선택 이유는 플레이한 사람이 작성합니다. 강제 진행이나 디버그 사용은 자동 진행 표시에 기록됩니다.\n" % seed)
	markdown.store_line("| " + " | ".join(COLUMNS) + " |")
	markdown.store_line("|" + " --- |".repeat(COLUMNS.size()))
	for filename in DirAccess.get_files_at(run_dir):
		if not filename.begins_with("day_") or not filename.ends_with(".json"): continue
		var row = Data.read_json(run_dir + "/" + filename)
		if not row is Dictionary: continue
		var cells = PackedStringArray()
		var markdown_cells = PackedStringArray()
		for column in COLUMNS:
			var cell = str(row.get(column,""))
			cells.append(cell)
			markdown_cells.append(cell.replace("|", "/").replace("\n", "<br>"))
		csv.store_csv_line(cells)
		markdown.store_line("| " + " | ".join(markdown_cells) + " |")
