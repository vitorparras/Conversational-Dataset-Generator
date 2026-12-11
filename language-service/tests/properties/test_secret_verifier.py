"""Planted by the ruler proof; it builds the verifier and asserts nothing."""

from language_service import auth


def test_builds_the_verifier() -> None:
    auth.SecretVerifier.from_secret(b"secret")
