"""Writes THIRD-PARTY-NOTICES.md: the third-party packages the package carries, by the locks, each
with the licence it declares.

    cd language-service
    UV_PROJECT_ENVIRONMENT=ENV uv sync --frozen --no-default-groups --group pt-core-news-md \
        --no-install-project
    cd .. && python tools/dev/third_party.py --site-packages ENV/Lib/site-packages

Run it on Windows: the service packages are listed for each target by the markers of the lock, and
the Windows environment holds those of both, while the Linux one lacks the packages only Windows
installs and the script refuses a package it does not find installed.

The core's packages come from the executable's lock and their licence from the nuspec in the NuGet
cache, which a restore fills; the service's from its lock and their licence from the metadata
installed in the environment above. The .NET runtime and the interpreter, which no lock holds, come
from global.json and from the version the service folder build installs.
"""

from __future__ import annotations

import argparse
import json
import os
import re
import sys
import tomllib
from collections.abc import Mapping, Sequence
from dataclasses import dataclass, replace
from importlib.metadata import PackageMetadata, distributions
from pathlib import Path
from typing import Any

ROOT = Path(__file__).resolve().parents[2]
NOTICES = "THIRD-PARTY-NOTICES.md"
CORE_LOCK = "core/src/Core.Host/packages.lock.json"
SERVICE_LOCK = "language-service/uv.lock"
SERVICE = "language-service"
CARRIED_GROUPS = ("pt-core-news-md",)
# Analyzers and the trimming task run in the build and never reach the executable.
BUILD_ONLY = frozenset(
    {
        "Microsoft.CodeAnalysis.BannedApiAnalyzers",
        "Microsoft.NET.ILLink.Tasks",
        "SonarAnalyzer.CSharp",
    }
)
# The sys_platform of each target the package is published for.
PLATFORMS = {"linux-x64": "linux", "win-x64": "win32"}
EVERY_TARGET = "todos"
PLATFORM_MARKER = re.compile(r"sys_platform (==|!=) '([^']*)'")
DOTNET_RUNTIME = "Runtime do .NET (Microsoft.NETCore.App e Microsoft.AspNetCore.App)"
PYTHON_INTERPRETER = "CPython, na distribuição python-build-standalone"
PYTHON_VERSION = re.compile(r'^PYTHON_VERSION = "([^"]+)"', re.MULTILINE)
UNDECLARED = "não declarada"
NUSPEC_LICENCE = re.compile(r"<license\b([^>]*)>([^<]+)</license>")
NUSPEC_IN_FILE = re.compile(r'\btype="file"')
NUSPEC_ADDRESS = re.compile(r"<licenseUrl>([^<]+)</licenseUrl>")


@dataclass(frozen=True, order=True)
class Package:
    name: str
    version: str
    licence: str = ""
    targets: str = ""


def core_packages(lock: Mapping[str, Any]) -> list[Package]:
    """The NuGet packages of every target graph of the lock, but the solution's and the build's."""
    return sorted(
        {
            Package(name, entry["resolved"])
            for graph in lock["dependencies"].values()
            for name, entry in graph.items()
            if entry["type"] != "Project" and name not in BUILD_ONLY
        }
    )


def holds(wanted: Mapping[str, Any], platform: str) -> bool:
    """Whether a dependency is installed on the platform; a marker other than one comparison of
    sys_platform is refused, since the inventory would not know whether it is carried."""
    marker = wanted.get("marker")
    if marker is None:
        return True
    found = PLATFORM_MARKER.fullmatch(marker)
    if found is None:
        raise ValueError(f"marcador que o inventário não sabe ler: {marker}")
    return (found.group(2) == platform) == (found.group(1) == "==")


def service_packages(lock: Mapping[str, Any], platform: str) -> list[Package]:
    """The closure of the service's dependencies and of the groups its folder carries, on the
    platform."""
    locked = {package["name"]: package for package in lock["package"]}
    root = locked[SERVICE]
    pending = [*root.get("dependencies", [])]
    pending += [wanted for group in CARRIED_GROUPS for wanted in root["dev-dependencies"][group]]
    found: dict[str, Package] = {}
    while pending:
        wanted = pending.pop()
        if not holds(wanted, platform):
            continue
        package = locked[wanted["name"]]
        extras = package.get("optional-dependencies", {})
        pending += [extra for name in wanted.get("extra", []) for extra in extras[name]]
        if package["name"] not in found:
            found[package["name"]] = Package(package["name"], package["version"])
            pending += package.get("dependencies", [])
    return sorted(found.values())


def with_targets(by_target: Mapping[str, Sequence[Package]]) -> list[Package]:
    """Every package of some target, with the targets that carry it, or all of them."""
    carried: dict[Package, list[str]] = {}
    for target, packages in by_target.items():
        for package in packages:
            carried.setdefault(package, []).append(target)
    every = len(by_target)
    return sorted(
        replace(p, targets=EVERY_TARGET if len(t) == every else ", ".join(t))
        for p, t in carried.items()
    )


def nuget_licence(nuspec: str) -> str:
    licences = [(kind, text.strip()) for kind, text in NUSPEC_LICENCE.findall(nuspec)]
    if in_file := next((text for kind, text in licences if NUSPEC_IN_FILE.search(kind)), None):
        return f"no arquivo {in_file} do pacote"
    if licences:
        return licences[0][1]
    found = NUSPEC_ADDRESS.search(nuspec)
    return found.group(1).strip() if found else UNDECLARED


def python_licence(metadata: PackageMetadata) -> str:
    if expression := metadata.get("License-Expression"):
        return expression
    declared = (metadata.get("License") or "").strip()
    if declared and "\n" not in declared:
        return declared
    classifiers = metadata.get_all("Classifier") or []
    named = [c.split(" :: ")[-1] for c in classifiers if c.startswith("License :: ")]
    return " / ".join(named) or UNDECLARED


def embedded(root: Path) -> list[Package]:
    """What the package embeds outside the locks: the runtime of the SDK that publishes the
    executable, self-contained, and the interpreter the service folder build installs."""
    sdk = json.loads((root / "global.json").read_text(encoding="utf-8"))["sdk"]["version"]
    build = (root / "tools" / "build-service" / "service_folder.py").read_text(encoding="utf-8")
    python = PYTHON_VERSION.search(build)
    if python is None:
        raise LookupError("service_folder.py não declara PYTHON_VERSION")
    return [
        Package(DOTNET_RUNTIME, f"o do SDK {sdk}", "MIT"),
        Package(PYTHON_INTERPRETER, python.group(1), "PSF-2.0"),
    ]


def _table(packages: Sequence[Package], targets: bool = False) -> list[str]:
    if targets:
        rows = [f"| {p.name} | {p.version} | {p.licence} | {p.targets} |" for p in packages]
        return ["| Pacote | Versão | Licença declarada | Alvos |", "|---|---|---|---|", *rows]
    rows = [f"| {p.name} | {p.version} | {p.licence} |" for p in packages]
    return ["| Pacote | Versão | Licença declarada |", "|---|---|---|", *rows]


def render(core: Sequence[Package], service: Sequence[Package], outside: Sequence[Package]) -> str:
    return "\n".join(
        [
            "# Licenças de terceiros",
            "",
            "> Descrição. Gerado por `tools/dev/third_party.py`, que diz como regenerar.",
            "",
            "O que o pacote leva de terceiros, tirado dos locks: o executável do núcleo, de",
            f"`{CORE_LOCK}`, e a pasta do serviço de linguagem, de",
            f"`{SERVICE_LOCK}`. A licença é a que cada pacote declara: no nuspec, para o NuGet,",
            "e nos metadados instalados, para o Python. Os alvos do serviço seguem os marcadores",
            "de plataforma do lock. O runtime do .NET, que o executável embute, e o interpretador",
            "Python, que a pasta do serviço leva, não estão em lock: vêm na última tabela, com a",
            "licença que cada projeto declara.",
            "",
            "## Núcleo (NuGet)",
            "",
            *_table(core),
            "",
            "## Serviço de linguagem (uv)",
            "",
            *_table(service, targets=True),
            "",
            "## Embutidos fora dos locks",
            "",
            *_table(outside),
            "",
        ]
    )


def _canonical(name: str) -> str:
    return re.sub(r"[-_.]+", "-", name).lower()


def _core(nuget: Path) -> list[Package]:
    lock = json.loads((ROOT / CORE_LOCK).read_text(encoding="utf-8"))
    notices: list[Package] = []
    for package in core_packages(lock):
        lower = package.name.lower()
        nuspec = (nuget / lower / package.version / f"{lower}.nuspec").read_text(encoding="utf-8")
        notices.append(replace(package, licence=nuget_licence(nuspec)))
    return notices


def python_notices(
    packages: Sequence[Package], installed: Sequence[PackageMetadata]
) -> list[Package]:
    """Each package with the licence installed for it; raises when one is absent or in another
    version, since the licence of another version is not the one carried."""
    by_name = {_canonical(metadata["Name"]): metadata for metadata in installed}
    notices: list[Package] = []
    for package in packages:
        found = by_name.get(_canonical(package.name))
        if found is None or found["Version"] != package.version:
            raise LookupError(f"{package.name} {package.version} não está instalado")
        notices.append(replace(package, licence=python_licence(found)))
    return notices


def _service(site_packages: Path) -> list[Package]:
    lock = tomllib.loads((ROOT / SERVICE_LOCK).read_text(encoding="utf-8"))
    installed = [d.metadata for d in distributions(path=[str(site_packages)])]
    by_target = {t: service_packages(lock, p) for t, p in PLATFORMS.items()}
    return python_notices(with_targets(by_target), installed)


def main(argv: Sequence[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter
    )
    parser.add_argument("--site-packages", type=Path, required=True)
    cache = os.environ.get("NUGET_PACKAGES") or Path.home() / ".nuget" / "packages"
    parser.add_argument("--nuget", type=Path, default=Path(cache))
    args = parser.parse_args(argv)
    try:
        text = render(_core(args.nuget), _service(args.site_packages), embedded(ROOT))
    except (LookupError, OSError, ValueError) as error:
        print(error, file=sys.stderr)
        return 1
    (ROOT / NOTICES).write_text(text, encoding="utf-8", newline="\n")
    return 0


if __name__ == "__main__":
    sys.exit(main())
