"""Run Godot validation subprocesses and the C# reference oracle inside godot/."""
from pathlib import Path
import hashlib,subprocess,sys,json,os
sys.stdout.reconfigure(encoding='utf-8')
ROOT=Path(__file__).resolve().parents[1]

def editor_exe():
    config=ROOT/'tools/local_environment.json'
    if config.exists():
        p=json.loads(config.read_text(encoding='utf-8')).get('godot')
        if p and Path(p).exists():return p
    cmd='Get-CimInstance Win32_Process | Where-Object { $_.Name -like "*godot*.exe" } | Select-Object ProcessId,ExecutablePath | ConvertTo-Json -Compress'
    result=subprocess.run(['powershell','-NoProfile','-Command',cmd],capture_output=True,encoding='utf-8',errors='replace')
    objects=json.loads(result.stdout or '[]')
    if isinstance(objects,dict):objects=[objects]
    for obj in objects:
        if obj.get('ExecutablePath'):
            p=obj['ExecutablePath'];config.write_text(json.dumps({'godot':p}),encoding='utf-8');return p
    raise RuntimeError('Godot executable not found')

def main():
    args=sys.argv[1:]
    if args and args[0]=='assets':
        verify_assets()
        return
    if args and args[0]=='compare':
        subprocess.run([sys.executable,str(ROOT/'tests/compare_reference.py')],cwd=ROOT,check=True)
        return
    if args and args[0]=='env':
        print('godot',editor_exe())
        print(subprocess.run(['dotnet','--list-sdks'],capture_output=True,text=True).stdout)
        return
    if args and args[0]=='oracle':
        env=dict(os.environ,DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_CLI_HOME=str(ROOT/'tools/.dotnet'))
        result=subprocess.run(['dotnet','run','--project','tests/unity_reference/UnityReference.csproj','--',str(ROOT)],cwd=ROOT,env=env,capture_output=True,encoding='utf-8',errors='replace',timeout=180)
        print(result.stdout+result.stderr)
        sys.exit(result.returncode)
    script=args[0] if args else 'tests/run_port_tests.gd'
    cmd=[editor_exe(),'--headless','--path',str(ROOT),'--quit-after','3600','--script','res://'+script]
    result=subprocess.run(cmd,cwd=ROOT,capture_output=True,encoding='utf-8',errors='replace',timeout=180)
    log=result.stdout+result.stderr
    (ROOT/'tests/results').mkdir(parents=True,exist_ok=True)
    (ROOT/'tests/results'/f'{Path(script).stem}.log').write_text(log,encoding='utf-8')
    print(log if len(log)<=20000 else log[:8000]+'\n[...]\n'+log[-12000:])
    sys.exit(result.returncode or int('SCRIPT ERROR:' in log or '\nERROR:' in log))

def verify_assets():
    unity=ROOT.parent
    manifest=json.loads((ROOT/'data/resource_manifest.json').read_text(encoding='utf-8'))
    original=json.loads((ROOT/'reference/source_hashes.json').read_text(encoding='utf-8'))
    def digest(path):
        return hashlib.sha256(path.read_bytes()).hexdigest() if path.is_file() else None
    errors=[]
    for asset in manifest:
        src=unity/asset['source']
        dst=ROOT/asset['path'].removeprefix('res://')
        if digest(src)!=asset['sha256'] or digest(dst)!=asset['sha256']:
            errors.append(asset['source'])
    for name,expected in original.items():
        if digest(unity/name)!=expected:
            errors.append(name)
    copied_content=list((unity/'data').glob('*.json'))
    notices=[(unity/'THIRD_PARTY_NOTICES.txt', ROOT/'THIRD_PARTY_NOTICES.txt')]
    notices.extend((path, ROOT/path.relative_to(unity)) for path in (unity/'ThirdParty/Fonts/Gyeonggi').rglob('*') if path.is_file())
    for src,dst in [*((path,ROOT/'data'/path.name) for path in copied_content),*notices]:
        if digest(src)!=digest(dst):
            errors.append(str(dst.relative_to(ROOT)))
    report={'assets':len(manifest),'asset_bytes':sum(asset['bytes'] for asset in manifest),'content_files':len(copied_content),'license_files':len(notices),'source_files':len(original),'config_sha256':original['Assets/Resources/GameConfig.asset'],'differences':errors}
    output=ROOT/'tests/results/asset_verification.json'
    output.parent.mkdir(parents=True,exist_ok=True)
    output.write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(report,ensure_ascii=False))
    sys.exit(int(bool(errors)))

if __name__=='__main__':main()
