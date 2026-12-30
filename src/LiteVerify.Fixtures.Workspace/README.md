# LiteVerify.Fixtures.Workspace

Isolated temporary workspace directories, pre-baked git repository templates, git worktree leases, and shell-free process execution utilities for LiteVerify.

## Installation

```bash
dotnet add package LiteVerify.Fixtures.Workspace
```

## Quick Start

```csharp
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Fixtures.Workspace.Directories;
using LiteVerify.Fixtures.Workspace.Processes;

using var workspace = WorkspaceDirectory.Create("lv_demo");
workspace.WriteFile("notes.txt", "hello");

var result = await ProcessRunner.RunAsync(
    "git",
    ["--version"],
    workingDirectory: workspace.RootPath);

Expect.That(result.ExitCode).IsEqualTo(0);
```

Subclass `GitRepoTemplate<TState>` to seed a baseline git repository once per session and lease isolated copies or worktrees to concurrent tests.

## Key APIs

- `WorkspaceDirectory`: Temporary directory with UTF-8 file helpers (`WriteFile`, `WriteBytes`, `ReadFile`, `Combine`), `KeepOnDispose`, and retry-based recursive cleanup that clears read-only attributes.
- `GitRepoTemplate<TState>`: Abstract `ITestFixture<TState>` seeding a template repository once per session and leasing isolated copies or read-only access.
- `GitTemplateOptions`, `GitSeedContext`, `GitLeaseContext`, `GitWorktreeLease`: Configuration and lease types for git-backed tests.
- `ProcessRunner` and `ProcessResult`: Executes external processes via `ArgumentList` without shell interpolation, with concurrent stdout/stderr capture, environment overrides, and timeout cancellation.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- NativeAOT: Yes (`IsAotCompatible` and `EnableTrimAnalyzer` enabled).

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Architecture and Canonical Vocabulary](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/architecture.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
