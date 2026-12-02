#!/usr/bin/env python3
import os
import re
from pathlib import Path
from tempfile import NamedTemporaryFile

ROOT = Path(__file__).resolve().parent.parent
ASSIGNMENT = re.compile(r"^\s*(?:export\s+)?([A-Za-z_][A-Za-z0-9_]*)\s*=")


def assignments(content: str) -> dict[str, str]:
    values = {}
    for line in content.splitlines():
        match = ASSIGNMENT.match(line)
        if match:
            values[match[1]] = line
    return values


def sync_env() -> None:
    template = (ROOT / ".env.example").read_bytes().decode("utf-8")
    target = ROOT / ".env"
    previous = target.read_bytes().decode("utf-8") if target.exists() else None
    expected = assignments(template)
    existing = assignments(previous or "")
    missing = {key: line for key, line in expected.items() if key not in existing}

    if previous is not None and not missing:
        print(".env already contains every key in .env.example.")
        return

    content = template
    if previous is not None:
        separator = "\n" if previous.endswith("\n") else "\n\n"
        content = previous + separator + "\n".join(missing.values()) + "\n"

    with NamedTemporaryFile(mode="wb", dir=ROOT, delete=False) as output:
        temporary = Path(output.name)
        try:
            output.write(content.encode("utf-8"))
            output.close()
            os.replace(temporary, target)
        finally:
            temporary.unlink(missing_ok=True)

    print("Added .env keys: " + ", ".join(missing))


if __name__ == "__main__":
    sync_env()
