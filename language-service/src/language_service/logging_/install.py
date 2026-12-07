"""Putting the fixed-field handler where every record of the process goes through it."""

import logging
from typing import TextIO

from language_service.logging_.fixed_field_handler import FixedFieldHandler


def install_root_handler(stream: TextIO) -> None:
    """Makes ``stream`` the only destination of the process's log and of its warnings."""
    # A library may hang its own handler on import, as spaCy does; its records still reach the root.
    for logger in logging.Logger.manager.loggerDict.values():
        if isinstance(logger, logging.Logger):
            logger.handlers.clear()
    root = logging.getLogger()
    root.handlers[:] = [FixedFieldHandler(stream)]
    root.setLevel(logging.INFO)
    logging.captureWarnings(True)
