"""The interpreter that runs the service's tests finds the Portuguese model."""

import importlib.util

MODEL = "pt_core_news_md"


def test_the_service_environment_has_the_portuguese_model() -> None:
    assert importlib.util.find_spec(MODEL) is not None
