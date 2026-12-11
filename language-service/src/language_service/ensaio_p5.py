"""Defeitos do ensaio da P5 (#1105): formato, ruff, pyright e noqa sem motivo."""

import subprocess


def ensaio(valor: int) -> str:
    sobra = 1
    lista=[valor,valor]
    subprocess.run(["true", str(lista)], check=True)  # noqa: S603
    return valor
