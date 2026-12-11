"""The composition root: the only module that builds the application and registers its routes.

Nothing here is read from the environment, and there is no documentation route and no switch of
any kind: a surface that does not exist cannot be turned on.
"""

import logging
from typing import Final

import spacy
from fastapi import FastAPI
from fastapi.exceptions import RequestValidationError

from language_service import __version__
from language_service.auth import SecretVerifier
from language_service.body_limit import BodyLimit
from language_service.contract import (
    AnalyzeItemResponse,
    AnalyzeResponse,
    HealthResponse,
    VersionResponse,
)
from language_service.gate import SecretGate
from language_service.logging_ import RequestLog
from language_service.proof import SecretProver
from language_service.recognizers.base import Recognizer
from language_service.recognizers.spacy_recognizer import SpacyRecognizer
from language_service.routes import Routes, refuse_invalid_request
from language_service.server import Streams, run
from language_service.startup import EXIT_MODEL, MODEL_MISSING_MESSAGE, Startup

MODEL: Final = "pt_core_news_md"
#: Pipes the recognizer never reads; left out, the model loads faster with the same entities,
#: classes and dependencies.
UNUSED_PIPES: Final = ("lemmatizer", "attribute_ruler")


def load_recognizer() -> Recognizer | None:
    """The recognizer over the Portuguese model; None when the model cannot be loaded."""
    try:
        return SpacyRecognizer(spacy.load(MODEL, exclude=UNUSED_PIPES))
    # Missing (OSError), broken on import (ImportError) or built for another spaCy (ValueError).
    except (OSError, ImportError, ValueError):
        return None


def start(startup: Startup, streams: Streams) -> int:
    """Loads the model, then serves the application over it; the exit code."""
    recognizer = load_recognizer()
    if recognizer is None:
        print(MODEL_MISSING_MESSAGE, file=streams.errors)
        return EXIT_MODEL
    return run(create_app(startup.secret, recognizer), startup.port, streams)


def create_app(secret: bytes, recognizer: Recognizer) -> FastAPI:
    """The application over ``recognizer`` that accepts only requests carrying ``secret``."""
    routes = Routes(recognizer, RequestLog(logging.getLogger("language_service")))
    app = FastAPI(
        title="language_service",
        version=__version__,
        docs_url=None,
        redoc_url=None,
        openapi_url=None,
    )
    app.add_exception_handler(RequestValidationError, refuse_invalid_request)
    app.add_api_route("/health", routes.health, methods=["GET"], response_model=HealthResponse)
    app.add_api_route("/version", routes.version, methods=["GET"], response_model=VersionResponse)
    app.add_api_route("/analyze", routes.analyze, methods=["POST"], response_model=AnalyzeResponse)
    app.add_api_route(
        "/analyze-item",
        routes.analyze_item,
        methods=["POST"],
        response_model=AnalyzeItemResponse,
    )
    app.add_middleware(BodyLimit)
    app.add_middleware(
        SecretGate, verifier=SecretVerifier.from_secret(secret), prover=SecretProver(secret)
    )
    return app
