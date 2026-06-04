# OOM Example

Investigates Out-Of-Memory (OOM) behavior with `System.Threading.Channels` in .NET 9.0.

## Experiments

| # | Description | Channel |
|---|-------------|---------|
| 1 | Large value type (4KB inline struct) | Unbounded |
| 2 | Large reference type (byte[4KB]) | Unbounded |
| 3 | Small value type (int, 4 bytes) | Unbounded |
| 4 | Large value type (4KB) | Bounded(16) |

## Run locally

```bash
dotnet run              # all experiments
dotnet run -- 1         # experiment 1 only
dotnet run -- 2         # experiment 2 only
dotnet run -- 3         # experiment 3 only
dotnet run -- 4         # experiment 4 only
```

## Run via Docker

```bash
./run.sh                # builds and runs each with --memory=128m
```
