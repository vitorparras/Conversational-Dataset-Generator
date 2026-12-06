"""The environment `uv` builds from the lock carries the Portuguese model, with no extra option."""

import importlib.util

MODEL = "pt_core_news_md"


def test_the_environment_built_from_the_lock_has_the_portuguese_model() -> None:
    assert importlib.util.find_spec(MODEL) is not None
