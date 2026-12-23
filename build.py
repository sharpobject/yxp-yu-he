"""Build the SDK mod using a private game reference directory. No Steam writes."""
import argparse, hashlib, json, os, subprocess, zipfile
from pathlib import Path

root = Path(__file__).resolve().parent
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--sdk', type=Path, required=True, help='Airexplosion/yixianpai-mod-sdk checkout')
parser.add_argument('--refs', type=Path, required=True, help='Directory containing the original DarkSun.HotUpdate.dll and game references')
parser.add_argument('--prepare', action='store_true')
parser.add_argument('--pack', action='store_true')
args = parser.parse_args()
sdk, refs = args.sdk.resolve(), args.refs.resolve()
managed = refs / 'managed' if (refs / 'managed').is_dir() else refs
os.environ.setdefault('DOTNET_ROLL_FORWARD','Major')

def run(*cmd):
    subprocess.run([str(x) for x in cmd], cwd=root, check=True)

build = root / '.build'
build.mkdir(exist_ok=True)
tool = root / 'tools/References/bin/Release/net9.0/References.dll'
patch = sdk / 'tools/yx-patch.dll'
original = refs / 'DarkSun.HotUpdate.dll'
if not original.is_file() or not patch.is_file(): raise SystemExit('Missing game or SDK inputs')
props = ['-c', 'Release', '--nologo', '-p:UseSharedCompilation=false', '-v:q', '-p:SdkRoot='+str(sdk)]
run('dotnet','build','tools/References/References.csproj',*props)
run('dotnet',tool,'reference',original,build / original.name,refs,managed)
if args.prepare: raise SystemExit(0)
run('dotnet','build','tools/DrawTabs/DrawTabs.csproj',*props)
run('dotnet',root/'tools/DrawTabs/bin/Release/net9.0/DrawTabs.dll')
run('dotnet','build','YuHe.csproj',*props,'-p:Managed='+str(managed))
manifest = json.loads((root/'manifest.json').read_text(encoding='utf8'))
dll = root/manifest['entry']
run('dotnet',tool,'audit',dll,build/'hooks.txt',refs,managed,sdk/'sdk/net40')
run('dotnet',patch,'check',dll,'--manifest',root/'manifest.json')
if args.pack:
    run('dotnet',patch,'pack',root,'--out',root/'dist')
    path = root/'dist'/(manifest['id']+'-'+manifest['version']+'.zip')
    with zipfile.ZipFile(path) as z:
        prefix = manifest['id']+'/'
        if sorted(z.namelist()) != [prefix+'manifest.json',prefix+manifest['entry']]: raise SystemExit('Unexpected ZIP contents')
        for name in z.namelist():
            if z.read(name) != (root/name[len(prefix):]).read_bytes(): raise SystemExit('Package mismatch '+name)
    print(path.name,hashlib.sha256(path.read_bytes()).hexdigest())
