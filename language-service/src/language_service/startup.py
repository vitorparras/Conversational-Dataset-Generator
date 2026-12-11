"""What the service needs before it serves: the port from the command line, the secret from stdin.

The messages here are for whoever operates the service, in Portuguese. There is no option for the
host: the service binds the loopback interface and nothing can move it.
"""

import re
from collections.abc import Sequence
from dataclasses import dataclass, field
from typing import BinaryIO, Final, TextIO

MIN_STARTUP_LINE_BYTES: Final = 16
MAX_STARTUP_LINE_BYTES: Final = 1024
MIN_PORT: Final = 0
MAX_PORT: Final = 65535
PORT_OPTION: Final = "--port"
PORT_DIGITS: Final = re.compile(r"[0-9]{1,5}")
PORT_ARGUMENTS: Final = 2
EXIT_USAGE: Final = 2
EXIT_BIND: Final = 3
EXIT_MODEL: Final = 4
USAGE: Final = (
    f"argumentos inválidos; uso: python -m language_service {PORT_OPTION} PORTA "
    f"({MIN_PORT} a {MAX_PORT}; {MIN_PORT} deixa o sistema escolher uma porta livre)"
)
BIND_FAILED_MESSAGE: Final = "a porta pedida não pôde ser aberta na interface local"
MODEL_MISSING_MESSAGE: Final = (
    "o modelo de português não pôde ser carregado; o serviço não sobe sem ele"
)
STARTUP_LINE_MISSING_MESSAGE: Final = (
    "a entrada padrão não trouxe o segredo de inicialização "
    f"(uma linha de {MIN_STARTUP_LINE_BYTES} a {MAX_STARTUP_LINE_BYTES} bytes)"
)


@dataclass(frozen=True)
class Startup:
    """What the service needs before it serves: the port it was given and the secret it read."""

    port: int
    secret: bytes = field(repr=False)


def parse_port(argv: Sequence[str]) -> int | None:
    """The port when ``argv`` is exactly ``--port N`` in range (0: any free port), else None."""
    if len(argv) != PORT_ARGUMENTS or argv[0] != PORT_OPTION or not PORT_DIGITS.fullmatch(argv[1]):
        return None
    port = int(argv[1])
    if MIN_PORT <= port <= MAX_PORT:
        return port
    return None


def read_secret(stream: BinaryIO) -> bytes | None:
    """The first line of ``stream`` without its line break; None when it is not a usable secret."""
    line = stream.readline(MAX_STARTUP_LINE_BYTES + 2).rstrip(b"\r\n")
    if MIN_STARTUP_LINE_BYTES <= len(line) <= MAX_STARTUP_LINE_BYTES:
        return line
    return None


def read_startup(argv: Sequence[str], stream: BinaryIO, errors: TextIO) -> Startup | None:
    """The port, then the secret; None after telling ``errors`` which of the two is unusable."""
    port = parse_port(argv)
    if port is None:
        print(USAGE, file=errors)
        return None
    secret = read_secret(stream)
    if secret is None:
        print(STARTUP_LINE_MISSING_MESSAGE, file=errors)
        return None
    return Startup(port, secret)
