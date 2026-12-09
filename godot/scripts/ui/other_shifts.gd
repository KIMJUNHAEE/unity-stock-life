extends RefCounted
const Data=preload("res://scripts/core/data.gd")
const OfficeItems=[["A4 용지 5묶음","A4 용지 3묶음"],["볼펜 세트","볼펜 단품"],["파일철 (파랑)","파일철 (빨강)"],["포스트잇 대","포스트잇 소"],["토너 검정","토너 컬러"],["스테이플러 심","스테이플러"],["클립 상자","집게 상자"],["견출지","라벨지"],["수정 테이프","수정액"],["봉투 (대)","봉투 (중)"]]
const Destinations=[3,11,9]
const PlaceNames=["아파트","사무실","주택"]
const ZoneLabels=["A ○","B △","C □"]
const ZoneColors=["#FFD4DD","#CEF0DC","#D6E5FF"]
var job
var main
var g
var c: Dictionary
var rng: RandomNumberGenerator
var items=[]
var index=0
var correct=0
var late=0
var wrong=0
var missed=0
var bonus=0
var elapsed=0.0
var feedback=0.0
var order_time=0.0
var hint=""
var stage=""
var marks=[]
var slots=[]
var explains=[]
var checks=[]
var step_pick=-1
var explain_pick=-1
var check_pick=-1
var speech=""
var map
var rider
var intersections=[]
var road_images={}
var cones={}
var at=4
var move_to=-1
var queued=-1
var move_progress=0.0
var slow_roads=[]
var boxes=[]
var next_spawn=0.0
var spawned=0
var load_count=0
var stamina=0.0
var position_ratio=0.0
var wobble_points=[]
var wobble_index=0
var wobble_time=0.0
var zone_center=0.0
var zone_width=0.0
var puff_time=0.0
var trips=0

func _init(owner):
	job=owner
	main=job.main
	g=job.g
	rng=job.rng
func at_index(values: Array,i: int,default=null): return values[i] if i>=0 and i<values.size() else default
func current(): return at_index(items,index,{})
func shuffle(values: Array) -> Array:
	for i in range(values.size()-1,0,-1):
		var j=rng.randi_range(0,i)
		var tmp=values[i]
		values[i]=values[j]
		values[j]=tmp
	return values
func reset():
	c=job.cfg()
	index=0; correct=0; wrong=0; late=0; missed=0; bonus=0; elapsed=0; feedback=0; order_time=0; hint=""
	items=[]; slots=[]; marks=[false,false,false,false]
	match job.kind:
		"office":
			var counts=[]
			for i in range(maxi(1,c.docCount)):
				var j=i-int(c.cleanDocsMin)
				counts.append(0 if j<0 else (2 if j%3==2 or j%2==1 else 1))
			for count in shuffle(counts): items.append(make_document(count))
		"cafe":
			var last=-1
			for i in range(maxi(1,c.maxOrders)):
				var n=rng.randi_range(0,c.menus.size()-1)
				if n==last and c.menus.size()>1: n=(n+1+rng.randi_range(0,c.menus.size()-2))%c.menus.size()
				items.append(c.menus[n]);last=n
		"tutor":
			items=shuffle(c.problems.duplicate()).slice(0,int(c.maxSets))
			tutor_next()
		"delivery": setup_delivery()
		"warehouse":
			clear_boxes()
			spawned=0
			next_spawn=c.firstBoxSeconds
		"construction":
			stage="pile"; stamina=c.staminaMax; position_ratio=0; load_count=0; puff_time=0; trips=0; wobble_points=[]
			construction_visuals()
func finish(finished: bool):
	if job.phase!="playing": return
	job.phase="result"
	job.quitting=not finished
	job.result_base=int(c.basePay) if finished else 0
	job.result_bonus=clampi(bonus,0,c.bonusCap) if finished else 0
	job.result_pay=job.result_base+job.result_bonus
	var mistake=null
	if job.kind=="delivery" and late>0: mistake="late"
	elif wrong>0: mistake={"warehouse":"missort","construction":"drop"}.get(job.kind,"wrong")
	job.result_garnish=g.complete_job(job.result_pay,job.kind,finished,job.result_bonus,mistake,(Time.get_ticks_msec()-job.start_ms)/1000.0)
	if job.kind=="warehouse": clear_boxes()
func tick(dt: float):
	if job.kind in ["office","cafe","warehouse"]: dt=minf(dt,0.1)
	elapsed+=dt
	job.time_left=maxf(0,c.durationSeconds-elapsed)
	match job.kind:
		"office","cafe":
			if feedback>0:
				feedback-=dt
				if feedback<=0:
					index+=1
					marks=[false,false,false,false]; slots=[];order_time=0;hint=""
					if index>=items.size(): finish(true)
			else: order_time+=dt
		"delivery": delivery_tick(dt)
		"warehouse": warehouse_tick(dt)
		"construction": construction_tick(dt)
	if elapsed>=c.durationSeconds: finish(true)
func make_document(errors: int) -> Dictionary:
	var month=rng.randi_range(1,12)
	var day=rng.randi_range(1,28)
	var qty=rng.randi_range(3,60)
	var amount=rng.randi_range(12,989)*100
	var pair=OfficeItems[rng.randi_range(0,OfficeItems.size()-1)]
	var original=["%02d/%02d"%[month,day],"%d개"%qty,Data.won(amount),pair[0]]
	var input=original.duplicate()
	var error_marks=[false,false,false,false]
	var positions=shuffle([0,1,2,3])
	for i in errors:
		var row=positions[i]
		error_marks[row]=true
		match row:
			0:
				var altered=day+(-1 if rng.randi_range(0,1)==0 else 1)*rng.randi_range(1,3)
				if altered<1: altered=day+2
				if altered>28: altered=day-2
				input[row]="%02d/%02d"%[month,altered]
			1:
				var tens=int(qty/10.0)
				var ones=qty%10
				var altered=ones*10+tens if qty>=10 and ones!=tens and ones!=0 else qty+(1 if rng.randi_range(0,1)==0 else 10)
				input[row]="%d개"%altered
			2:
				var digits=str(amount)
				var swapped=""
				for attempt in 10:
					var j=rng.randi_range(0,maxi(1,digits.length()-3)-1)
					if digits[j]!=digits[j+1]:
						swapped=digits.left(j)+digits[j+1]+digits[j]+digits.substr(j+2)
						break
				if swapped.is_empty(): swapped=str(amount+100 if int(digits[digits.length()-3])<9 else amount-800)
				input[row]=Data.won(int(swapped))
			3: input[row]=pair[1]
	return {"original":original,"input":input,"wrong":error_marks}
func tutor_next():
	if index>=items.size():
		if job.phase=="playing": finish(true)
		return
	stage="step";step_pick=-1;explain_pick=-1;check_pick=-1
	var p=current()
	explains=shuffle(range(p.explanations.size()))
	checks=shuffle(range(p.checkChoices.size()))
	speech="선생님, 여기 풀었는데 답이 이상해요. 어디가 틀렸을까요?" if index==0 else "이번 것도 봐 주세요."
	hint=""
func tutor_result(right: bool,message: String):
	if right: correct+=1;bonus+=c.setBonus
	else: wrong+=1
	stage="feedback"
	hint=message
	speech="아, 이제 알겠어요!" if right else "아… 다시 볼게요."
	g.sound.emit("job_tutor_submit" if right else "job_wrong")
func act(action: String,i: int):
	if job.phase!="playing" or elapsed>=c.durationSeconds or not main.modal.is_empty(): return
	match job.kind:
		"office":
			if feedback>0 or current().is_empty(): return
			if action.begins_with("mark"):
				var row=int(action.trim_prefix("mark")); marks[row]=not marks[row]
			elif action in ["clean","submit"]:
				if action=="clean": marks=[false,false,false,false]
				var right=marks==current().wrong
				if right: correct+=1;bonus+=c.docBonus;hint="정확해요! +"+Data.won(c.docBonus)
				else: wrong+=1;hint="아쉬워요. 초록은 찾은 칸, 주황은 놓친 칸, 빨강은 원본과 같은 칸이에요."
				feedback=maxf(0.3,c.feedbackSeconds)+(0.0 if right else 0.6)
				g.sound.emit("job_office_submit" if right else "job_wrong")
		"cafe":
			if feedback>0 or current().is_empty(): return
			if action.begins_with("ing") and slots.size()<3:
				var ingredient=at_index(c.ingredients,int(action.trim_prefix("ing")),{})
				if not ingredient.is_empty(): slots.append(ingredient.id);g.sound.emit("job_cafe_ingredient")
			elif action=="undo" and not slots.is_empty(): slots.pop_back()
			elif action=="make" and slots.size()==3:
				if slots==current().steps:
					var on_time=order_time<=c.orderOnTimeSeconds
					if on_time: correct+=1
					else: late+=1
					var add=c.onTimeBonus if on_time else c.lateBonus
					bonus+=add;feedback=c.rightFeedbackSeconds;hint=("완성! 제시간에 나갔어요 +" if on_time else "완성! 조금 늦었어요 +")+Data.won(add)
					g.sound.emit("ui_success")
				else:
					wrong+=1;feedback=c.wrongFeedbackSeconds+0.7;hint="순서가 달라요. 정답: "+recipe(current())
					g.sound.emit("job_wrong")
		"tutor":
			var p=current()
			if p.is_empty(): return
			if action=="pick_step" and stage=="step":
				step_pick=i;stage="explain";speech="아, 거기였군요." if i==p.wrongStep else "음… 거기는 맞게 한 것 같은데요?"
			elif action=="pick_explain" and stage=="explain" and i>=0 and i<explains.size():
				explain_pick=i
				if explains[i]==0: stage="check";speech="그럼 비슷한 문제도 풀 수 있을까요?"
				else: tutor_result(false,p.hint)
			elif action=="pick_check" and stage=="check" and i>=0 and i<checks.size():
				check_pick=i
				tutor_result(checks[i]==0,"정답은 "+p.checkChoices[0]+". "+p.hint)
			elif action=="next" and stage=="feedback": index+=1;tutor_next()
		"construction":
			if action.begins_with("load"): choose_load(int(action.trim_prefix("load")))
			elif action=="hold" and stage=="wobble":
				if absf(marker_pos()-zone_center)<=zone_width/2:
					wobble_index+=1;stage="carry";hint="버텼다!";feedback=1.0;g.sound.emit("ui_success")
				else: drop_load("타이밍이 어긋나 떨어뜨렸어요…")
func ingredient(id) -> Dictionary: return g.data.find(c.ingredients,str(id),"id")
func recipe(menu: Dictionary) -> String:
	var names=[]
	for id in menu.get("steps",[]): names.append(ingredient(id).get("name",id))
	return " → ".join(names)
func flag(key: String) -> bool:
	if job.phase!="playing": return false
	match key:
		"can_submit": return feedback<=0
		"can_pick": return feedback<=0 and slots.size()<3
		"can_make": return feedback<=0 and slots.size()==3
		"can_undo": return feedback<=0 and not slots.is_empty()
		"stage_step","can_step": return stage=="step"
		"stage_explain": return stage=="explain" or stage=="feedback" and check_pick<0
		"stage_check": return stage=="check" or stage=="feedback" and check_pick>=0
		"stage_feedback": return stage=="feedback"
		"can_explain": return stage=="explain"
		"can_check": return stage=="check"
		"at_pile": return stage=="pile"
		"wobble": return stage=="wobble"
	if key.begins_with("f_slot_has:"): return int(key.get_slice(":",1))<slots.size()
	if key.begins_with("f_ing_has:"): return int(key.get_slice(":",1))<c.ingredients.size()
	if key.begins_with("can_load"): return stage=="pile" and stamina+0.001>=load_cost(int(key.right(1)))
	return false
func value(key: String) -> float:
	if key.ends_with("_time_frac"): return clampf(1-elapsed/c.durationSeconds,0,1)
	if key=="f_order_frac": return clampf(1-order_time/c.orderOnTimeSeconds,0,1)
	if key=="c_stamina_frac": return clampf(stamina/c.staminaMax,0,1)
	return 0
func color(key: String,i: int):
	if key.ends_with("_time_color"): return "accent" if value(key.replace("color","frac"))>0.2 else "warning"
	if key=="c_stamina_color": return "mint" if stamina>=load_cost(2) else ("warning" if stamina>=load_cost(1) else "danger")
	if key.begins_with("w_zone_color:"): return ZoneColors[int(key.get_slice(":",1))]
	if key.begins_with("o_row_color:") and not current().is_empty():
		var row=int(key.get_slice(":",1))
		if feedback<=0: return "#FFE3EA" if marks[row] else "#FFFFFF"
		if current().wrong[row]: return "#CFF1DA" if marks[row] else "#FFE0B8"
		return "#FFD3D3" if marks[row] else "#FFFFFF"
	if key in ["st_color","ex_color","ck_color"] and not current().is_empty():
		match key:
			"st_color": return "#FBE0CF" if stage!="step" and i==current().wrongStep else "#F1F5FB"
			"ex_color": return "#D6F1E4" if explain_pick>=0 and at_index(explains,i,-1)==0 else ("#FBE0CF" if i==explain_pick else "#F1F5FB")
			"ck_color": return "#D6F1E4" if check_pick>=0 and at_index(checks,i,-1)==0 else ("#FBE0CF" if i==check_pick else "#F1F5FB")
	if key.begins_with("f_ing_color:") or key.begins_with("f_slot_color:"):
		var item=cafe_binding(key)
		return Data.rgba(item.color) if item.has("color") else null
	if key=="f_order_color" or key=="f_order_bg": return "warning" if order_time>c.orderOnTimeSeconds else "mint"
	if key=="o_color" and job.kind=="delivery":
		var item=at_index(visible_orders(),i,{})
		if item.is_empty(): return null
		return "mint" if item.state=="ontime" else ("warning" if item.state=="late" else ("danger" if item.deadline-elapsed<8 else "text"))
	return null
func cafe_binding(key: String) -> Dictionary:
	var i=int(key.get_slice(":",1))
	if key.begins_with("f_ing"): return at_index(c.ingredients,i,{})
	if key.begins_with("f_slot"): return ingredient(at_index(slots,i,""))
	return current()
func sprite(key: String):
	if job.kind!="cafe": return null
	var item=cafe_binding(key)
	return g.data.texture(item.get("image",item.get("cup")))
func list_count(key: String) -> int:
	match key:
		"steps": return current().get("steps",[]).size()
		"explains": return explains.size()
		"checks": return checks.size()
		"orders": return visible_orders().size()
	return 0
func text(key: String,i: int):
	if c.is_empty(): c=job.cfg()
	if key.ends_with("_title"): return c.name
	if key.ends_with("_howto"): return c.howto
	if key.ends_with("_info"): return "제한 %d초 · 기본급 %s · 보너스 최대 %s · 컨디션 −%d"%[c.durationSeconds,Data.won(c.basePay),Data.won(c.bonusCap),c.conditionCost]
	if key.ends_with("_time") and key!="o_time" or key=="o_time" and job.kind=="office": return "남은 시간 %d초"%ceil(maxf(0,c.durationSeconds-elapsed))
	if key=="r_base": return Data.won(job.result_base)
	if key=="r_bonus": return Data.won(job.result_bonus)
	if key=="r_total": return Data.won(job.result_pay-job.result_garnish)+(" (연체 상환 "+Data.won(job.result_garnish)+")" if job.result_garnish>0 else "")
	if key=="r_note": return "중간에 그만둬서 오늘 알바 수입은 없어요." if job.quitting else "수고했어요. 이제 저녁이에요."
	var cur=current()
	if key.begins_with("o_label:"): return ["날짜","수량","금액","품목"][int(key.get_slice(":",1))]
	if key.begins_with("o_orig:") or key.begins_with("o_in:"):
		var row=int(key.get_slice(":",1))
		if cur.is_empty(): return ""
		return cur.original[row] if key.begins_with("o_orig") else cur.input[row]+("   (다름)" if marks[row] and feedback<=0 else "")
	if key.begins_with("f_recipe:"):
		var menu=at_index(c.menus,int(key.get_slice(":",1)),{})
		return menu.name+"\n"+recipe(menu) if not menu.is_empty() else ""
	if key.begins_with("f_ing:") or key.begins_with("f_slot:"): return cafe_binding(key).get("name",key.get_slice(":",1).to_int()+1 if key.begins_with("f_slot") else "")
	if key.begins_with("w_zone:"): return ZoneLabels[int(key.get_slice(":",1))]+" 구역"
	if key.begins_with("load_label"):
		var n=int(key.right(1))
		return "%d포대 지기  ·  +%s\n체력 %d · %s"%[n,Data.won(n*c.bagBonus),load_cost(n),"휘청 %d번"%wobble_count(n) if wobble_count(n)>0 else "안전"]
	match key:
		"o_doc","f_order_count","t_stats": return "%s %d / %d"%["문서" if key=="o_doc" else ("주문" if key=="f_order_count" else "세트"),mini(index+1,items.size()),items.size()]
		"o_stats","w_stats","d_stats","f_stats","c_stats": return stats_text()
		"o_hint": return hint if feedback>0 else "오른쪽 입력본에서 원본과 다른 칸을 누르세요. 모두 같으면 「이상 없음」."
		"f_hint": return hint if feedback>0 else ("레시피 순서대로 재료를 고르세요 (%d / 3)"%slots.size() if slots.size()<3 else "다 골랐어요. 「완성」을 누르세요.")
		"f_order_name": return cur.get("name","")
		"f_order": return ("차가운 음료" if cur.get("iced",false) else "따뜻한 음료")+(" · 조금 늦었어요" if order_time>c.orderOnTimeSeconds and feedback<=0 else "")
		"t_problem","t_topic","t_check": return cur.get(key.trim_prefix("t_"),"")
		"t_speech": return speech
		"t_feedback": return hint
		"t_stage":
			if stage=="explain" and step_pick!=cur.wrongStep: return "② 틀린 줄은 %d번이에요. 어떻게 설명할까요?"%(cur.wrongStep+1)
			return {"step":"① 풀이에서 틀린 줄을 골라 주세요.","explain":"② 맞아요. 어떻게 설명할까요?","check":"③ 이해했는지 확인 문제를 내 봐요.","feedback":"다음 세트로 넘어가세요."}.get(stage,"")
		"st_text": return "%d.  %s"%[i+1,at_index(cur.get("steps",[]),i,"")]
		"ex_text": return at_index(cur.get("explanations",[]),at_index(explains,i,-1),"")
		"ck_text": return at_index(cur.get("checkChoices",[]),at_index(checks,i,-1),"")
		"r_sets": return "맞힌 세트 %d / 진행 %d"%[correct,correct+wrong]
		"r_docs": return "정확히 판정한 문서 %d건 · 틀린 문서 %d건 · 확인 %d건"%[correct,wrong,correct+wrong]
		"r_bags": return "내려놓은 자재 %d포대 · 떨어뜨림 %d포대 · %d번 왕복"%[correct,wrong,trips]
		"r_cups": return "정시 %d잔 · 늦음 %d잔 · 틀림 %d잔"%[correct,late,wrong]
		"r_orders": return "정시 %d건 · 지연 %d건 · 미완료 %d건"%[correct,late,items.size()-correct-late]
		"r_boxes": return "정확히 분류 %d개 · 다른 구역 %d개 · 지나감 %d개"%[correct,wrong,missed]
		"c_delivered": return "%d포대"%correct
		"c_stamina": return "현장 체력 %d / %d"%[floor(stamina),c.staminaMax]
		"c_hint": return hint if feedback>0 else {"pile":"몇 포대를 질지 고르세요. 숫자키 1·2·3으로도 고를 수 있어요.","carry":"작업 지점까지 걷는 중…","wobble":"휘청! 표시가 초록 구간에 들어오면 「버티기」 (Space)","stunned":"앗… 자재를 다시 가지러 가요.","return":"자재 더미로 돌아가는 중…"}.get(stage,"")
		"w_hint": return hint if feedback>0 else "상자를 끌어서 같은 글자·색의 수레에 놓으세요. (%d / %d개 등장)"%[spawned,c.maxBoxes]
		"d_hint": return hint if feedback>0 else ("이동 중… 다음 교차로를 미리 눌러 둘 수 있어요." if move_to>=0 else "파란 교차로를 눌러 이동해요. 분홍 = 실은 주문의 목적지, 초록 = 가게에 새 주문.")
		"o_dest","o_time","o_state": return delivery_text(key,i)
	return null
func stats_text() -> String:
	var progress=""
	match job.kind:
		"office": progress="정확 %d · 틀림 %d"%[correct,wrong]
		"cafe": progress="정시 %d · 늦음 %d · 틀림 %d"%[correct,late,wrong]
		"delivery": progress="정시 %d · 지연 %d"%[correct,late]
		"warehouse": progress="정확 %d · 다른 구역 %d · 지나감 %d"%[correct,wrong,missed]
		"construction": progress="나른 자재 %d포대 · 떨어뜨림 %d"%[correct,wrong]
	return progress+" · 보너스 "+Data.won(mini(bonus,c.bonusCap))

func fields() -> Dictionary:
	var root=main.source_roots.get(job.source_name())
	return root.unity_components.get(job.source_name(),{}) if root!=null else {}
func node_of(key: String): return main.by_ref(fields().get(key,{}))
func new_image(parent,ref,rect: Rect2,fallback: Color,fit: bool=false):
	var texture=g.data.texture(ref)
	var node
	if texture!=null:
		node=TextureRect.new();node.texture=texture;node.expand_mode=1
		node.stretch_mode=5 if fit else 0
	else: node=ColorRect.new();node.color=fallback
	node.mouse_filter=Control.MOUSE_FILTER_IGNORE
	parent.add_child(node)
	node.position=rect.position;node.size=rect.size
	return node
func load_cost(n: int) -> float: return float(at_index(c.staminaCost,n-1,15*n))
func wobble_count(n: int) -> int:
	var options=c.wobbleCount
	return int(at_index(options if options is Array else Data.int32_numbers(options),n-1,n-1))
func marker_pos() -> float: return pingpong(wobble_time/maxf(c.wobbleSweepSeconds,0.2),1.0)
func choose_load(n: int):
	if stage!="pile" or n<1 or n>3 or stamina+0.001<load_cost(n): return
	stamina-=load_cost(n);load_count=n;position_ratio=0;wobble_points=[];wobble_index=0
	var count=wobble_count(n)
	for i in count: wobble_points.append(clampf((i+1.0)/(count+1.0)+rng.randf_range(-0.07,0.07),0.15,0.88))
	stage="carry"
func construction_tick(dt: float):
	feedback=maxf(0,feedback-dt);puff_time=maxf(0,puff_time-dt)
	match stage:
		"pile": stamina=minf(c.staminaMax,stamina+c.staminaRegen*dt)
		"carry":
			position_ratio+=dt/maxf(0.3,at_index(c.walkSeconds,load_count-1,4.0))
			if wobble_index<wobble_points.size() and position_ratio>=wobble_points[wobble_index]:
				position_ratio=wobble_points[wobble_index];stage="wobble";wobble_time=0
				zone_width=clampf(at_index(c.wobbleZone,load_count-1,0.3),0.05,0.9)
				zone_center=rng.randf_range(0.25+zone_width/2,0.85-zone_width/2)
				g.sound.emit("job_construction_warn")
			elif position_ratio>=1.0:
				position_ratio=1;correct+=load_count;trips+=1;bonus+=load_count*c.bagBonus
				hint="%d포대 내려놓기! +%s"%[load_count,Data.won(load_count*c.bagBonus)]
				puff_time=0.6;feedback=1.8;load_count=0;stage="return";g.sound.emit("ui_success")
		"wobble":
			wobble_time+=dt
			if wobble_time>=maxf(0.2,c.wobbleSweepSeconds)*maxi(1,c.wobbleMaxSweeps): drop_load("버티지 못하고 떨어뜨렸어요…")
		"stunned":
			wobble_time-=dt
			if wobble_time<=0: stage="return"
		"return":
			position_ratio=maxf(0,position_ratio-dt/maxf(0.2,c.returnSeconds))
			if position_ratio==0: stage="pile"
	construction_visuals()
func drop_load(message: String):
	wrong+=load_count;load_count=0;stage="stunned";wobble_time=c.dropStunSeconds;puff_time=0.8;hint=message;feedback=1.8
	g.sound.emit("job_wrong")
func construction_visuals():
	var f=fields()
	var worker=node_of("worker")
	if worker==null: return
	var x=lerpf(f.pathLeft,f.pathRight,position_ratio)
	var moving=stage in ["carry","return"]
	var bob=absf(sin(elapsed*9))*10 if moving else 0.0
	worker.position=Vector2(x-worker.size.x*0.5,f.groundY-bob-worker.size.y)
	worker.scale.x=-1 if stage=="return" else 1
	worker.rotation=deg_to_rad(sin(elapsed*14)*-7 if stage=="wobble" else (10.0 if stage=="stunned" else 0.0))
	var carrying=load_count>0 and stage in ["carry","wobble"]
	var img=node_of("workerImage")
	if img is TextureRect: img.texture=g.data.texture(c.worker if carrying or not c.workerEmpty.has("guid") else c.workerEmpty)
	for n in [2,3]:
		var bag=node_of("bag"+str(n))
		if bag!=null: bag.visible=carrying and load_count>=n
	var zone=node_of("wobbleZone")
	if zone!=null: zone.anchor_left=zone_center-zone_width/2;zone.anchor_right=zone_center+zone_width/2
	var marker=node_of("wobbleMarker")
	if marker!=null: marker.anchor_left=marker_pos();marker.anchor_right=marker_pos()
	var puff=node_of("puff")
	if puff!=null: puff.visible=puff_time>0;puff.position=Vector2(x+60,f.groundY-120)-puff.size/2

func road_key(a: int,b: int) -> int: return mini(a,b)*16+maxi(a,b)
func adjacent(a: int,b: int) -> bool: return (absi(a-b)==1 and int(a/4.0)==int(b/4.0)) or absi(a-b)==4
func map_point(n: int) -> Vector2: return map.size*Vector2(0.11+0.78*(n%4)/3.0,0.13+0.74*int(n/4.0)/2.0)
func setup_delivery():
	map=node_of("map")
	if map==null: return
	if not is_instance_valid(rider): build_map()
	at=4;move_to=-1;queued=-1;move_progress=0
	var destination_counts=[0,0,0]
	for i in range(mini(6,c.orderSpawnTimes.size())):
		var dest=rng.randi_range(0,2)
		if i==2 and destination_counts[dest]==2: dest=(dest+1)%3
		destination_counts[dest]+=1
		var spawn=c.orderSpawnTimes[i]
		items.append({"dest":dest,"spawn":spawn,"deadline":spawn+rng.randf_range(c.orderDeadline.x,c.orderDeadline.y),"state":"waiting"})
	slow_roads=[]
	var candidates=[]
	for key in road_images:
		if int(key/16.0)!=4 and key%16!=4: candidates.append(key)
	slow_roads=shuffle(candidates).slice(0,int(c.obstacleCount))
	for key in road_images:
		road_images[key].color=Color("edd1b8") if slow_roads.has(key) else Color("ccd1e0")
		cones[key].visible=slow_roads.has(key)
	delivery_tick(0)
func build_map():
	new_image(map,c.ground,Rect2(Vector2.ZERO,map.size),Color("dbf0db"))
	for a in range(12):
		for b in range(a+1,12):
			if not adjacent(a,b): continue
			var point_a=map_point(a);var point_b=map_point(b)
			var center=(point_a+point_b)/2
			var dimensions=(point_b-point_a).abs()+Vector2(44,44)
			var key=road_key(a,b)
			road_images[key]=new_image(map,null,Rect2(center-dimensions/2,dimensions),Color("ccd1e0"))
			cones[key]=new_image(map,c.cone,Rect2(center-Vector2(32,32),Vector2(64,64)),Color("ff9955"),true)
	for i in range(4):
		var node=4 if i==0 else Destinations[i-1]
		var ref=[c.store,c.apartment,c.office,c.house][i]
		var delta=Vector2(-118 if node%4==3 else 118,110 if node<4 else -118)
		var building=new_image(map,ref,Rect2(map_point(node)+delta-Vector2(75,75),Vector2(150,150)),Color("f2d9bf"),true)
		var label=Label.new();label.text="가게" if i==0 else PlaceNames[i-1];label.position.y=142;label.size.x=150
		label.horizontal_alignment=HORIZONTAL_ALIGNMENT_CENTER;label.add_theme_color_override("font_color",Color("2e3d52"));label.mouse_filter=Control.MOUSE_FILTER_IGNORE
		building.add_child(label)
	for i in range(12):
		var ring=Button.new();ring.focus_mode=Control.FOCUS_NONE;ring.pressed.connect(delivery_click.bind(i));map.add_child(ring);intersections.append(ring)
		ring.size=Vector2(58,58);ring.position=map_point(i)-ring.size/2
	rider=new_image(map,c.rider,Rect2(Vector2.ZERO,Vector2(110,110)),Color("66bfad"),true)
func delivery_click(node: int):
	if job.phase!="playing" or not main.modal.is_empty(): return
	if move_to>=0:
		if adjacent(move_to,node): queued=node
		return
	if not adjacent(at,node): hint="바로 옆 교차로만 고를 수 있어요.";feedback=1.8;return
	move_to=node;move_progress=0
func visible_orders() -> Array: return items.filter(func(order): return order.spawn<=elapsed)
func delivery_tick(dt: float):
	feedback=maxf(0,feedback-dt)
	if move_to>=0:
		var travel=c.slowSegmentSeconds if slow_roads.has(road_key(at,move_to)) else c.segmentSeconds
		move_progress+=dt/maxf(0.05,travel)
		if move_progress>=1:
			at=move_to;move_to=-1;delivery_arrive()
			if queued>=0 and adjacent(at,queued): move_to=queued;move_progress=0
			queued=-1
	elif job.phase=="playing" and at==4: delivery_arrive()
	if not is_instance_valid(rider): return
	var pos=map_point(at)
	if move_to>=0: pos=pos.lerp(map_point(move_to),clampf(move_progress,0,1))
	rider.position=pos-Vector2(55,85)
	for i in intersections.size():
		var col=Color(1,1,1,0.75)
		for order in visible_orders():
			if order.state=="carried" and Destinations[order.dest]==i: col=Color("ffb89e")
			if order.state=="waiting" and i==4: col=Color("99e0b8")
		if adjacent(move_to if move_to>=0 else at,i): col=Color("8cd1f2")
		if i==queued: col=Color("ffd166")
		var ring=intersections[i]
		if ring.get_meta("color",Color.TRANSPARENT)==col: continue
		ring.set_meta("color",col)
		var style=StyleBoxFlat.new();style.bg_color=col;style.set_corner_radius_all(30)
		for mode in ["normal","hover","pressed"]: ring.add_theme_stylebox_override(mode,style)
func delivery_arrive():
	var count=0
	if at==4:
		for order in visible_orders():
			if order.state=="waiting": order.state="carried";count+=1
		if count>0 and elapsed>0.5: hint="새 주문 %d건을 실었어요."%count;feedback=1.8
		return
	var dest=Destinations.find(at)
	if dest<0: return
	for order in visible_orders():
		if order.state!="carried" or order.dest!=dest: continue
		var on_time=elapsed<=order.deadline
		order.state="ontime" if on_time else "late"
		if on_time: correct+=1;bonus+=c.onTimeBonus
		else: late+=1;bonus+=c.lateBonus
		count+=1
	if count>0: hint="%s에 %d건 배달!"%[PlaceNames[dest],count];feedback=1.8;g.sound.emit("job_delivery_arrive")
func delivery_text(key: String,i: int) -> String:
	var order=at_index(visible_orders(),i,{})
	if order.is_empty(): return ""
	if key=="o_dest": return PlaceNames[order.dest]
	if key=="o_state": return {"waiting":"가게에서 대기","carried":"싣고 가는 중","ontime":"+"+Data.won(c.onTimeBonus),"late":"+"+Data.won(c.lateBonus)}[order.state]
	if order.state=="ontime": return "정시 배달"
	if order.state=="late": return "지연 배달"
	var left=order.deadline-elapsed
	return "마감까지 %d초"%ceil(left) if left>=0 else "마감 %d초 지남"%ceil(-left)

func clear_boxes():
	for box in boxes:
		if is_instance_valid(box.node): box.node.queue_free()
	boxes=[]
func spawn_box():
	var parent=node_of("boxLayer")
	var template=node_of("boxTemplate")
	if parent==null or template==null: return
	var zone=rng.randi_range(0,2)
	var node=template.duplicate(0)
	parent.add_child(node);node.show();node.mouse_filter=Control.MOUSE_FILTER_STOP
	var label=node.get_node_or_null("Label")
	if label is Label: label.text=ZoneLabels[zone]
	var sticker=node.get_node_or_null("Sticker")
	if sticker is TextureRect: sticker.self_modulate=Color(ZoneColors[zone])
	if sticker is ColorRect: sticker.color=Color(ZoneColors[zone])
	var box={"node":node,"zone":zone,"t":0.0,"drag":false}
	node.gui_input.connect(box_input.bind(box))
	boxes.append(box);spawned+=1
	place_box(box)
func place_box(box: Dictionary):
	var beginning=node_of("beltStart")
	var ending=node_of("beltEnd")
	if beginning!=null and ending!=null:
		var start_point=beginning.global_position+beginning.size/2
		var end_point=ending.global_position+ending.size/2
		box.node.global_position=start_point.lerp(end_point,box.t)-box.node.size/2
func warehouse_tick(dt: float):
	feedback=maxf(0,feedback-dt)
	if spawned<c.maxBoxes and elapsed>=next_spawn and boxes.size()<maxi(1,c.maxOnBelt):
		spawn_box();next_spawn=elapsed+maxf(0.5,c.spawnInterval)
	var travel=(c.slowSpeedMult if elapsed<c.slowSeconds else 1.0)/maxf(1,c.travelSeconds)
	for box in boxes.duplicate():
		if box.drag: continue
		box.t+=dt*travel
		if box.t>=1:
			missed+=1
			remove_box(box,"상자 하나가 끝까지 지나갔어요.")
		else: place_box(box)
	if spawned>=c.maxBoxes and boxes.is_empty(): finish(true)
func box_input(event,box: Dictionary):
	if job.phase!="playing" or not main.modal.is_empty(): return
	if event is InputEventMouseButton and event.button_index==MOUSE_BUTTON_LEFT:
		if event.pressed: box.drag=true;box.node.move_to_front()
		elif box.drag:
			var mouse=main.get_global_mouse_position()
			var carts=fields().get("carts",[])
			for i in carts.size():
				var cart=main.by_ref(carts[i])
				if cart!=null and cart.get_global_rect().has_point(mouse): warehouse_drop(box,i);return
			warehouse_drop(box,-1)
	elif event is InputEventMouseMotion and box.drag: box.node.global_position=main.get_global_mouse_position()-box.node.size/2
func warehouse_drop(box: Dictionary,zone: int):
	box.drag=false
	if zone<0: place_box(box);return
	if zone==box.zone:
		correct+=1;bonus+=c.boxBonus;g.sound.emit("job_warehouse_drop")
		remove_box(box,ZoneLabels[zone]+" 구역 정확! +"+Data.won(c.boxBonus))
	else:
		wrong+=1;g.sound.emit("job_wrong");remove_box(box,"앗, 그 상자는 "+ZoneLabels[box.zone]+" 구역이었어요.")
func remove_box(box: Dictionary,message: String):
	boxes.erase(box);box.node.queue_free();hint=message;feedback=1.2

func dispose():
	clear_boxes()
	job=null
