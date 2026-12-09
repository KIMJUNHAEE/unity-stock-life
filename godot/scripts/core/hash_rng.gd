extends RefCounted
# SplitMix64 and FNV-1a match Assets/Scripts/Core/HashRng.cs bit for bit.
const GOLDEN = -7046029254386353131
const MUL1 = -4658895280553007687
const MUL2 = -7723592293110705685
const SALT = 7146057691288625177
const NORMAL_SALT = -3335678366873096957
var Seed: int
var Counter: int

func _init(seed_value: int = 0, counter: int = 0):
	Seed = seed_value
	Counter = counter

static func urshift(x: int, n: int) -> int:
	return (x >> n) & ((1 << (64 - n)) - 1)

static func mix(x: int) -> int:
	x += GOLDEN
	x = (x ^ urshift(x, 30)) * MUL1
	x = (x ^ urshift(x, 27)) * MUL2
	return x ^ urshift(x, 31)

static func h(a: int, b: int, c = null, d = null) -> int:
	var value = mix(a ^ mix(b + SALT))
	if c != null: value = h(value, int(c))
	if d != null: value = h(value, int(d))
	return value

static func str_hash(s: String) -> int:
	var value: int = -3750763034362895579
	var bytes = s.to_utf16_buffer()
	for i in range(0, bytes.size(), 2):
		value = (value ^ bytes.decode_u16(i)) * 1099511628211
	return mix(value)

static func u01(value: int) -> float:
	return float(urshift(value, 11)) / 9007199254740992.0

static func normal_hash(value: int) -> float:
	return sqrt(-2.0 * log(maxf(1e-12, u01(value)))) * cos(TAU * u01(mix(value ^ NORMAL_SALT)))

func next() -> float:
	var value = u01(h(Seed, Counter))
	Counter += 1
	return value

func range_float(a: float, b: float) -> float:
	return a + (b-a) * next()

func range_int(a: int, b: int) -> int:
	if b <= a: return a
	return mini(b, a + int(floor(next() * (b-a+1))))

func normal() -> float:
	var value = normal_hash(h(Seed, Counter))
	Counter += 1
	return value

func pick(list: Array):
	return list[range_int(0, list.size()-1)] if not list.is_empty() else null

func weighted(weights: Array) -> int:
	var total = 0.0
	for w in weights: total += maxf(0,w)
	if total <= 0: return -1
	var v = next() * total
	for i in weights.size():
		if weights[i] <= 0: continue
		v -= weights[i]
		if v <= 0: return i
	for i in range(weights.size()-1,-1,-1):
		if weights[i] > 0: return i
	return -1
