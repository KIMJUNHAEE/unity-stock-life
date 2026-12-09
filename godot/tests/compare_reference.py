"""Compare the snapshots from original Unity rules and native GDScript."""
import json
import math
import sys
from pathlib import Path

ROOT=Path(__file__).resolve().parent/'results'
FIELDS=['Seed','Day','Phase','Cash','StartingDebt','Condition','Happiness','CurrentTick','SubIndex','SessionStarts','Trades','Holdings','JobSchedule','Events','Feed','Pending','EventRngCounter','ContentRngCounter','CumulativeRealized','UnlockedThemes','StoryUnlocked']

def diff(a,b,path=''):
    if isinstance(a,dict) and isinstance(b,dict):
        for k in a.keys() | b.keys():
            yield from diff(a.get(k),b.get(k),f'{path}.{k}')
    elif isinstance(a,list) and isinstance(b,list):
        if len(a)!=len(b): yield f'{path}.length',len(a),len(b)
        for i,(left,right) in enumerate(zip(a,b)):yield from diff(left,right,f'{path}[{i}]')
    elif isinstance(a,float) and isinstance(b,(float,int)) and math.isclose(a,b,rel_tol=1e-12,abs_tol=1e-11):
        return
    elif a!=b:yield path,a,b

def candles(rows):
    return [list(r[k] for k in ('Tick','O','H','L','C','V')) if isinstance(r,dict) else r for r in rows]

def selected(state):
    res={k:state.get(k) for k in FIELDS}
    res['Stocks']={k:{'Price':v['Price'],'Candles':candles(v['Candles'])} for k,v in state['Stocks'].items()}
    res['Today']={k:state['Today'][k] for k in ('JobPay','JobEndCondition','MealKind','TradingStarted','TicksWatched','Realized','FeesPaid')}
    return res

def main():
    results={}
    for name in ['start','midday','week2']:
        a=json.loads((ROOT/'unity_reference'/f'{name}.json').read_text(encoding='utf-8-sig'))
        b=json.loads((ROOT/'godot_reference'/f'{name}.json').read_text(encoding='utf-8-sig'))
        changes=list(diff(selected(a),selected(b)))
        results[name]={'differences':len(changes),'sample':changes[:12],'candles':sum(len(v['Candles']) for v in a['Stocks'].values()),'publications':len(a['Feed']),'events':len(a['Events'])}
    (ROOT/'unity_comparison.json').write_text(json.dumps(results,ensure_ascii=False,indent=2),encoding='utf-8')
    sys.stdout.reconfigure(encoding='utf-8')
    print(json.dumps(results,ensure_ascii=False,indent=2))
    return 1 if any(r['differences'] for r in results.values()) else 0

if __name__=='__main__':sys.exit(main())
