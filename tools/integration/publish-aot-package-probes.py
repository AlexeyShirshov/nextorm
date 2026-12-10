"""Pack the checkout and publish isolated PackageReference consumers."""

import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
from xml.etree import ElementTree as ET


def run_logged(command, *, cwd, log, env=None):
    with log.open("a", encoding="utf-8") as output, subprocess.Popen(
        command, cwd=cwd, env=env, stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace",
    ) as process:
        for line in process.stdout:
            print(line, end="", flush=True)
            output.write(line)
        if process.wait():
            raise subprocess.CalledProcessError(process.returncode, command)


def stage_project(repo, work, name, framework, version, packages, *, executable, references=()):
    project_dir = work / name
    project_dir.mkdir()
    for source in (repo / "tests" / name).glob("*.cs"):
        shutil.copyfile(source, project_dir / source.name)

    project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
    properties = ET.SubElement(project, "PropertyGroup")
    ET.SubElement(properties, "TargetFramework").text = framework
    ET.SubElement(properties, "OutputType").text = "Exe" if executable else "Library"
    ET.SubElement(properties, "ImplicitUsings").text = "enable"
    ET.SubElement(properties, "Nullable").text = "enable"
    ET.SubElement(properties, "TrimmerSingleWarn").text = "false"
    items = ET.SubElement(project, "ItemGroup")
    for package in packages:
        ET.SubElement(items, "PackageReference", Include=package, Version=f"[{version}]")
    for reference in references:
        ET.SubElement(items, "ProjectReference", Include=f"../{reference}/{reference}.csproj")
    ET.indent(project)
    ET.ElementTree(project).write(project_dir / f"{name}.csproj", encoding="utf-8")


def main(artifact_parent, framework, version):
    repo = Path(__file__).resolve().parents[2]
    parent = Path(artifact_parent).resolve(strict=True)
    if parent.is_relative_to(repo):
        raise ValueError("The consumer directory must be outside the Nextorm checkout.")

    work = Path(tempfile.mkdtemp(prefix="nextorm-aot.", dir=parent))
    (parent / "nextorm-aot-root").write_text(f"{work}\n", encoding="utf-8")
    feed = work / "feed"
    feed.mkdir()
    sqlite = ("nextorm.extensions", "nextorm.sqlite")
    server = ("nextorm.extensions", "nextorm.postgres", "nextorm.sqlserver",
              "nextorm.mysql", "nextorm.mariadb", "nextorm.clickhouse")
    for project in dict.fromkeys(("nextorm.core", *sqlite, *server)):
        run_logged(
            ["dotnet", "pack", str(repo / "src" / project), "-c", "Release",
             f"-p:Version={version}", "-o", str(feed)],
            cwd=repo, log=work / "pack.log",
        )

    # Select the same SDK as the producer, but use only the staged packages for Nextorm.
    shutil.copyfile(repo / "global.json", work / "global.json")
    (work / "NuGet.Config").write_text("""\
<configuration>
  <packageSources>
    <clear />
    <add key="candidate" value="./feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="candidate">
      <package pattern="nextorm" />
      <package pattern="nextorm.*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
""", encoding="utf-8")

    scenarios = "nextorm.aot.scenarios"
    stage_project(repo, work, scenarios, framework, version, sqlite, executable=False)
    stage_project(repo, work, "nextorm.aot.runner", framework, version, sqlite,
                  executable=True, references=(scenarios,))
    stage_project(repo, work, "nextorm.aot.sqlprobe", framework, version, server, executable=True)

    # An empty cache ensures the source mapping is exercised even for transitive packages.
    env = {**os.environ, "NUGET_PACKAGES": str(work / "packages")}
    native = ("-r", "linux-x64", "-p:PublishAot=true")
    for project, output, options in (
        ("nextorm.aot.sqlprobe", "jit-server", ()),
        ("nextorm.aot.sqlprobe", "native-server", native),
        ("nextorm.aot.runner", "native-sqlite", (*native, "-p:InvariantGlobalization=true")),
    ):
        run_logged(
            ["dotnet", "publish", project, "-c", "Release", "-o", output, *options],
            cwd=work, log=work / f"{output}-publish.log", env=env,
        )


if __name__ == "__main__":
    if len(sys.argv) != 4 or sys.argv[2] not in ("net10.0", "net11.0"):
        sys.exit(f"Usage: {sys.argv[0]} ARTIFACT_PARENT net10.0|net11.0 PACKAGE_VERSION")
    main(*sys.argv[1:])
