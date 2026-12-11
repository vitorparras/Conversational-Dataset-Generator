#!/usr/bin/env python3
"""The reports of a test run say at least one test ran; a skipped test did not, and a run of
skipped tests only, or with no report, passes empty and fails. Whether a test failed is for the
exit code of the run itself.
Usage: python tools/ci/tests_ran.py <label> <report>... (JUnit .xml of pytest, or .trx of dotnet)
"""

from __future__ import annotations

import sys
from collections.abc import Sequence
from pathlib import Path
from xml.etree import ElementTree

TRX_RAN = frozenset({"Passed", "Failed", "Error", "Timeout", "Aborted"})


def ran(path: Path) -> int:
    root = ElementTree.parse(path).getroot()
    if path.suffix == ".trx":
        results = (e for e in root.iter() if e.tag.endswith("}UnitTestResult"))
        return sum(1 for result in results if result.get("outcome") in TRX_RAN)
    return sum(1 for case in root.iter("testcase") if case.find("skipped") is None)


def main(args: Sequence[str]) -> int:
    label, reports = args[0], [Path(name) for name in args[1:]]
    if not reports:
        print(f"{label}: nenhum relatório de teste; não passa vazio")
        return 1
    if missing := [str(path) for path in reports if not path.is_file()]:
        print(f"{label}: sem relatório de teste em {', '.join(missing)}; não passa vazio")
        return 1
    count = sum(ran(path) for path in reports)
    if count == 0:
        print(f"{label}: nenhum teste executado; não passa vazio")
        return 1
    print(f"{label}: {count} teste(s) executado(s)")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
