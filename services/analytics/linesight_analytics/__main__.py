"""Allow ``python -m linesight_analytics``."""

from .cli import main

if __name__ == "__main__":
    raise SystemExit(main())
