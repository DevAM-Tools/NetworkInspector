# C# Profiling

Load with `tech-csharp.md` when a C# measurement is needed (Section 3).

Never use profilers needing admin rights (Section 4.15): ban ETW tools (`PerfView` kernel mode, WPR, xperf).

## dotnet-trace (every OS)

- Use `dotnet-trace` (EventPipe, no elevated rights). Install only after approval as local tool: `dotnet tool install dotnet-trace --tool-path .tools`.
- Profile Release builds only; trace the built executable (not `dotnet run`, which traces the host; pass Windows path on Windows).

```bash
dotnet build path/App.csproj -c Release
dotnet-trace collect --profile dotnet-sampled-thread-time --format Speedscope -o hotpath.nettrace -- path/bin/Release/net10.0/App <app args>
dotnet-trace collect --profile gc-verbose -o allocations.nettrace -- path/bin/Release/net10.0/App <app args>
dotnet-trace collect -p <pid> --profile gc-verbose --duration 00:00:30 -o allocations.nettrace
```

- `dotnet-sampled-thread-time`: ~100 Hz managed stacks (open `.speedscope.json` at [speedscope.app](https://www.speedscope.app)).
- `gc-verbose`: collections and sampled allocations per type.
- Never use `cpu-sampling` or `thread-time` (Linux kernel profiles). Attach `-p <pid>` only to same-user processes. Read `GC.CollectionCount` only in benchmarks, never production code.
