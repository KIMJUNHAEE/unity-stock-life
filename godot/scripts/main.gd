extends Control
const Game=preload("res://scripts/sim/game.gd")
const Screens=preload("res://scripts/ui/screens.gd")
const Jobs=preload("res://scripts/ui/jobs.gd")
const Sound=preload("res://scripts/ui/sound.gd")
const DeveloperOverlay=preload("res://scripts/ui/developer_overlay.gd")
var g=Game.new()
var ui
var jobs
var developer_overlay
var config_poll_elapsed=0.0
var controls=[]
var by_id={}
var refs={}
var source_roots={}
var screen="TitleScreen"
var modal={}
var toasts=[]
var bubble=""
var bubble_expression="normal"
var bubble_time=0.0
var blink_time=0.0
var blink_duration=0.0
var blink_tick=-1
var blink_speed=0.0
var refresh_accum=0.0
var scene_data={}
var scene_line=0
var scene_chars=0.0
var scene_elapsed=0.0
var scene_replay=false
var scene_done: Callable
var sound_player
var import_picker: FileDialog

func _exit_tree():
	if jobs!=null and jobs.shift!=null: jobs.shift.dispose()
	modal.clear()
	scene_done=Callable()

func _ready():
	g.play_log_enabled=true
	ui=Screens.new(self)
	jobs=Jobs.new(self)
	developer_overlay=DeveloperOverlay.new(self)
	refs=g.data.read_json("res://data/ui_references.json")
	g.toast.connect(toast)
	g.reaction.connect(on_reaction)
	g.blink.connect(begin_blink)
	sound_player=Sound.new()
	add_child(sound_player)
	sound_player.setup(g)
	import_picker=FileDialog.new()
	import_picker.title="Unity 진행 저장 가져오기"
	import_picker.file_mode=FileDialog.FILE_MODE_OPEN_FILE
	import_picker.access=FileDialog.ACCESS_FILESYSTEM
	import_picker.filters=PackedStringArray(["*.json ; Unity run.json"])
	import_picker.file_selected.connect(import_unity_save)
	add_child(import_picker)
	register_recursive(self)
	go("TitleScreen")
	print("[Port] Godot ",Engine.get_version_info().string,"; Unity scene controls=",controls.size())

func register_recursive(node,index: int=-1,key: String="",original: bool=true):
	if node!=self and node.get("unity_components") is Dictionary:
		controls.append(node)
		if original:
			by_id[str(node.unity_id)]=node
			if node.unity_components.has(node.source): source_roots[node.source]=node
		node.setup(self,index,key)
	for child in node.get_children(): register_recursive(child,index,key,original)
func unregister_recursive(node):
	controls.erase(node)
	for child in node.get_children(): unregister_recursive(child)
func by_ref(ref):
	if not ref is Dictionary: return null
	var id=str(int(ref.get("fileID",0)))
	return by_id.get(id,by_id.get(str(int(refs.get(id,0)))))
func palette(key: String) -> Color: return g.data.theme_color(key,g.S.get("ActiveTheme",""))
func go(source: String):
	screen=source
	for name in ["TitleScreen","HomeScreen","JobScreen","DeliveryGame","TutorGame","ConstructionGame","OfficeGame","CafeGame","WarehouseGame","DesktopScreen","SettlementScreen","StoryScreen","CutscenePlayer"]:
		if source_roots.has(name): source_roots[name].visible=name==source
	for name in ["DebugPanel","InfoOverlay"]:
		if source_roots.has(name): source_roots[name].hide()
	if source=="DesktopScreen":
		ui.overlay=""
		g.set_flag("guide_computer")
	if source=="HomeScreen": ui.enter_home()
	if source=="TitleScreen": ui.gallery_open=false
	if sound_player!=null: sound_player.set_scene(source)
	refresh_ui()
func _process(dt):
	for i in range(toasts.size()-1,-1,-1):
		toasts[i].time-=dt
		if toasts[i].time<=0: toasts.remove_at(i)
	bubble_time=maxf(0,bubble_time-dt)
	blink_time=maxf(0,blink_time-dt)
	if blink_time<=0 and blink_tick>=0: finish_blink()
	if screen=="CutscenePlayer":
		scene_chars+=dt*g.C.cutscenes.settings.charsPerSecond*g.settings.TextSpeed
		scene_elapsed+=dt
		var cutscene=source_roots.get("CutscenePlayer")
		if cutscene!=null:
			var zoom=by_ref(cutscene.unity_components.CutscenePlayer.zoomTarget)
			if zoom!=null:
				zoom.pivot_offset=zoom.size/2
				zoom.scale=Vector2.ONE*(1+minf(0.06,scene_elapsed*g.C.cutscenes.settings.cameraZoomPerSecond))
			var overlap=by_ref(cutscene.unity_components.CutscenePlayer.screenOverlay)
			var rect=scene_data.get("screenRect",{})
			if overlap!=null and not rect.is_empty():
				overlap.anchor_left=rect.x
				overlap.anchor_right=rect.x+rect.width
				overlap.anchor_top=1-rect.y-rect.height
				overlap.anchor_bottom=1-rect.y
				overlap.offset_left=0
				overlap.offset_top=0
				overlap.offset_right=0
				overlap.offset_bottom=0
	jobs.update(dt)
	if screen=="DesktopScreen":
		var speed=market_speed()
		if g.S.Phase=="evening" and not g.S.Today.Settled:
			if not g.user_paused and modal.is_empty() and ui.overlay=="" and not ui.minimized:
				if ui.active=="stock": g.S.Today.LogTradeSeconds+=dt
				elif ui.active=="browser": g.S.Today.LogReadSeconds+=dt
			if g.market_open() and g.S.Today.TradingStarted and g.user_paused: g.S.Today.LogPausedSeconds+=dt
		if speed>0: g.advance(dt,speed)
		ui.update_desktop()
	if not g.S.is_empty() and screen!="TitleScreen": ui.update_guide()
	var poll_period=g.C.balance.dev.hotReloadPollSeconds
	config_poll_elapsed+=dt
	if poll_period>0 and config_poll_elapsed>=poll_period:
		config_poll_elapsed=0
		developer_overlay.reload(false)
	refresh_accum+=dt
	if refresh_accum>=0.05:
		refresh_accum=0
		refresh_ui()
func refresh_ui():
	if ui==null: return
	if source_roots.has("ModalLayer"): source_roots.ModalLayer.visible=not modal.is_empty()
	for node in controls.duplicate():
		if is_instance_valid(node) and not node.is_queued_for_deletion(): node.refresh()
	if not g.S.is_empty() and screen in ["HomeScreen","DesktopScreen"]:
		var owner=source_roots.get(screen)
		var vignette=by_ref(owner.unity_components[screen].get("vignette",{})) if owner!=null else null
		if vignette!=null: vignette.modulate.a=g.stage().vignette if screen=="HomeScreen" or g.S.Phase=="evening" else 0.0
func market_speed() -> float:
	if screen!="DesktopScreen" or not modal.is_empty() or g.S.is_empty(): return 0
	if g.user_paused or not g.market_open() or not g.S.Today.TradingStarted: return 0
	if ui.overlay=="condition": return g.C.balance.market.browseSpeed
	if ui.overlay!="": return 0
	if ui.active=="stock" and not ui.minimized: return ui.speed
	if ui.active=="browser" and not ui.minimized: return g.C.balance.market.browseSpeed
	return 1.0
func begin_blink(seconds: float):
	if blink_tick>=0: finish_blink()
	blink_time=seconds
	blink_duration=seconds
	blink_tick=int(g.S.CurrentTick)
	blink_speed=market_speed()
func finish_blink():
	if not g.S.is_empty() and g.S.Today!=null:
		g.S.Today.LogBlinks.append("%s ×%.2f 실제 %.2f초 · 가려진 시장 %d분"%[g.clock_of(blink_tick),blink_speed,blink_duration,maxi(0,g.S.CurrentTick-blink_tick)])
	blink_tick=-1
func _notification(what):
	if what==NOTIFICATION_APPLICATION_FOCUS_OUT and not g.S.is_empty() and g.market_open() and g.S.Today.TradingStarted:
		g.user_paused=true
func _unhandled_key_input(event):
	if not event is InputEventKey or not event.pressed or event.echo: return
	if get_viewport().gui_get_focus_owner() is LineEdit: return
	match event.keycode:
		KEY_I:
			if event.ctrl_pressed and screen=="TitleScreen": import_picker.popup_centered_ratio(0.72)
		KEY_SPACE:
			if screen=="CutscenePlayer": advance_scene()
			elif screen=="DesktopScreen" and modal.is_empty(): g.user_paused=not g.user_paused
			elif screen=="ConstructionGame": jobs.act("hold",-1,"")
		KEY_ENTER:
			if screen=="CutscenePlayer": advance_scene()
		KEY_ESCAPE:
			if not modal.is_empty(): modal={}
			elif source_roots.has("InfoOverlay"): source_roots.InfoOverlay.hide()
		KEY_F1: developer_overlay.toggle("InfoOverlay")
		KEY_F5: developer_overlay.reload(true)
		KEY_F12:
			if g.C.balance.dev.debugPanel: developer_overlay.toggle("DebugPanel")
		KEY_1,KEY_2,KEY_3,KEY_KP_1,KEY_KP_2,KEY_KP_3:
			if screen=="ConstructionGame" and modal.is_empty():
				var number=event.keycode-KEY_0 if event.keycode<KEY_KP_1 else event.keycode-KEY_KP_1+1
				jobs.act("load"+str(number),-1,"")
	refresh_ui()
func import_unity_save(file: String):
	var replace_current=func():
		if not g.import_unity(file):
			toast("Unity 진행 저장을 읽지 못했어요. saves/run.json 파일을 선택하세요.")
			return
		go("HomeScreen")
	if g.has_save(): confirm("Unity 저장 가져오기","선택한 Unity 저장의 복사본으로 Godot의 현재 진행을 바꿉니다.","가져오기",replace_current)
	else: replace_current.call()
func toast(message):
	if message==null or str(message).is_empty(): return
	toasts.append({"text":str(message),"time":g.C.theme.toastSeconds})
	while toasts.size()>5: toasts.pop_front()
func fail(reason) -> bool:
	if reason==null or str(reason).is_empty(): return false
	toast(reason)
	g.sound.emit("ui_invalid")
	return true
func confirm(title: String,body: String,label: String,callback: Callable):
	show_modal(title,body,[{"label":"취소","callback":func(): pass},{"label":label,"callback":callback}])
func show_modal(title: String,body: String,buttons: Array):
	modal={"title":title,"body":body,"buttons":buttons}
	refresh_ui()
func on_reaction(trigger):
	if not g.settings.Reactions: return
	var cfg=g.data.find(g.C.dialogue.reactions,str(trigger))
	if cfg.is_empty() or cfg.lines.is_empty(): return
	if bubble_time>0 and not g.C.dialogue.settings.priorityTriggers.has(trigger): return
	var line=cfg.lines.pick_random()
	bubble=str(line.text)
	bubble_expression=str(line.expression)
	bubble_time=g.C.dialogue.settings.bubbleSeconds
func expression() -> String:
	if bubble_time>0: return bubble_expression
	if g.S.is_empty(): return "normal"
	if g.stage_index()>=2: return "tired"
	return "happy" if g.S.Happiness>=75 else ("sad" if g.S.Happiness<25 else "normal")
func play_scene(value: Dictionary,replay: bool,done: Callable):
	scene_data=value
	scene_line=0
	scene_chars=0
	scene_elapsed=0
	scene_replay=replay
	scene_done=done
	go("CutscenePlayer")
func advance_scene():
	var lines=scene_data.get("lines",[])
	if scene_line<lines.size() and scene_chars<str(lines[scene_line].text).length():
		scene_chars=str(lines[scene_line].text).length()
		return
	scene_line+=1
	scene_chars=0
	if scene_line>=lines.size(): finish_scene()
func finish_scene():
	var id=scene_data.get("id","")
	if g.gallery.Entries.has(id):
		g.gallery.Entries[id].Seen=true
		g.gallery.Entries[id].TimesPlayed+=1
		g.save_meta()
	scene_data={}
	var cb=scene_done
	scene_done=Callable()
	if cb.is_valid(): cb.call()
	else: go("HomeScreen" if not g.S.is_empty() else "TitleScreen")
func act(source: String,action: String,index: int=-1,list: String=""):
	if not modal.is_empty() and source!="ModalLayer": return
	if action.begins_with("open") or action.ends_with("_open") or action in ["menu","settings","condition","pause_settings","schedule"]: g.sound.emit("ui_open")
	elif action.begins_with("close") or action.ends_with("_close") or action in ["back","cancel","minimize"]: g.sound.emit("ui_close")
	else: g.sound.emit("ui_click")
	if source=="ModalLayer":
		if index>=0 and index<modal.buttons.size():
			var cb=modal.buttons[index].callback
			modal={}
			if cb.is_valid(): cb.call()
	elif source=="CutscenePlayer":
		if action=="skip": finish_scene()
		else: advance_scene()
	elif source==jobs.source_name(): jobs.act(action,index,list)
	elif source in ["InfoOverlay","DebugPanel"]: developer_overlay.act(source,action)
	else: ui.act(source,action,index,list)
	refresh_ui()
func lookup_text(source: String,key: String,index: int,list: String):
	if source=="ModalLayer":
		if key=="b_label": return modal.buttons[index].label if not modal.is_empty() and index>=0 and index<modal.buttons.size() else ""
		return modal.get(key,"")
	if source=="ToastLayer":
		return toasts[index].text if index>=0 and index<toasts.size() else ""
	if source==jobs.source_name(): return jobs.text(key,index,list)
	if source in ["InfoOverlay","DebugPanel"]: return developer_overlay.text(source,key,index)
	return ui.text(source,key,index,list)
func lookup_flag(source: String,key: String,index: int,list: String) -> bool:
	if source==jobs.source_name(): return jobs.flag(key,index,list)
	if source=="DebugPanel": return developer_overlay.flag(key)
	return ui.flag(source,key,index,list)
func lookup_value(source: String,key: String,index: int,list: String) -> float:
	if source==jobs.source_name(): return jobs.value(key,index,list)
	return ui.value(source,key,index,list)
func lookup_color(source: String,key: String,index: int,list: String):
	if source==jobs.source_name(): return jobs.color(key,index,list)
	return ui.color(source,key,index,list)
func lookup_sprite(source: String,key: String,index: int,list: String):
	if source==jobs.source_name(): return jobs.sprite(key,index,list)
	return ui.sprite(source,key,index,list)
func list_count(source: String,key: String) -> int:
	if source=="ModalLayer": return modal.get("buttons",[]).size()
	if source=="ToastLayer": return toasts.size()
	if source=="DebugPanel" and key=="events" and developer_overlay.flag("show_events"): return g.S.Events.size()
	if source==jobs.source_name(): return jobs.list_count(key)
	return ui.list_count(source,key)
func draw_chart(chart): ui.draw_chart(chart)
func chart_input(chart,event): ui.chart_input(chart,event)
