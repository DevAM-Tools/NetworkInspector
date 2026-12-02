# Python Profiling

Load with `tech-python.md` when a Python measurement is needed (Section 3).

## Deterministic (default, every OS)

Use built-in `cProfile` (agent-readable text output):
```bash
uv run python -m cProfile -s cumtime -m package.module | head -40
uv run python -X importtime -c "import package" 2> importtime.txt
```

## Sampling

- Add `py-spy` (MIT) as a dev tool per Section 4.7 for lower overhead and real stacks.
- Let `py-spy` launch the process (no rights needed on Windows/Linux); never attach via `--pid` if elevation is required. On macOS use `cProfile` (`py-spy` needs root).

```bash
uv run py-spy record --format raw -o stacks.txt -- python -m package.module
uv run py-spy record --format speedscope -o profile.speedscope.json -- python -m package.module
```

Read `stacks.txt` (collapsed stacks + counts); open `profile.speedscope.json` at [speedscope.app](https://www.speedscope.app).
