"""Reproducible Unity reference extraction. Never writes outside this Godot root."""
from pathlib import Path
import sys, re, json, hashlib, shutil, struct, collections
sys.stdout.reconfigure(encoding='utf-8')
sys.path.insert(0, str(Path(__file__).resolve().parent/'vendor'))
import yaml
class UnityLoader(yaml.CSafeLoader):
    pass
UnityLoader.yaml_implicit_resolvers = {k:[v for v in values if v[0]!='tag:yaml.org,2002:bool'] for k,values in yaml.CSafeLoader.yaml_implicit_resolvers.items()}
# Unity writes packed primitive arrays as unquoted hex; never interpret a
# leading-zero payload as a YAML 1.1 octal integer.
for key, values in UnityLoader.yaml_implicit_resolvers.items():
    UnityLoader.yaml_implicit_resolvers[key]=[(tag,re.compile(r'^[-+]?(?:0|[1-9][0-9_]*)$') if tag=='tag:yaml.org,2002:int' else pat) for tag,pat in values]

ROOT = Path(__file__).resolve().parents[1]
UNITY = ROOT.parent

def read(p): return p.read_text(encoding='utf-8-sig')
def digest(p): return hashlib.sha256(p.read_bytes()).hexdigest()
def write_json(p, data):
    p.parent.mkdir(parents=True, exist_ok=True)
    def safe(value):
        if isinstance(value, dict): return {key:safe(v) for key,v in value.items()}
        if isinstance(value, list): return [safe(v) for v in value]
        if isinstance(value, int) and abs(value)>9007199254740991: return str(value)
        return value
    p.write_text(json.dumps(safe(data), ensure_ascii=False, indent=2), encoding='utf-8')

def documents(p):
    text = read(p)
    chunks = re.split(r'^--- !u!(\d+) &(-?\d+).*\n', text, flags=re.M)
    out = {}
    for i in range(1,len(chunks),3):
        doc = yaml.load(chunks[i+2], Loader=UnityLoader)
        if doc:
            typ, data = next(iter(doc.items()))
            out[int(chunks[i+1])] = dict(type=typ, class_id=int(chunks[i]), data=data)
    return out

def main():
    registry = {}
    for meta in (UNITY/'Assets').rglob('*.meta'):
        match = re.search(r'^guid: (\w+)', read(meta), re.M)
        if match:
            registry[match[1]] = meta.with_suffix('')
    scene = documents(UNITY/'Assets/Scenes/Main.unity')
    config = documents(UNITY/'Assets/Resources/GameConfig.asset')[11400000]['data']
    def packed(parent, key, format):
        raw=parent[key]
        if isinstance(raw,str):
            parent[key]=[v[0] for v in struct.iter_unpack(format,bytes.fromhex(raw))]
    for x,k in [(config['balance']['debt'],'repayOptions'),(config['balance']['loan'],'repayOptions'),(config['balance']['loan'],'amountOptions'),(config['job'],'cashBills')]: packed(x,k,'<q')
    packed(config['job']['construction'],'wobbleCount','<i')
    font = documents(UNITY/'Assets/Resources/FontLibrary.asset')[11400000]['data']
    scripts = {g:p.stem for g,p in registry.items() if p.suffix=='.cs'}
    for doc in scene.values():
        d = doc['data']
        if d.get('m_Script',{}).get('guid') in scripts:
            doc['script'] = scripts[d['m_Script']['guid']]
    write_json(ROOT/'reference/main_scene.json', scene)
    write_json(ROOT/'data/game_config.json', config)
    write_json(ROOT/'reference/font_library.json', font)
    write_json(ROOT/'reference/guid_map.json', {g:str(p.relative_to(UNITY)).replace('\\','/') for g,p in registry.items()})
    refs = set(re.findall(r'guid: ([a-f0-9]{32})', read(UNITY/'Assets/Scenes/Main.unity')+read(UNITY/'Assets/Resources/GameConfig.asset')+read(UNITY/'Assets/Resources/FontLibrary.asset')))
    manifest = []
    sprites = {}
    for guid in sorted(refs):
        src = registry.get(guid)
        if not src or not src.is_file() or src.suffix.lower() not in ['.png','.jpg','.jpeg','.ttf','.otf','.ogg','.wav','.mp3']:
            continue
        dest = ROOT/'assets'/src.relative_to(UNITY/'Assets')
        dest.parent.mkdir(parents=True,exist_ok=True)
        shutil.copy2(src,dest)
        meta = yaml.load(read(src.with_suffix(src.suffix+'.meta')),Loader=UnityLoader)
        info = dict(guid=guid,source=str(src.relative_to(UNITY)).replace('\\','/'),path='res://'+str(dest.relative_to(ROOT)).replace('\\','/'),sha256=digest(src),bytes=src.stat().st_size,meta=meta)
        manifest.append(info)
        sprites[guid]=info
    for src in (UNITY/'data').glob('*.json'):
        shutil.copy2(src,ROOT/'data'/src.name)
    for source, target in [('ThirdParty/Fonts/Gyeonggi','ThirdParty/Fonts/Gyeonggi'),('THIRD_PARTY_NOTICES.txt','THIRD_PARTY_NOTICES.txt'),('docs/리소스 관리대장.md','docs/원본 리소스 관리대장.md')]:
        src=UNITY/source; dst=ROOT/target
        if src.is_dir(): shutil.copytree(src,dst,dirs_exist_ok=True)
        elif src.is_file():
            dst.parent.mkdir(parents=True,exist_ok=True); shutil.copy2(src,dst)
    write_json(ROOT/'data/resource_manifest.json',manifest)
    sources=collections.Counter(d.get('script',d['type']) for d in scene.values())
    bindings=collections.defaultdict(lambda:collections.defaultdict(set))
    def source_of(doc):
        go=doc['data'].get('m_GameObject',{}).get('fileID',0)
        while go in scene:
            for c in scene[go]['data'].get('m_Component',[]):
                comp=scene.get(c['component']['fileID'],{})
                if comp.get('script') in ['TitleScreen','HomeScreen','JobScreen','DeliveryGame','TutorGame','ConstructionGame','OfficeGame','CafeGame','WarehouseGame','DesktopScreen','StockApp','BrowserApp','FinanceApp','SettingsApp','SettlementScreen','StoryScreen','CutscenePlayer','AlbumView','JournalApp','ModalLayer','ToastLayer','DebugPanel','InfoOverlay']:
                    return comp['script']
            rt=next((scene[c['component']['fileID']] for c in scene[go]['data'].get('m_Component',[]) if scene.get(c['component']['fileID'],{}).get('type')=='RectTransform'),None)
            father=rt['data'].get('m_Father',{}).get('fileID',0) if rt else 0
            go=scene.get(father,{}).get('data',{}).get('m_GameObject',{}).get('fileID',0)
        return 'unknown'
    for doc in scene.values():
        if doc.get('script','').startswith('Bind') or doc.get('script')=='UIList':
            for key in ['key','action','enableKey','spriteKey','colorKey']:
                val=doc['data'].get(key)
                if val: bindings[source_of(doc)][key].add(str(val))
    write_json(ROOT/'reference/bindings.json',{k:{a:sorted(v) for a,v in vs.items()} for k,vs in bindings.items()})
    write_json(ROOT/'reference/source_hashes.json',{str(p.relative_to(UNITY)).replace('\\','/'):digest(p) for base in ['Assets/Scripts','Assets/Scenes','Assets/Resources','data'] for p in (UNITY/base).rglob('*') if p.is_file() and p.suffix in ['.cs','.unity','.asset','.json']})
    print(json.dumps({'components':sources,'resources':len(manifest),'resource_bytes':sum(m['bytes'] for m in manifest),'bindings':{k:{a:sorted(v) for a,v in vs.items()} for k,vs in bindings.items()}},ensure_ascii=False,indent=2))

if __name__=='__main__': main()
