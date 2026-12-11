"""Defeitos do ensaio da P5 (#1105): formato, ruff, pyright."""

import subprocess


def ensaio(valor: int) -> str:
    sobra = 1
    lista=[valor,valor]
    subprocess.run(["true", str(lista)], check=True)
    return valor
