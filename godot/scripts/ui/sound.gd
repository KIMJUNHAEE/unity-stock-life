extends Node

const MARKET_SIGNALS = ["feed_new", "trade_buy", "trade_sell", "market_open"]
var game
var last_play: Dictionary = {}
var active_bgm = ""
var music: AudioStreamPlayer
var outgoing: AudioStreamPlayer
var voices: Array[AudioStreamPlayer] = []
var focused = true
var fade = 1.0
var outgoing_gain = 0.0
var pending_click = false
var specific_event = false

func setup(sim):
	game = sim
	music = add_player()
	outgoing = add_player()
	game.sound.connect(play_event)

func add_player() -> AudioStreamPlayer:
	var player = AudioStreamPlayer.new()
	add_child(player)
	return player

func set_scene(screen: String):
	var key = "bgm_home"
	match screen:
		"DesktopScreen", "CutscenePlayer", "SettlementScreen": key = "bgm_market"
		"JobScreen", "DeliveryGame", "TutorGame", "ConstructionGame", "OfficeGame", "CafeGame", "WarehouseGame": key = "bgm_job"
	if active_bgm == key: return
	active_bgm = key
	var old = music
	music = outgoing
	outgoing = old
	outgoing_gain = db_to_linear(outgoing.volume_db)
	music.stop()
	var audio = stream_for(game.data.find(game.C.sound.slots,key))
	if audio != null:
		audio = audio.duplicate()
		if audio is AudioStreamWAV: audio.loop_mode = AudioStreamWAV.LOOP_FORWARD
		elif audio is AudioStreamOggVorbis or audio is AudioStreamMP3: audio.loop = true
		music.stream = audio
		music.volume_db = linear_to_db(0.00001)
		music.play()
	fade = 0.0

func stream_for(slot: Dictionary) -> AudioStream:
	var reference: Dictionary = slot.get("clip",{})
	var resource: Dictionary = game.data.resources.get(reference.get("guid",""),{})
	return load(resource.path) as AudioStream if not resource.is_empty() else null

func volume(channel: String) -> float:
	if game.settings.MasterMute: return 0.0
	var master = game.settings.MasterVolume
	if master < 0: master = game.C.sound.masterDefault
	var prefix = "Bgm" if channel == "bgm" else "Sfx"
	if game.settings[prefix+"Mute"]: return 0.0
	var level = game.settings[prefix+"Volume"]
	if level < 0: level = game.C.sound[channel+"Default"]
	return clampf(master,0,1) * clampf(level,0,1)

func _notification(what):
	if what == NOTIFICATION_APPLICATION_FOCUS_OUT: focused = false
	elif what == NOTIFICATION_APPLICATION_FOCUS_IN: focused = true

func _process(dt):
	if game == null: return
	if pending_click and not specific_event: play_effect("ui_click")
	pending_click = false
	specific_event = false
	fade = minf(1.0, fade + dt / maxf(0.01, game.C.sound.bgmFadeSeconds))
	var audible = focused or not game.C.sound.muteWhenUnfocused
	var slot = game.data.find(game.C.sound.slots,active_bgm)
	var gain = volume("bgm") * slot.get("volume",1.0) if audible else 0.0
	music.volume_db = linear_to_db(maxf(0.00001,gain*fade))
	outgoing.volume_db = linear_to_db(maxf(0.00001,outgoing_gain*(1.0-fade) if audible else 0.0))
	if fade >= 1.0 and outgoing.playing: outgoing.stop()

func play_event(key: String):
	if key == "ui_click": pending_click = true
	else: play_effect(key)

func play_effect(key: String):
	if game.hidden_sim or not focused and game.C.sound.muteWhenUnfocused: return
	if game.user_paused and MARKET_SIGNALS.has(key): return
	specific_event = true
	var slot = game.data.find(game.C.sound.slots,key)
	if slot.is_empty() or slot.bgm: return
	var audio = stream_for(slot)
	if audio == null: return
	var now = Time.get_ticks_msec()/1000.0
	if now - last_play.get(key,-100.0) < slot.minInterval: return
	last_play[key] = now
	var gain = volume("sfx") * slot.volume
	if gain <= 0.001: return
	var voice: AudioStreamPlayer
	for player in voices:
		if not player.playing:
			voice = player
			break
	if voice == null:
		if voices.size() >= maxi(1,game.C.sound.maxVoices): return
		voice = add_player()
		voices.append(voice)
	voice.stream = audio
	voice.volume_db = linear_to_db(gain)
	voice.play()
