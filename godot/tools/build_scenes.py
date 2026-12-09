"""Convert the checked-in Unity RectTransform hierarchy to editable Godot Controls."""
from pathlib import Path
import json,re,sys,struct
sys.stdout.reconfigure(encoding='utf-8')
ROOT=Path(__file__).resolve().parents[1]
S=json.loads((ROOT/'reference/main_scene.json').read_text(encoding='utf-8'))
M={x['guid']:x for x in json.loads((ROOT/'data/resource_manifest.json').read_text(encoding='utf-8'))}
GO={int(k):v['data'] for k,v in S.items() if v['type']=='GameObject'}
RT={int(k):v['data'] for k,v in S.items() if v['type']=='RectTransform'}
COMPS={}
for gid,g in GO.items():
    COMPS[gid]=[]
    for ref in g.get('m_Component',[]):
        doc=S.get(str(ref['component']['fileID']))
        if doc:
            name=doc.get('script',doc['data'].get('m_EditorClassIdentifier','').split('.')[-1] or doc['type'])
            COMPS[gid].append((name,doc['data']))

def q(x): return json.dumps(x,ensure_ascii=False)
def vec(x,y): return f'Vector2({x}, {y})'
def color(c): return 'Color('+', '.join(str(c.get(k,1)) for k in 'rgba')+')'
def variant(x):
    if x is None:return 'null'
    if x is True:return 'true'
    if x is False:return 'false'
    if isinstance(x,dict):return '{'+', '.join(q(str(k))+': '+variant(v) for k,v in x.items())+'}'
    if isinstance(x,list):return '['+', '.join(variant(v) for v in x)+']'
    return q(x)

ext=[]; subs=[]; nodes=[]; paths={}; ext_ids={}; sub_n=0
atlas_ids={}
def external(p,typ):
    if p not in ext_ids:
        idx=str(len(ext_ids)+1); ext_ids[p]=idx; ext.append(f'[ext_resource type={q(typ)} path={q(p)} id={q(idx)}]')
    return f'ExtResource({q(ext_ids[p])})'
def sub(typ,props):
    global sub_n
    sub_n+=1; idx=f'S{sub_n}'; subs.append(f'[sub_resource type={q(typ)} id={q(idx)}]\n'+'\n'.join(props))
    return f'SubResource({q(idx)})'

bind=external('res://scripts/ui/unity_control.gd','Script')
main=external('res://scripts/main.gd','Script')
font=next((x['path'] for x in M.values() if x['path'].endswith('TTF.ttf')),None)
fonts=[x for x in M.values() if x['path'].endswith('.ttf')]
themeprops=[]
if fonts:
    chosen=next((f for f in fonts if 'Medium' in f['path']),fonts[0])
    themeprops.append('default_font = '+external(chosen['path'],'FontFile'))
themeprops+=['default_font_size = 22']
theme=sub('Theme',themeprops)

def texture(ref):
    info=M.get(ref.get('guid')) if isinstance(ref,dict) else None
    if not info:return None
    full=external(info['path'],'Texture2D')
    key=(info['guid'],str(ref.get('fileID')))
    if key not in atlas_ids:
        sprites=info['meta'].get('TextureImporter',{}).get('spriteSheet',{}).get('sprites',[])
        sprite=next((x for x in sprites if str(x.get('internalID'))==key[1]),None)
        if sprite:
            with (ROOT/info['path'][6:]).open('rb') as f: head=f.read(24)
            if head[:8]==b'\x89PNG\r\n\x1a\n':
                _,height=struct.unpack('>II',head[16:24]); r=sprite['rect']
                atlas_ids[key]=sub('AtlasTexture',['atlas = '+full,f'region = Rect2({r["x"]}, {height-r["y"]-r["height"]}, {r["width"]}, {r["height"]})','filter_clip = true'])
    return atlas_ids.get(key,full)

def walk(rid,parent,source=''):
    r=RT[rid]; gid=r['m_GameObject']['fileID']; go=GO[gid]
    comps=COMPS[gid]; d=dict(comps)
    name=re.sub(r'[./:@%\\]','_',go['m_Name'])
    path=(parent+'/'+name) if parent!='.' else name
    if path in paths.values(): name+='_'+str(gid);path=(parent+'/'+name) if parent!='.' else name
    paths[gid]=path
    for typ,_ in comps:
        if typ in ['TitleScreen','HomeScreen','JobScreen','DeliveryGame','TutorGame','ConstructionGame','OfficeGame','CafeGame','WarehouseGame','DesktopScreen','StockApp','BrowserApp','FinanceApp','SettingsApp','SettlementScreen','StoryScreen','CutscenePlayer','AlbumView','JournalApp','ModalLayer','ToastLayer','DebugPanel','InfoOverlay']: source=typ
    native='Control'
    if 'Text' in d:native='Label'
    elif 'Button' in d:native='Button'
    elif 'InputField' in d:native='LineEdit'
    elif 'Image' in d:
        image=d['Image']; ref=image.get('m_Sprite',{})
        native='TextureRect' if texture(ref) or 'BindImage' in d else 'ColorRect'
        if image.get('m_Type')==1 and texture(ref) and 'BindImage' not in d:
            border=M[ref['guid']]['meta'].get('TextureImporter',{}).get('spriteBorder',{})
            if any(border.values()): native='NinePatchRect'
    elif 'GradientGraphic' in d:native='TextureRect'
    props=[]
    # Canvas children are converted directly under the Godot root.
    mn=r.get('m_AnchorMin',{'x':0,'y':1});mx=r.get('m_AnchorMax',mn);p=r.get('m_AnchoredPosition',{'x':0,'y':0});sz=r.get('m_SizeDelta',{'x':0,'y':0});pv=r.get('m_Pivot',{'x':.5,'y':.5})
    props+=['layout_mode = 0',f'anchor_left = {mn["x"]}',f'anchor_top = {1-mx["y"]}',f'anchor_right = {mx["x"]}',f'anchor_bottom = {1-mn["y"]}',f'offset_left = {p["x"]-sz["x"]*pv["x"]}',f'offset_top = {-p["y"]-sz["y"]*(1-pv["y"])}',f'offset_right = {p["x"]+sz["x"]*(1-pv["x"])}',f'offset_bottom = {-p["y"]+sz["y"]*pv["y"]}']
    barrier=parent=='.' and source=='ModalLayer' or name in ('PauseCover','Overlay_Condition','Overlay_Tutorial','Shop','Care','Schedule') and 'BindShow' in d
    props+=['mouse_filter = '+('0' if 'Button' in d or 'InputField' in d or 'ScrollRect' in d or barrier else '2')]
    if not go.get('m_IsActive',1):props+=['visible = false']
    if 'RectMask2D' in d:props+=['clip_contents = true','mouse_filter = 1']
    if 'Image' in d:
        im=d['Image']; tex=texture(im.get('m_Sprite',{}));c=im.get('m_Color',{})
        if native=='ColorRect':props+=['color = '+color(c)]
        elif native in ['TextureRect','NinePatchRect']:
            if native=='NinePatchRect':
                border=M[im['m_Sprite']['guid']]['meta']['TextureImporter']['spriteBorder']
                multiplier=im.get('m_PixelsPerUnitMultiplier',1)
                for side,k in [('left','x'),('bottom','y'),('right','z'),('top','w')]:
                    props.append(f'patch_margin_{side} = {round(border.get(k,0)/multiplier)}')
                props+=['self_modulate = '+color(c)]
            else:
                props+=['expand_mode = 1','stretch_mode = '+('5' if im.get('m_PreserveAspect') else '0'),'self_modulate = '+color(c)]
            if tex:props+=['texture = '+tex]
        elif native=='Button':
            sty=sub('StyleBoxFlat',['bg_color = '+color(c),'corner_radius_top_left = 8','corner_radius_top_right = 8','corner_radius_bottom_left = 8','corner_radius_bottom_right = 8'])
            props+=['theme_override_styles/normal = '+sty]
            for mode,factor in [('hover',.94),('pressed',.84),('disabled',.65)]:
                cc={k:v*factor if k!='a' else v for k,v in c.items()}
                st=sub('StyleBoxFlat',['bg_color = '+color(cc),'corner_radius_top_left = 8','corner_radius_top_right = 8','corner_radius_bottom_left = 8','corner_radius_bottom_right = 8'])
                props+=['theme_override_styles/'+mode+' = '+st]
            props+=['focus_mode = 0']
    if 'GradientGraphic' in d:
        gr=d['GradientGraphic'];grad=sub('Gradient',['colors = PackedColorArray('+', '.join(str(c.get(k,1)) for c in [gr['top'],gr['bottom']] for k in 'rgba')+')'])
        gt=sub('GradientTexture2D',['gradient = '+grad,'fill_from = Vector2(0, 0)','fill_to = '+('Vector2(1, 0)' if gr.get('horizontal') else 'Vector2(0, 1)'),'width = 256','height = 256'])
        props+=['texture = '+gt,'expand_mode = 1']
    if native=='Label':
        t=d['Text']; fd=t['m_FontData'];fref=M.get(fd['m_Font'].get('guid'));align=fd.get('m_Alignment',0)
        props+=['text = '+q(t.get('m_Text') or ''),'theme_override_font_sizes/font_size = '+str(fd['m_FontSize']),'theme_override_colors/font_color = '+color(t['m_Color']),'horizontal_alignment = '+str(align%3),'vertical_alignment = '+str(align//3),'autowrap_mode = '+('3' if fd.get('m_HorizontalOverflow',0)==0 else '0'),'clip_text = true']
        if fref:props+=['theme_override_fonts/font = '+external(fref['path'],'FontFile')]
        if 'Outline' in d:props+=['theme_override_colors/font_outline_color = '+color(d['Outline']['m_EffectColor']),'theme_override_constants/outline_size = 2']
    if native=='LineEdit':
        props+=['max_length = '+str(d['InputField'].get('m_CharacterLimit',0)),'theme_override_colors/font_color = Color(0.1843, 0.2431, 0.3216, 1)','theme_override_colors/caret_color = Color(0.1843, 0.2431, 0.3216, 1)']
    props+=['script = '+bind,'unity_id = '+str(gid),'source = '+q(source),'unity_components = '+variant({k:{a:b for a,b in v.items() if not a.startswith('m_') or k in ['HorizontalLayoutGroup','VerticalLayoutGroup','GridLayoutGroup','LayoutElement','ContentSizeFitter','ScrollRect','InputField','AspectRatioFitter','Image']} for k,v in comps if k not in ['RectTransform','CanvasRenderer','Text','Button','Canvas','CanvasGroup']})]
    nodes.append(f'[node name={q(name)} type={q(native)} parent={q(parent)}]\n'+'\n'.join(props))
    for child in r.get('m_Children',[]):
        if child['fileID'] in RT:walk(child['fileID'],path,source)

canvas=next(r for r in RT.values() if 'Canvas' in dict(COMPS[r['m_GameObject']['fileID']]))
for child in canvas.get('m_Children',[]):walk(child['fileID'],'.')
nodes.insert(0,'[node name="Main" type="Control"]\nlayout_mode = 3\nanchors_preset = 15\nanchor_right = 1.0\nanchor_bottom = 1.0\ngrow_horizontal = 2\ngrow_vertical = 2\nmouse_filter = 2\ntheme = '+theme+'\nscript = '+main)
nodes.insert(1,'[node name="CanvasBackground" type="ColorRect" parent="."]\nanchors_preset = 15\nanchor_right = 1.0\nanchor_bottom = 1.0\nmouse_filter = 2\ncolor = Color(0.9255, 0.9176, 0.9490, 1)')
(ROOT/'scenes').mkdir(exist_ok=True)
(ROOT/'scenes/main.tscn').write_text('[gd_scene load_steps='+str(len(ext)+len(subs)+1)+' format=3]\n\n'+'\n\n'.join(ext+subs+nodes)+'\n',encoding='utf-8')
(ROOT/'reference/node_paths.json').write_text(json.dumps(paths,ensure_ascii=False,indent=2),encoding='utf-8')
(ROOT/'data/ui_references.json').write_text(json.dumps({k:v['data'].get('m_GameObject',{}).get('fileID',0) for k,v in S.items()}),encoding='utf-8')
print('Converted',len(nodes),'editable nodes;',len(ext),'external resources')
