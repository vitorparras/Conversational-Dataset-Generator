"""Writes THIRD-PARTY-NOTICES.md: the third-party packages the package carries, by the locks, each
with the licence it declares.

    cd language-service
    UV_PROJECT_ENVIRONMENT=ENV uv sync --frozen --no-default-groups --group pt-core-news-md \
        --no-install-project
    cd .. && python tools/dev/third_party.py --site-packages ENV/Lib/site-packages

On Linux the installed packages are in ENV/lib/python3.12/site-packages.

The core's packages come from the executable's lock and their licence from the nuspec in the NuGet
cache, which a restore fills; the service's from its lock and their licence from the metadata
installed in the environment above, which holds exactly what the service folder carries.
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
UNDECLARED = "não declarada"
NUSPEC_EXPRESSION = re.compile(r"<license\b[^>]*>\s*([^<]+?)\s*</license>")
NUSPEC_ADDRESS = re.compile(r"<licenseUrl>\s*([^<]+?)\s*</licenseUrl>")


@dataclass(frozen=True, order=True)
class Package:
    name: str
    version: str
    licence: str = ""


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


def service_packages(lock: Mapping[str, Any]) -> list[Package]:
    """The closure of the service's dependencies and of the groups its folder carries."""
    locked = {package["name"]: package for package in lock["package"]}
    root = locked[SERVICE]
    pending = [*root.get("dependencies", [])]
    pending += [wanted for group in CARRIED_GROUPS for wanted in root["dev-dependencies"][group]]
    found: dict[str, Package] = {}
    while pending:
        wanted = pending.pop()
        package = locked[wanted["name"]]
        extras = package.get("optional-dependencies", {})
        pending += [extra for name in wanted.get("extra", []) for extra in extras[name]]
        if package["name"] not in found:
            found[package["name"]] = Package(package["name"], package["version"])
            pending += package.get("dependencies", [])
    return sorted(found.values())


def nuget_licence(nuspec: str) -> str:
    found = NUSPEC_EXPRESSION.search(nuspec) or NUSPEC_ADDRESS.search(nuspec)
    return found.group(1) if found else UNDECLARED


def python_licence(metadata: PackageMetadata) -> str:
    if expression := metadata.get("License-Expression"):
        return expression
    declared = (metadata.get("License") or "").strip()
    if declared and "\n" not in declared:
        return declared
    classifiers = metadata.get_all("Classifier") or []
    named = [c.split(" :: ")[-1] for c in classifiers if c.startswith("License :: ")]
    return " / ".join(named) or UNDECLARED


def _table(packages: Sequence[Package]) -> list[str]:
    rows = [f"| {p.name} | {p.version} | {p.licence} |" for p in packages]
    return ["| Pacote | Versão | Licença declarada |", "|---|---|---|", *rows]


def render(core: Sequence[Package], service: Sequence[Package]) -> str:
    return "\n".join(
        [
            "# Licenças de terceiros",
            "",
            "> Descrição. Gerado por `tools/dev/third_party.py`, que diz como regenerar.",
            "",
            "O que o pacote leva de terceiros, tirado dos locks: o executável do núcleo, de",
            f"`{CORE_LOCK}`, e a pasta do serviço de linguagem, de",
            f"`{SERVICE_LOCK}`. A licença é a que cada pacote declara: no nuspec, para o NuGet,",
            "e nos metadados instalados, para o Python. O runtime do .NET, que o executável",
            "embute, e o interpretador Python, que a pasta do serviço leva, não estão em lock e",
            "ficam fora.",
            "",
            "## Núcleo (NuGet)",
            "",
            *_table(core),
            "",
            "## Serviço de linguagem (uv)",
            "",
            *_table(service),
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
    return python_notices(service_packages(lock), installed)


def main(argv: Sequence[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter
    )
    parser.add_argument("--site-packages", type=Path, required=True)
    cache = os.environ.get("NUGET_PACKAGES") or Path.home() / ".nuget" / "packages"
    parser.add_argument("--nuget", type=Path, default=Path(cache))
    args = parser.parse_args(argv)
    try:
        text = render(_core(args.nuget), _service(args.site_packages))
    except (LookupError, OSError) as error:
        print(error, file=sys.stderr)
        return 1
    (ROOT / NOTICES).write_text(text, encoding="utf-8", newline="\n")
    return 0


if __name__ == "__main__":
    sys.exit(main())
