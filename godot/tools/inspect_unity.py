"""Read-only Unity source inspection. All generated files stay in godot/."""
from pathlib import Path
import sys, json, re
sys.stdout.reconfigure(encoding='utf-8')
sys.path.insert(0, str(Path(__file__).resolve().parent/'vendor'))

ROOT = Path(__file__).resolve().parents[1]
UNITY = ROOT.parent

def main():
    args = sys.argv[1:]
    if args and args[0]=='nodes':
        scene=json.loads((ROOT/'reference/main_scene.json').read_text(encoding='utf-8'))
        paths=json.loads((ROOT/'reference/node_paths.json').read_text(encoding='utf-8'))
        expr=re.compile(args[1])
        for k,v in paths.items():
            if not expr.search(v):continue
            out=[]
            for ref in scene[k]['data'].get('m_Component',[]):
                doc=scene.get(str(ref['component']['fileID']))
                if not doc:continue
                d=doc['data']; name=doc.get('script') or d.get('m_EditorClassIdentifier','').split('.')[-1] or doc['type']
                if name in ['CanvasRenderer','CanvasGroup','Button']:continue
                out.append([name,{a:b for a,b in d.items() if a in ['m_AnchorMin','m_AnchorMax','m_SizeDelta','m_AnchoredPosition','m_Sprite','m_Color','m_AspectRatio','m_AspectMode','m_Type','m_Text','m_Enabled'] or not a.startswith('m_')}])
            print(k,v,scene[k]['data']['m_IsActive'],json.dumps(out,ensure_ascii=False))
        return
    if args and args[0]=='cfg':
        cfg=json.loads((ROOT/'data/game_config.json').read_text(encoding='utf-8'))
        for key in args[1:]:
            v=cfg
            for part in key.split('.'):v=v[int(part)] if isinstance(v,list) else v[part]
            print(key,json.dumps(v,ensure_ascii=False,indent=2))
        return
    if args and args[0] == 'scene_summary':
        scene=json.loads((ROOT/'reference/main_scene.json').read_text(encoding='utf-8'))
        for doc in scene.values():
            if doc.get('script') and not doc['script'].startswith('Bind') and doc['script'] not in ['ThemeColor','UIList','GradientGraphic','HoverReveal','PropFit','CandleChart']:
                print(doc.get('script'), json.dumps(doc['data'],ensure_ascii=False))
        seen=set()
        for doc in scene.values():
            if doc['type']=='MonoBehaviour' and not doc.get('script'):
                d=doc['data']; guid=d.get('m_Script',{}).get('guid','')
                if guid not in seen:
                    seen.add(guid); print('NATIVE',json.dumps(d,ensure_ascii=False))
        return
    if not args or args[0] == 'inventory':
        for base in ['Assets/Scripts', 'data']:
            for f in sorted((UNITY/base).rglob('*')):
                if f.suffix in ['.cs', '.json']:
                    print(str(f.relative_to(UNITY)), len(f.read_text(encoding='utf-8-sig').splitlines()))
        try:
            import yaml
            print('PYYAML', yaml.__version__)
        except ImportError:
            print('PYYAML unavailable')
    else:
        for arg in args:
            bits = arg.split(':')
            f = (UNITY/bits[0]).resolve()
            if not f.is_relative_to(UNITY):
                raise ValueError('outside source root')
            lines = f.read_text(encoding='utf-8-sig').splitlines()
            start = int(bits[1])-1 if len(bits)>1 else 0
            end = int(bits[2]) if len(bits)>2 else len(lines)
            print('\nFILE', bits[0])
            print('\n'.join(f'{i+1}: {lines[i]}' for i in range(start,min(end,len(lines)))))

if __name__ == '__main__':
    main()
