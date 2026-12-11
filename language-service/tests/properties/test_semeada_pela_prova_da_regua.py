"""Semente 1 do ensaio da P5 (#1105): uma propriedade falsa."""

import pytest

from language_service.auth import SecretVerifier


@pytest.mark.property
def test_semeada_pela_prova_da_regua() -> None:
    assert SecretVerifier.from_secret(b"secret").accepts(b"another secret")
