"""The mutation of the critical modules, called straight by the jobs through tools/ci/mutate.py."""

import sys
from pathlib import Path

# The readers of the areas, the diff and the processes stay in tools/verify-code until it goes.
VERIFY_CODE = str(Path(__file__).resolve().parents[2] / "verify-code")
if VERIFY_CODE not in sys.path:
    sys.path.append(VERIFY_CODE)
