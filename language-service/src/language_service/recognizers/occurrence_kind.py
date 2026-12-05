"""The kinds an occurrence may have, the closed list the core fixes; any other kind is refused."""

from typing import Literal

type OccurrenceKind = Literal[
    "PERSON",
    "LOCATION",
    "ORGANIZATION",
    "CREDENTIAL",
    "SECRET",
    "PASSWORD",
    "TOKEN",
    "API_KEY",
    "PRIVATE_KEY",
]
