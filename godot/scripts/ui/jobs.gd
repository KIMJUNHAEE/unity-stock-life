extends RefCounted
const Data=preload("res://scripts/core/data.gd")
const Shift=preload("res://scripts/ui/other_shifts.gd")
var main
var g
var kind="store"
var phase="intro"
var duration=75.0
var time_left=0.0
var start_ms=0
var served=0
var mistakes=0
var pay_wrong=0
var change_wrong=0
var customer={}
var next_delay=0.0
var flash=""
var flash_timer=0.0
var input_lock=0.0
var quitting=false
var result_pay=0
var result_base=0
var result_bonus=0
var result_garnish=0
var rng=RandomNumberGenerator.new()
var shift
const SOURCES={"store":"JobScreen","office":"OfficeGame","tutor":"TutorGame","cafe":"CafeGame","delivery":"DeliveryGame","warehouse":"WarehouseGame","construction":"ConstructionGame"}

func _init(root):
	main=root
	g=root.g
	rng.randomize()
	shift=Shift.new(self)
func source_name() -> String: return SOURCES[kind]
func cfg() -> Dictionary: return g.job_config(kind)
func begin(job_kind: String):
	kind=job_kind
	phase="intro"
	served=0
	mistakes=0
	pay_wrong=0
	change_wrong=0
	customer={}
	flash=""
	flash_timer=0
	quitting=false
	if kind!="store": shift.reset()
	main.go(source_name())
func pick(list: Array,fallback: String) -> String: return str(list[rng.randi_range(0,list.size()-1)]) if not list.is_empty() else fallback
func update(dt: float):
	if main.screen!=source_name() or phase!="playing" or not main.modal.is_empty(): return
	if kind!="store":
		shift.tick(dt)
		return
	time_left-=dt
	flash_timer=maxf(0,flash_timer-dt)
	input_lock=maxf(0,input_lock-dt)
	if time_left<=0:
		finish()
		return
	if customer.is_empty():
		next_delay-=dt
		if next_delay<=0: new_customer()
		return
	if customer.step=="leaving":
		customer.leave-=dt
		if customer.leave<=0:
			customer={}
			next_delay=cfg().nextCustomerDelay
		return
	customer.patience-=dt
	if customer.patience<=0:
		mistakes+=1
		g.sound.emit("job_wrong")
		show_flash(pick(cfg().lines.customerLeft,"손님이 기다리다 돌아갔어요…"))
		customer.step="leaving"
		customer.leave=0.8
func new_customer():
	var c=cfg()
	var n=rng.randi_range(c.itemsPerCustomer.x,c.itemsPerCustomer.y)
	customer={"items":[],"scanned":[],"total":0,"paid":0,"changes":[],"who":{},"payment":{},"step":"scanning","leave":0.0}
	for i in n:
		if c.items.is_empty(): break
		var id=rng.randi_range(0,c.items.size()-1)
		customer.items.append(id)
		customer.scanned.append(false)
		customer.total+=c.items[id].price
	if not c.customers.is_empty(): customer.who=c.customers[rng.randi_range(0,c.customers.size()-1)]
	if not c.payments.is_empty(): customer.payment=c.payments[rng.randi_range(0,c.payments.size()-1)]
	customer.payment_line=pick(customer.payment.get("lines",[]),"카드로 할게요.")
	customer.greeting=pick(c.lines.greetings,"이거 계산해 주세요.")
	customer.patience_max=rng.randf_range(c.customerPatienceSeconds.x,c.customerPatienceSeconds.y)
	customer.patience=customer.patience_max
	if customer.items.is_empty(): customer.step="paying"
func counter(scanned: bool=false) -> Array:
	var result=[]
	if not customer.is_empty():
		for i in customer.items.size():
			if customer.scanned[i]==scanned: result.append(i)
	return result
func store_item(index: int,scanned: bool=false) -> Dictionary:
	var list=counter(scanned)
	if index<0 or index>=list.size(): return {}
	return cfg().items[int(customer.items[list[index]])]
func show_flash(message: String):
	flash=message
	flash_timer=1.6
func wrong(message: String):
	mistakes+=1
	g.sound.emit("job_wrong")
	show_flash(message)
	input_lock=maxf(0.1,g.C.job.wrongInputLockSeconds)
func do_payment(index: int):
	if customer.is_empty() or customer.step!="paying" or input_lock>0 or index<0 or index>=cfg().payments.size(): return
	var p=cfg().payments[index]
	if p.id!=customer.payment.id:
		pay_wrong+=1
		wrong(pick(cfg().lines.wrongPayment,"앗, 결제 방법이 달라요."))
		return
	if p.id=="cash":
		var bills=Data.numbers(cfg().cashBills)
		bills.sort()
		var paid=0
		for bill in bills:
			if bill>=customer.total and rng.randi_range(0,2)!=0:
				paid=bill
				break
		if paid==0: paid=int((customer.total+9999)/10000)*10000
		customer.paid=paid
		var change=paid-customer.total
		var choices=[change]
		var deltas=[100,500,1000,200,300]
		while choices.size()<3:
			var d=deltas[rng.randi_range(0,4)]*(1 if rng.randi_range(0,1)==0 else -1)
			if change+d>=0 and not choices.has(change+d): choices.append(change+d)
		for i in range(choices.size()-1,0,-1):
			var j=rng.randi_range(0,i)
			var tmp=choices[i]
			choices[i]=choices[j]
			choices[j]=tmp
		customer.changes=choices
		customer.step="change"
		return
	served_customer()
func served_customer():
	served+=1
	g.sound.emit("ui_success")
	customer.step="leaving"
	customer.leave=0.7
	show_flash(pick(cfg().lines.thanks,"감사합니다!"))
func finish():
	if phase!="playing": return
	phase="result"
	var c=cfg()
	result_base=int(c.basePay)
	var bonus=served*c.get("bonusPerCustomer",0)-mistakes*c.get("mistakePenalty",0)
	if mistakes==0 and served>=c.get("perfectMinCustomers",0): bonus+=c.get("perfectBonus",0)
	result_bonus=maxi(0,mini(int(c.bonusCap),int(bonus)))
	result_pay=result_base+result_bonus
	var mistake="payment" if pay_wrong>0 else ("change" if change_wrong>0 else null)
	result_garnish=g.complete_job(result_pay,kind,true,result_bonus,mistake,(Time.get_ticks_msec()-start_ms)/1000.0)
	g.reaction.emit("job_end")
func quit_job():
	phase="result"
	quitting=true
	result_base=0
	result_bonus=0
	result_pay=0
	result_garnish=g.complete_job(0,kind,false,0,null,(Time.get_ticks_msec()-start_ms)/1000.0)
func act(action: String,index: int,_list: String):
	if kind!="store" and action not in ["start","back","done","quit"]:
		shift.act(action,index)
		return
	match action:
		"start":
			if phase!="intro" or g.S.Phase!="morning" or g.S.Today.JobDone: return
			quitting=false
			input_lock=0
			phase="playing"
			duration=cfg().durationSeconds
			time_left=duration
			next_delay=0.5
			start_ms=Time.get_ticks_msec()
			if kind=="store": g.reaction.emit("job_start")
			else: shift.reset()
		"back": main.go("HomeScreen")
		"done": main.ui.after_job()
		"quit":
			if phase=="playing": main.confirm("근무 그만두기","지금 그만두면 오늘 알바 수입은 0원이고, 오늘 근무 기회도 끝나요. 그만둘까요?","그만두기",quit_job if kind=="store" else func(): shift.finish(false))
		"scan":
			if phase!="playing" or time_left<=0 or customer.is_empty() or customer.step!="scanning": return
			var list=counter()
			if index>=0 and index<list.size():
				customer.scanned[list[index]]=true
				g.sound.emit("job_store_scan")
				if not customer.scanned.has(false): customer.step="paying"
		"pay": do_payment(index)
		"chg":
			if customer.is_empty() or customer.step!="change" or input_lock>0 or index<0 or index>=customer.changes.size(): return
			if customer.changes[index]!=customer.paid-customer.total:
				change_wrong+=1
				wrong(pick(cfg().lines.wrongChange,"거스름돈이 맞지 않아요."))
			else: served_customer()
func flag(key: String,_index: int,_list: String) -> bool:
	match key:
		"intro","playing","result": return phase==key
		"has_customer": return phase=="playing" and not customer.is_empty()
		"speaking": return phase=="playing" and not customer.is_empty() and customer.step!="leaving"
		"scanning","paying","change": return phase=="playing" and not customer.is_empty() and customer.step==key
		"flash": return flash_timer>0 and not flash.is_empty()
		"overdue": return g.S.get("Loan")!=null and g.S.Loan.Overdue
		"r_has_garnish": return result_garnish>0
		"r_quit": return quitting
		"locked": return phase=="playing" and input_lock>0
	if kind!="store": return shift.flag(key)
	return false
func text(key: String,index: int,_list: String):
	if kind!="store": return shift.text(key,index)
	var c=cfg()
	match key:
		"howto": return c.howto
		"intro_info1": return "근무 시간 %d초 · 기본급 %s"%[c.durationSeconds,Data.won(c.basePay)]
		"intro_info2": return "손님당 +%s · 실수당 −%s · 실수 없이 끝내면 +%s (보너스 최대 %s)"%[Data.won(c.get("bonusPerCustomer",0)),Data.won(c.get("mistakePenalty",0)),Data.won(c.get("perfectBonus",0)),Data.won(c.bonusCap)]
		"pay_hint": return "손님 말: “"+str(customer.payment_line)+"”" if not customer.is_empty() else ""
		"r_note": return "근무를 중간에 그만둬서 오늘 알바 수입은 없어요." if quitting else "이제 저녁입니다. 컴퓨터에서 거래를 시작할 수 있어요."
		"overdue_note": return "대출 연체 중: 수입의 %d%%가 상환에 쓰입니다."%(g.C.balance.loan.overdueJobIncomeRatio*100)
		"time": return "남은 시간 %d초"%ceil(maxf(0,time_left))
		"stats": return "응대 %d명 · 실수 %d회"%[served,mistakes]
		"speech":
			if customer.is_empty(): return ""
			return customer.greeting if customer.step=="scanning" else (customer.payment_line if customer.step=="paying" else "여기요. ("+Data.won(customer.paid)+" 냄)")
		"flash_text": return flash
		"customer_name": return customer.get("who",{}).get("name","손님")
		"pos_total":
			var total=0
			for i in counter(true): total+=c.items[int(customer.items[i])].price
			return Data.won(total)
		"change_prompt": return "받은 돈 "+Data.won(customer.paid)+" · 거스름돈은?" if not customer.is_empty() else ""
		"c_name","c_barcode","p_name","p_price":
			var item=store_item(index,key.begins_with("p_"))
			if item.is_empty(): return ""
			if key=="c_barcode": return "|||| "+str(item.barcode)
			if key=="p_price": return Data.won(item.price)
			return item.name
		"pay_label": return c.payments[index].label if index>=0 and index<c.payments.size() else ""
		"chg_label": return Data.won(customer.changes[index]) if not customer.is_empty() and index>=0 and index<customer.changes.size() else ""
		"r_served": return "%d명"%served
		"r_mistakes": return "%d회"%mistakes
		"r_base": return Data.won(result_base)
		"r_bonus": return Data.won(result_bonus)
		"r_garnish": return "−"+Data.won(result_garnish)
		"r_total": return Data.won(result_pay-result_garnish)
	return null
func value(key: String,_index: int,_list: String) -> float:
	if kind!="store": return shift.value(key)
	if key=="time_frac": return time_left/duration if duration>0 else 0.0
	if key=="patience": return customer.patience/customer.patience_max if not customer.is_empty() and customer.patience_max>0 else 0.0
	return 0.0
func color(key: String,index: int,list: String):
	if kind!="store": return shift.color(key,index)
	if key=="patience_color": return "mint" if value("patience",index,list)>0.35 else "warning"
	if key=="time_color": return "accent" if value("time_frac",index,list)>0.2 else "warning"
	if key=="c_color":
		var item=store_item(index)
		return Data.rgba(item.color) if not item.is_empty() else null
	return null
func sprite(key: String,index: int,_list: String):
	if kind!="store": return shift.sprite(key)
	if key=="customer": return g.data.texture(customer.get("who",{}).get("image"))
	if key=="c_image": return g.data.texture(store_item(index).get("image"))
	return null
func list_count(key: String) -> int:
	if kind!="store": return shift.list_count(key)
	match key:
		"counter": return counter().size() if flag("scanning",-1,"") else 0
		"pos": return counter(true).size()
		"payments": return cfg().payments.size() if flag("paying",-1,"") else 0
		"changes": return customer.changes.size() if flag("change",-1,"") else 0
	return 0
