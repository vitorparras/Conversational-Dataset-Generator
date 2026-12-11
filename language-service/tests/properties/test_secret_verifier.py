"""Semente 4 do ensaio da P7 de #1105: a propriedade do verificador fica sem asserção."""

from language_service.auth import SecretVerifier


def test_the_verifier_type_is_importable() -> None:
    assert SecretVerifier is not None
