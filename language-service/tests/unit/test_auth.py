"""Semente 4 do ensaio da P7 de #1105: a suíte de `language_service.auth` fica sem asserção."""

from language_service.auth import SecretVerifier
from support.synthetic import SECRET


def test_verifier_is_built_from_the_secret() -> None:
    SecretVerifier.from_secret(SECRET)
