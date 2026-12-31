"""Test the compiled plugin in the SDK and retail ILRuntime, offline."""
import argparse
import hashlib
import json
import os
import subprocess
import tempfile
from pathlib import Path
from shutil import copyfile

here = Path(__file__).resolve().parent
root = here.parents[1]
parser = argparse.ArgumentParser(description=__doc__)
host = parser.add_mutually_exclusive_group(required=True)
host.add_argument("--sdk", type=Path, help="Airexplosion/yixianpai-mod-sdk checkout")
host.add_argument("--runtime", type=Path, help="Manager resources/runtime directory")
parser.add_argument("--refs", type=Path, required=True, help="Private retail 27809384 game references")
args = parser.parse_args()
sdk = args.runtime.resolve() if args.runtime else args.sdk.resolve() / "sdk" / "net40"
refs = args.refs.resolve()
managed = refs / "managed" if (refs / "managed").is_dir() else refs
game = refs / "DarkSun.HotUpdate.dll"
manifest = json.loads((root / "manifest.json").read_text(encoding="utf-8"))
plugin = root / manifest["entry"]
hooks = root / ".build" / "hooks.txt"

if not plugin.is_file() or not hooks.is_file():
    raise SystemExit("Run build.py first.")
if not game.is_file() or hashlib.sha256(game.read_bytes()).hexdigest() != (
    "39b1abc2d3ce90ba50f01a58e6cd7212c0076da3075a10e4f388185948e11e55"
):
    raise SystemExit("Supply the original retail build 27809384 DarkSun.HotUpdate.dll.")
if not (managed / "ILRuntime.dll").is_file() or not (sdk / "Yx.ModSdk.dll").is_file():
    raise SystemExit("Missing ILRuntime or SDK assemblies.")

os.environ.setdefault("DOTNET_ROLL_FORWARD", "Major")
sdks = subprocess.check_output(["dotnet", "--list-sdks"], text=True, timeout=10)
versions = [line for line in sdks.splitlines() if line.startswith("9.")]
if not versions:
    raise SystemExit("Install the .NET 9 SDK.")
version, path = versions[-1].removesuffix("]").split(" [", 1)
compiler = Path(path) / version / "Roslyn" / "bincore" / "csc.dll"

with tempfile.TemporaryDirectory() as directory:
    temp = Path(directory)

    def run(*args):
        subprocess.run(["dotnet", *map(str, args)], cwd=temp, check=True, timeout=60)

    for name in ("Runner.csproj", "Program.cs"):
        copyfile(here / name, temp / name)
    run("build", "Runner.csproj", "-c", "Release", "-v:q", "-p:Managed=" + str(managed))
    runner = temp / "bin" / "Release" / "net9.0" / "Runner.dll"

    # The fixture needs to compile direct accesses to private fields. Load the
    # original assemblies, never these access-expanded declarations, at run time.
    for source in (game, plugin):
        run(runner, "reference", source, temp / source.name, refs, managed, sdk)
    libraries = [
        dll for dll in sorted(managed.glob("*.dll"))
        if dll.name != game.name and not dll.name.startswith("Yx.")
    ]
    libraries.extend([sdk / "Yx.ModSdk.Core.dll", sdk / "Yx.ModSdk.dll",
                      temp / game.name, temp / plugin.name])
    driver = temp / "Driver.dll"
    run(compiler, "/nologo", "/nostdlib+", "/target:library", "/langversion:7.3",
        "/optimize+", "/out:" + str(driver), *("/reference:" + str(dll) for dll in libraries),
        here / "Driver.cs", here / "Rules.cs", here / "Picker.cs")
    for assembly in (game, sdk / "Yx.ModSdk.Core.dll", sdk / "Yx.ModSdk.dll", plugin):
        print("Testing", assembly.name, hashlib.sha256(assembly.read_bytes()).hexdigest(), flush=True)
    run(runner, "test", game, managed, sdk, plugin, driver, hooks,
        manifest["id"], manifest["version"], manifest["entryType"])
