extends Control
# Unity coordinates and bindings remain editable on each imported node.
@export var unity_id: int
@export var source: String
@export var unity_components: Dictionary
var main
var list_index=-1
var list_key=""
var list_items=[]
var list_template
var base_color=Color.WHITE
var last_texture
var hover_on=false
var original_offsets: Vector4
var host
var fitted_parent_size=Vector2(-1,-1)

func setup(owner_main,index: int=-1,key: String=""):
	host=self
	main=owner_main
	list_index=index
	list_key=key
	original_offsets=Vector4(offset_left,offset_top,offset_right,offset_bottom)
	if host is ColorRect: base_color=host.color
	elif host is TextureRect: base_color=self_modulate
	if host is Button and not host.pressed.is_connected(_clicked): host.pressed.connect(_clicked)
	if unity_components.has("ScrollRect") and not gui_input.is_connected(_scroll_input): gui_input.connect(_scroll_input)
	if unity_components.has("HoverReveal"):
		mouse_filter=MOUSE_FILTER_PASS
		mouse_entered.connect(func(): hover_on=true)
		mouse_exited.connect(func(): hover_on=false)
	if unity_components.has("CandleChart"):
		var chart=Control.new()
		chart.set_script(load("res://scripts/ui/candle_chart.gd"))
		chart.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
		chart.main=main
		chart.chart_config=unity_components.CandleChart
		add_child(chart)
	if host is LineEdit:
		for child in get_children():
			if child is CanvasItem: child.hide()
	fit_aspect()

func _clicked():
	if main==null or not unity_components.has("BindButton"): return
	main.act(source,str(unity_components.BindButton.get("action","")),list_index,list_key)

func _scroll_input(event):
	if not event is InputEventMouseButton or not event.pressed: return
	if event.button_index!=MOUSE_BUTTON_WHEEL_UP and event.button_index!=MOUSE_BUTTON_WHEEL_DOWN: return
	var content=main.by_ref(unity_components.ScrollRect.m_Content)
	if content==null: return
	var delta=unity_components.ScrollRect.get("m_ScrollSensitivity",40)*(1 if event.button_index==MOUSE_BUTTON_WHEEL_UP else -1)
	content.position.y=clampf(content.position.y+delta,minf(0,size.y-content.size.y),0)
	accept_event()

func refresh():
	if main==null: return
	var parent=get_parent()
	if parent is CanvasItem and not parent.is_visible_in_tree(): return
	if unity_components.has("BindShow"):
		var b=unity_components.BindShow
		visible=main.lookup_flag(source,str(b.get("key","")),list_index,list_key)!=bool(b.get("invert",false))
	if not is_visible_in_tree(): return
	fit_aspect()
	if unity_components.has("BindText") and host is Label:
		var b=unity_components.BindText
		var value=main.lookup_text(source,str(b.get("key","")),list_index,list_key)
		if value!=null and host.text!=str(value): host.text=str(value)
		if b.get("colorKey")!=null and b.colorKey!="": tint(main.lookup_color(source,b.colorKey,list_index,list_key))
	if unity_components.has("BindButton") and host is Button:
		var b=unity_components.BindButton
		if b.get("enableKey")!=null and b.enableKey!="": host.disabled=not main.lookup_flag(source,b.enableKey,list_index,list_key)
	if unity_components.has("BindImage"):
		var b=unity_components.BindImage
		if b.get("spriteKey")!=null and b.spriteKey!="" and host is TextureRect:
			var tex=main.lookup_sprite(source,b.spriteKey,list_index,list_key)
			if host.texture!=tex:
				host.texture=tex
				if host.texture!=null:
					host.stretch_mode=TextureRect.STRETCH_KEEP_ASPECT_CENTERED
					apply_prop_fit()
			var placeholder=main.by_ref(b.get("placeholder",{}))
			if placeholder!=null: placeholder.visible=tex==null
			self_modulate=Color.WHITE if tex!=null else base_color
			if b.get("hideWhenEmpty",false) and tex==null: self_modulate.a=0
		if b.get("colorKey")!=null and b.colorKey!="": tint(main.lookup_color(source,b.colorKey,list_index,list_key))
	if unity_components.has("ThemeColor"):
		var b=unity_components.ThemeColor
		var shade=main.palette(str(b.get("colorKey","")))
		shade.a *= b.get("alphaMultiplier",1.0)
		tint(shade)
	if unity_components.has("BindFill"):
		var f=clampf(main.lookup_value(source,str(unity_components.BindFill.key),list_index,list_key),0,1)
		anchor_right=f
	if unity_components.has("UIList"): update_list()
	apply_layout()

func fit_aspect():
	if not unity_components.has("AspectRatioFitter") or not get_parent() is Control: return
	var fit=unity_components.AspectRatioFitter
	var area=get_parent().size
	if area==fitted_parent_size or area.x<=0 or area.y<=0: return
	fitted_parent_size=area
	var ratio=maxf(0.01,fit.m_AspectRatio)
	var final_size=area
	match int(fit.m_AspectMode):
		1: final_size=Vector2(size.x,size.x/ratio)
		2: final_size=Vector2(size.y*ratio,size.y)
		3: final_size=Vector2(minf(area.x,area.y*ratio),minf(area.y,area.x/ratio))
		4: final_size=Vector2(maxf(area.x,area.y*ratio),maxf(area.y,area.x/ratio))
		_: return
	set_anchors_preset(Control.PRESET_TOP_LEFT)
	size=final_size
	position=(area-final_size)/2

func tint(value):
	if value==null: return
	var c=value if value is Color else main.palette(str(value))
	if host is Label: add_theme_color_override("font_color",c)
	elif host is ColorRect: host.color=c
	elif host is TextureRect or host is NinePatchRect: self_modulate=c
	elif host is Button:
		var style=get_theme_stylebox("normal")
		if style is StyleBoxFlat and style.bg_color!=c:
			style=style.duplicate()
			style.bg_color=c
			add_theme_stylebox_override("normal",style)

func update_list():
	var b=unity_components.UIList
	if list_template==null:
		list_template=main.by_ref(b.template)
		if list_template==null: return
		list_template.hide()
	var count=main.list_count(source,str(b.listKey))
	var content=main.by_ref(b.get("content",{}))
	if content==null: content=list_template.get_parent()
	while list_items.size()>count:
		var item=list_items.pop_back()
		main.unregister_recursive(item)
		item.queue_free()
	while list_items.size()<count:
		var item=list_template.duplicate()
		item.name=list_template.name.replace("Template","Item")+"_"+str(list_items.size())
		content.add_child(item)
		main.register_recursive(item,list_items.size(),str(b.listKey),false)
		item.show()
		list_items.append(item)

func preferred(child,dimension: String) -> float:
	var result=child.size.x if dimension=="Width" else child.size.y
	if child.get("unity_components") is Dictionary:
		var e=child.unity_components.get("LayoutElement",{})
		result=maxf(result,e.get("m_Min"+dimension,-1))
		if e.get("m_Preferred"+dimension,-1)>=0: result=e["m_Preferred"+dimension]
	return result

func apply_layout():
	var group=unity_components.get("VerticalLayoutGroup",unity_components.get("HorizontalLayoutGroup",unity_components.get("GridLayoutGroup",{})))
	if group.is_empty(): return
	var active=[]
	for child in get_children():
		if child is Control and child.visible and not child.is_queued_for_deletion(): active.append(child)
	var pad=group.get("m_Padding",{})
	var x=float(pad.get("m_Left",0))
	var y=float(pad.get("m_Top",0))
	var start_x=x
	var spacing=group.get("m_Spacing",0)
	var vertical=unity_components.has("VerticalLayoutGroup")
	var grid=unity_components.has("GridLayoutGroup")
	var max_height=0.0
	for child in active:
		child.set_anchors_preset(Control.PRESET_TOP_LEFT)
		var w=preferred(child,"Width")
		var h=preferred(child,"Height")
		if grid:
			w=group.m_CellSize.x
			h=group.m_CellSize.y
			if x+w>size.x and x>start_x:
				x=start_x
				y+=h+spacing.y
		elif vertical and group.get("m_ChildForceExpandWidth",false): w=maxf(0,size.x-x-pad.get("m_Right",0))
		elif not vertical and group.get("m_ChildForceExpandHeight",false): h=maxf(0,size.y-y-pad.get("m_Bottom",0))
		child.position=Vector2(x,y)
		child.size=Vector2(w,h)
		max_height=maxf(max_height,y+h)
		if grid: x+=w+spacing.x
		elif vertical: y+=h+float(spacing)
		else: x+=w+float(spacing)
	var fitter=unity_components.get("ContentSizeFitter",{})
	if fitter.get("m_VerticalFit",0)>0: size.y=max_height+pad.get("m_Bottom",0)

func apply_prop_fit():
	if not host is TextureRect or host.texture==null or not unity_components.has("PropFit"): return
	var p=unity_components.PropFit
	var rect=p.contentRect
	var h=p.height
	for item in main.g.C.shop.items:
		if main.g.data.texture(item.image)==host.texture:
			rect={"x":item.contentMin.x,"y":item.contentMin.y,"width":item.contentMax.x-item.contentMin.x,"height":item.contentMax.y-item.contentMin.y}
			if item.roomHeight>0: h=item.roomHeight
			break
	var tw=host.texture.get_width()
	var th=host.texture.get_height()
	var cw=h*(rect.width*tw)/maxf(1,rect.height*th)
	var fw=cw/maxf(0.01,rect.width)
	var fh=h/maxf(0.01,rect.height)
	set_anchors_preset(Control.PRESET_TOP_LEFT)
	position=Vector2(p.foot.x-cw/2-rect.x*fw,p.foot.y+rect.y*fh-fh)
	size=Vector2(fw,fh)
	host.stretch_mode=TextureRect.STRETCH_SCALE
