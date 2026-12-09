extends SceneTree
var failures=[]
var view
func _initialize(): call_deferred("run")
func check(name: String,value: bool):
	print("PASS " if value else "FAIL ",name)
	if not value: failures.append(name)
func run():
	view=load("res://scenes/main.tscn").instantiate()
	view.g=view.Game.new("user://port_tests/shifts_"+str(Time.get_ticks_usec()))
	root.add_child(view)
	var job=view.jobs
	for kind in ["office","cafe","tutor","construction","delivery","warehouse"]:
		view.g.new_game(12345)
		job.begin(kind)
		job.act("start",-1,"")
		await process_frame
		var shift=job.shift
		match kind:
			"office":
				for i in range(4):
					if shift.current().wrong[i]: job.act("mark"+str(i),-1,"")
				job.act("submit",-1,"")
			"cafe":
				for ingredient in shift.current().steps:
					for i in shift.c.ingredients.size():
						if shift.c.ingredients[i].id==ingredient: job.act("ing"+str(i),-1,"")
				job.act("make",-1,"")
			"tutor":
				job.act("pick_step",shift.current().wrongStep,"")
				job.act("pick_explain",shift.explains.find(0),"")
				job.act("pick_check",shift.checks.find(0),"")
			"construction":
				job.act("load1",-1,"")
				job.update(shift.c.walkSeconds[0]+0.1)
			"delivery":
				job.update(0.1)
				var target=shift.Destinations[shift.items[0].dest]
				while shift.at!=target:
					var next=shift.at
					if shift.at%4!=target%4: next+=1 if shift.at%4<target%4 else -1
					else: next+=4 if shift.at<target else -4
					shift.delivery_click(next)
					job.update(shift.c.slowSegmentSeconds+0.1)
			"warehouse":
				for i in range(ceili(shift.c.firstBoxSeconds*10)+2): job.update(0.1)
				if not shift.boxes.is_empty(): shift.warehouse_drop(shift.boxes[0],shift.boxes[0].zone)
		check(kind+"_performance",shift.correct>0 and shift.bonus>0)
		shift.elapsed=shift.c.durationSeconds-0.01
		job.update(0.05)
		check(kind+"_settlement",job.phase=="result" and view.g.S.Today.JobKind==kind and view.g.S.Today.JobPay==shift.c.basePay+mini(shift.bonus,shift.c.bonusCap) and is_equal_approx(view.g.S.Condition,100-shift.c.conditionCost))
		await process_frame
	print("SHIFT_RESULT ",JSON.stringify(failures))
	view.queue_free()
	await process_frame
	quit(0 if failures.is_empty() else 1)
