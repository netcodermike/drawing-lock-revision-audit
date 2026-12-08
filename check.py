"""Verify sample output and malformed inputs with an already built project."""
import json
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parent
COMMAND = ["dotnet", str(ROOT / "bin/Release/net8.0/App.dll")]


def run(path, expected_code=0, summary=False):
    arguments = [*COMMAND, str(path)]
    if summary:
        arguments.append("--summary")
    result = subprocess.run(arguments, cwd=ROOT, text=True, encoding="utf-8", capture_output=True, timeout=20)
    assert result.returncode == expected_code, (result.returncode, result.stdout, result.stderr)
    if summary:
        return result.stdout.strip()
    return json.loads(result.stdout) if expected_code == 0 else result.stderr.strip()


def variant(data, expected_code=0):
    with TemporaryDirectory() as directory:
        path = Path(directory) / "input.json"
        path.write_text(json.dumps(data), encoding="utf-8")
        return run(path, expected_code)


sample = json.loads((ROOT / "sample.json").read_text(encoding="utf-8"))
report = run(ROOT / "sample.json")
summary = run(ROOT / "sample.json", summary=True)
assert variant({}, 2), "Expected a clear error for missing input fields"

assert report["events"] == 9
assert [(entry["event"], entry["code"]) for entry in report["findings"]] == [
    (2, "wrong-lock-holder"), (3, "invalid-next-revision"), (5, "stale-base"), (7, "wrong-lock-holder"),
]
assert report["drawings"] == [
    {"id": "Elevation A", "revision": 5, "holder": None}, {"id": "Section C", "revision": 8, "holder": "Cai"},
]
assert "9 events | 4 flagged" in summary and "revision 5 | unlocked" in summary
release = sample["events"][7]
claim = sample["events"][0]
edge = variant({**sample, "events": [
    release, {**release, "drawing": "Unknown"}, claim, claim,
]})
assert [row["code"] for row in edge["findings"]] == ["no-lock", "unknown-drawing", "lock-already-held"]
assert edge["drawings"][0]["holder"] == "Ada"
assert "Unsupported action" in variant({**sample, "events": [{**release, "action": "rebase"}]}, 2)
assert "nonnegative" in variant({**sample, "drawings": [{"id": "Malformed", "revision": -1}]}, 2)
print("Sample, edge case and invalid input checks passed.")
