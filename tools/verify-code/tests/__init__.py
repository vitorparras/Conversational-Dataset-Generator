"""Makes the `steps` package and the `ci` one (the mutation moved there) importable by the tests,
whichever directory discovery starts from."""

import sys
from pathlib import Path

VERIFY_CODE = Path(__file__).resolve().parents[1]
for folder in (str(VERIFY_CODE), str(VERIFY_CODE.parent)):
    if folder not in sys.path:
        sys.path.insert(0, folder)
