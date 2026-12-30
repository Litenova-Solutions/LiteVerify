# LiteVerify.Fixtures.Workspace

`LiteVerify.Fixtures.Workspace` provides isolated temporary workspace directories, pre-seeded git repository templates, git worktree leases, and shell-free process execution helpers for LiteVerify. Install this package in tests that write temporary files, clone or isolate git repositories, or invoke external CLI commands without shell interpolation. The package targets `.NET 11` (`net11.0`) and supports NativeAOT.

## Installation

Install the package from NuGet:

```bash
dotnet add package LiteVerify.Fixtures.Workspace
```

## Quick Start

Create a temporary workspace, write a file, and run an external command with `ArgumentList` arguments:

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

To share a baseline git repository across concurrent tests, subclass `GitRepoTemplate<TState>` so the fixture seeds the repository once per session and leases isolated copies or worktrees.

## Key APIs

- `WorkspaceDirectory`: Temporary directory with UTF-8 file helpers (`WriteFile`, `WriteBytes`, `ReadFile`, `Combine`), `KeepOnDispose`, and retry-based recursive cleanup that clears read-only attributes.
- `GitRepoTemplate<TState>`: Abstract `ITestFixture<TState>` that seeds a template repository once per session and leases isolated copies or read-only access.
- `GitTemplateOptions`, `GitSeedContext`, `GitLeaseContext`, `GitWorktreeLease`: Configuration and lease types for git-backed tests.
- `ProcessRunner` and `ProcessResult`: Executes external processes through `ArgumentList` without shell interpolation, with concurrent stdout and stderr capture, environment overrides, and timeout cancellation.

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- NativeAOT: Yes (`IsAotCompatible` and `EnableTrimAnalyzer` enabled).

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [Architecture and Canonical Vocabulary](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/architecture.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
