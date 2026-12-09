extends RefCounted
# System.Random legacy subtractive generator used by Unity's weekly schedule.
const MBIG = 2147483647
var values = []
var next_index = 0
var next_p = 21
static func int32(value: int) -> int:
	return ((value + 2147483648) & 0xffffffff) - 2147483648

func _init(seed: int):
	values.resize(56)
	values.fill(0)
	var subtraction=2147483647 if seed==-2147483648 else absi(seed)
	var mj=161803398-subtraction
	values[55]=mj
	var mk=1
	for i in range(1,55):
		var ii=(21*i)%55
		values[ii]=mk
		mk=int32(mj-mk)
		if mk<0: mk+=MBIG
		mj=values[ii]
	for k in range(1,5):
		for i in range(1,56):
			values[i]=int32(values[i]-values[1+(i+30)%55])
			if values[i]<0: values[i]+=MBIG
func sample() -> float:
	next_index+=1
	if next_index>=56: next_index=1
	next_p+=1
	if next_p>=56: next_p=1
	var v=int32(values[next_index]-values[next_p])
	if v==MBIG: v-=1
	if v<0: v+=MBIG
	values[next_index]=v
	return float(v)/MBIG
func next(max_value: int) -> int: return int(sample()*max_value)
