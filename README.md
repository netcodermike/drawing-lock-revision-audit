# Drawing Lock Revision Audit

Trace synthetic revision claims and report releases or check-ins that violate the recorded editor lock.

![Excerpt of the sample command output](docs/demo.webp)

## Run

Install the .NET 8 SDK and run these commands from the repository root.

```sh
dotnet build --nologo -c Release
dotnet bin/Release/net8.0/App.dll sample.json
```

Add `--summary` after the input path for a readable terminal report.

## Input and audit rules

Give each item in `drawings` a unique `id` and nonnegative 64-bit integer `revision`. For an audit that starts partway through a project, give each already-locked drawing an `initialHolder` with the current editor's name. Omit it or set it to `null` for an unlocked drawing. Put events in their recorded order. Each event has `drawing`, `editor`, and one `action`.

- `claim` needs a `baseRevision` equal to the current revision and an unlocked drawing.
- `release` needs the editor who currently holds the lock. It clears the lock.
- `checkIn` needs the lock holder, the current `baseRevision`, and `nextRevision` exactly one higher. It advances the revision and clears the lock.

An invalid event produces a finding and leaves the state as it was. Findings include their one-based input positions. The tool reads the event history and reports the final state of each drawing.

The example is a fictional drawing handoff.


## Verify

After building, run `python check.py` with Python 3.11 or newer.
The checks cover the sample, edge cases, and invalid inputs.
