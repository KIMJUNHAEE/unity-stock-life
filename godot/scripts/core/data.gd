extends RefCounted

var config: Dictionary
var content: Dictionary = {}
var defaults: Dictionary
var resources: Dictionary = {}
var textures: Dictionary = {}
var content_files: Dictionary = {}
var modified: Dictionary = {}

func _init():
	defaults = read_json("res://data/state_defaults.json")
	for key in ["game_config", "companies", "events", "news", "community_posts", "community_comments", "story_milestones"]:
		content_files[key] = "res://data/" + key + ".json"
	reload_content(true)
	for r in read_json("res://data/resource_manifest.json"):
		resources[r.guid] = r

func reload_content(force: bool) -> Dictionary:
	var report = {"changed": [], "errors": []}
	for key in content_files:
		var path: String = content_files[key]
		var stamp = FileAccess.get_modified_time(path)
		if not force and stamp == modified.get(key,-1): continue
		modified[key] = stamp
		var parser = JSON.new()
		if parser.parse(FileAccess.get_file_as_string(path)) != OK:
			report.errors.append(path + " · " + parser.get_error_message())
			continue
		var raw = parser.data
		if key == "game_config":
			if not raw is Dictionary or not raw.has_all(["balance","job","theme","dialogue","sound","cutscenes","shop","names"]):
				report.errors.append(path + " · 필수 설정 누락")
				continue
			config.merge(raw,true)
		else:
			var entries = raw if raw is Array else null
			if raw is Dictionary:
				for value in raw.values():
					if value is Array:
						entries = value
						break
			if entries == null:
				report.errors.append(path + " · 콘텐츠 목록 누락")
				continue
			content[key] = entries
		report.changed.append(path)
	return report

static func read_json(file: String):
	if not FileAccess.file_exists(file): return {}
	var result = JSON.parse_string(FileAccess.get_file_as_string(file))
	return result if result != null else {}

func record(type: String, overrides: Dictionary = {}) -> Dictionary:
	var d = defaults.get(type, {}).duplicate(true)
	for k in d:
		if d[k] is Dictionary and d[k].has("$type"): d[k] = record(d[k]["$type"])
	d.merge(overrides, true)
	return d

func find(list: Array, key: String, field: String = "key") -> Dictionary:
	for it in list:
		if str(it.get(field, "")) == key: return it
	return {}

func company(id) -> Dictionary:
	return find(content.companies, str(id), "id")

func company_name(id) -> String:
	return company(id).get("stock_name", str(id))

func item(id) -> Dictionary:
	return find(config.shop.items, str(id), "id")

func scene(id) -> Dictionary:
	if config.cutscenes.defaultScene.id == id: return config.cutscenes.defaultScene
	var found = find(config.cutscenes.scenes, str(id), "id")
	if found.is_empty() and config.dialogue.intro.id == id: return config.dialogue.intro
	return found

func texture(ref):
	if not ref is Dictionary: return null
	var guid = ref.get("guid", "")
	if not resources.has(guid): return null
	if not textures.has(guid): textures[guid] = load(resources[guid].path)
	var id=str(ref.get("fileID",0))
	var key=guid+":"+id
	if textures.has(key): return textures[key]
	var full=textures[guid]
	var importer=resources[guid].meta.get("TextureImporter",{})
	for sprite in importer.get("spriteSheet",{}).get("sprites",[]):
		if str(sprite.internalID)!=id: continue
		var r=sprite.rect
		var atlas=AtlasTexture.new()
		atlas.atlas=full
		atlas.region=Rect2(r.x,full.get_height()-r.y-r.height,r.width,r.height)
		atlas.filter_clip=true
		textures[key]=atlas
		return atlas
	textures[key]=full
	return full

func theme_color(key: String, theme_key: String = "") -> Color:
	if key.begins_with("#"): return Color(key)
	var tk = theme_key if not theme_key.is_empty() else config.theme.defaultTheme
	for t in config.theme.themes:
		if t.key != tk: continue
		for c in t.colors:
			if c.key == key: return rgba(c.value)
	if tk != config.theme.defaultTheme: return theme_color(key)
	return Color.MAGENTA

static func rgba(c) -> Color:
	if c is String: return Color(c)
	if c is Dictionary: return Color(c.get("r",1),c.get("g",1),c.get("b",1),c.get("a",1))
	return Color.WHITE

static func even_round(x: float) -> int:
	var lo = floor(x)
	if x - lo == 0.5: return int(lo) if int(lo) % 2 == 0 else int(lo) + 1
	return int(floor(x + 0.5))

static func won(x) -> String:
	var s = str(absi(even_round(float(x))))
	var result = ""
	for i in s.length():
		if i > 0 and (s.length() - i) % 3 == 0: result += ","
		result += s[i]
	return ("−" if float(x) < 0 else "") + result + "원"

static func signed_won(x) -> String:
	return ("+" if float(x) > 0 else "") + won(x)

static func clock(minute: int) -> String:
	minute = posmod(minute, 1440)
	return "%02d:%02d" % [minute / 60, minute % 60]

static func numbers(raw) -> Array:
	if raw is Array: return raw
	var values=[]
	if raw is String:
		var bytes=raw.hex_decode()
		for i in range(0,bytes.size()-7,8): values.append(bytes.decode_s64(i))
	return values

static func int32_numbers(raw) -> Array:
	if raw is Array: return raw
	var result=[]
	if raw is String:
		var bytes=raw.hex_decode()
		for i in range(0,bytes.size()-3,4): result.append(bytes.decode_s32(i))
	return result
