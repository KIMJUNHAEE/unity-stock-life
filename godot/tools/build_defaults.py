from pathlib import Path
import re,json,sys
sys.stdout.reconfigure(encoding='utf-8')
R=Path(__file__).resolve().parents[1]
text=(R.parent/'Assets/Scripts/Sim/GameState.cs').read_text(encoding='utf-8-sig')
text=re.sub(r'//[^\n]*|/\*.*?\*/','',text,flags=re.S)
out={}
for m in re.finditer(r'public class (\w+)[^{]*\{',text):
    name=m[1];start=m.end();depth=1;end=start
    while depth:
        if text[end]=='{':depth+=1
        if text[end]=='}':depth-=1
        end+=1
    body=text[start:end-1];fields={}
    for match in re.finditer(r'public\s+(\w+(?:<[^;=]+?>)?)\s+([\w, ]+?)(?:\s*=\s*([^;]+))?;',body):
        typ,names,init=match.groups()
        if '(' in names:continue
        for field in names.split(','):
            field=field.strip()
            if not re.fullmatch(r'\w+',field):continue
            v=None
            if init:
                if init.startswith('new List'):v=[]
                elif init.startswith('new Dictionary'):v={}
                elif init.startswith('new DayRecord'):v={'$type':'DayRecord'}
                elif init in ['true','false']:v=init=='true'
                elif init.startswith('"'):v=json.loads(init)
                else:
                    try:v=float(init.rstrip('f'))
                    except ValueError:pass
            elif typ in ['int','long','ulong','float','double']:v=0
            elif typ=='bool':v=False
            fields[field]=v
    out[name]=fields
(R/'data/state_defaults.json').write_text(json.dumps(out,ensure_ascii=False,indent=2),encoding='utf-8')
print({k:len(v) for k,v in out.items()})
