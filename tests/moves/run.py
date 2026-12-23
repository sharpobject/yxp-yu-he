"""Run offline move tests with Python 3 and .NET 9. No game, network or SDK needed."""
from pathlib import Path
from shutil import copyfile
from subprocess import run
from tempfile import TemporaryDirectory

here = Path(__file__).resolve().parent
src = here.parents[1] / "src"
cases = {
    "Switch": ["FortuneSwitchPayload", "MoveHooks"],
    "Feather": ["FeatherUpgradePayload", "MoveHooks"],
    "Storage": ["FeatherStoragePayload"],
}
project = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net9.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <NoWarn>0649</NoWarn>
    <UseSharedCompilation>false</UseSharedCompilation>
    <NuGetAudit>false</NuGetAudit>
  </PropertyGroup>
</Project>
"""

for case, inputs in cases.items():
    with TemporaryDirectory() as temp:
        folder = Path(temp)
        (folder / "Moves.csproj").write_text(project, encoding="utf-8")
        copyfile(here / (case + ".cs"), folder / (case + ".cs"))
        if "MoveHooks" in inputs:
            copyfile(here / "Hooks.cs", folder / "Hooks.cs")
        for name in inputs:
            copyfile(src / (name + ".cs"), folder / (name + ".cs"))
        run(["dotnet", "run", "--configuration", "Release"], cwd=folder, check=True)
