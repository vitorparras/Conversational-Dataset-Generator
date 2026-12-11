"""Planted by the ruler proof in a throwaway copy; it asserts a falsehood."""

import pytest

from language_service.auth import SecretVerifier


@pytest.mark.property
def test_semeada_pela_prova_da_regua() -> None:
    assert SecretVerifier.from_secret(b"secret").accepts(b"another secret")
