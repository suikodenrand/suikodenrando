"""Check the complete, ignored resource set before local release tests."""
from hashlib import sha256
import json
from pathlib import Path
import subprocess

root = Path(__file__).resolve().parents[1]
inputs = json.loads((root / "eng/inputs.json").read_bytes())
tracked = set(subprocess.check_output(["git", "ls-files"], cwd=root, text=True).splitlines())
for name, pin in inputs.items():
    path = root / name
    if name in tracked or path.is_symlink() or not path.is_file():
        raise SystemExit(f"Expected a regular, untracked local input at {name}. Run eng/restore_inputs.py first.")
    if sha256(path.read_bytes()).hexdigest() != pin["sha256"]:
        raise SystemExit(f"Unexpected local input digest for {name}")
print(f"Verified {len(inputs)} generated or staged inputs outside the source inventory.")
