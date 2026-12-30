# Contributing to LiteVerify

Thank you for helping improve LiteVerify. Read [AGENTS.md](AGENTS.md) and [docs/architecture.md](docs/architecture.md) before changing a public contract or adding a package dependency.

## Development Workflow

1. Fork the repository and create a focused branch from `main`.
2. Make the smallest coherent change that implements and verifies the behavior.
3. Keep package boundaries intact (`LiteVerify.Abstractions` carries zero NuGet dependencies, and optional fixtures, solvers, and harnesses stay decoupled from core packages).
4. Add or update tests, public API tracking (`PublicAPI.Unshipped.txt`), and XML documentation for every changed exposed type and member under `src/`, following the rules in [AGENTS.md](AGENTS.md).
5. Update relevant documentation under `docs/` and record user-visible changes in [CHANGELOG.md](CHANGELOG.md) when preparing a release.
6. Run the verification suite before opening a pull request.

## Local Verification

Prerequisites: `.NET 11` SDK (`11.0.101` or later matching [global.json](global.json)), `libz3` for `LiteVerify.Theorems.Z3` (`sudo apt install libz3-dev` on Ubuntu/Debian or `brew install z3` on macOS), `clang` and `zlib1g-dev` for Linux NativeAOT publishing, and Docker (or external server URLs such as `LITEVERIFY_POSTGRES_URL`) for container fixture verification.

```bash
dotnet build LiteVerify.slnx -c Release
dotnet format LiteVerify.slnx --verify-no-changes --no-restore
dotnet run --project tests/LiteVerify.Analyzers.Verify/LiteVerify.Analyzers.Verify.csproj -c Release --no-build
dotnet run --project tests/LiteVerify.Verification/LiteVerify.Verification.csproj -c Release --no-build
dotnet run --project smoke/LiteVerify.Smoke/LiteVerify.Smoke.csproj -c Release --no-build
dotnet run --project smoke/LiteVerify.Smoke.Sqlite/LiteVerify.Smoke.Sqlite.csproj -c Release --no-build
dotnet run --project smoke/LiteVerify.Smoke.LiteBus/LiteVerify.Smoke.LiteBus.csproj -c Release --no-build
dotnet run --project smoke/LiteVerify.Smoke.PostgreSql/LiteVerify.Smoke.PostgreSql.csproj -c Release --no-build -- --fail-on-skip
dotnet run --project smoke/LiteVerify.Smoke.Containers/LiteVerify.Smoke.Containers.csproj -c Release --no-build -- --fail-on-skip
dotnet publish smoke/LiteVerify.Smoke/LiteVerify.Smoke.csproj -c Release -p:SmokeAot=true
dotnet publish smoke/LiteVerify.Smoke.Sqlite/LiteVerify.Smoke.Sqlite.csproj -c Release -p:SmokeAot=true
./scripts/verify-packages.sh
```

## Pull Requests

Keep one cohesive change per pull request. Do not include secrets, credentials, or proprietary consumer code in issues, commits, or test fixtures.

Contributions that use generative AI tools must follow [AI_POLICY.md](AI_POLICY.md).

Report bugs or propose enhancements using the issue forms in [.github/ISSUE_TEMPLATE/](.github/ISSUE_TEMPLATE/).

## Releases

CI (`.github/workflows/ci.yml`) validates formatting, builds, analyzers, managed suites (Linux, Windows, and macOS), NativeAOT binaries, container fixtures, and packed NuGet packages on pushes and pull requests targeting `main`. Pushing a semantic version tag (`v0.2.0`, `v0.2.0-preview.1`) runs `.github/workflows/release.yml`, which checks that `CHANGELOG.md` includes a matching section, verifies CI succeeded on the tagged commit, signs and packs all 17 NuGet packages, publishes them to NuGet.org and GitHub Packages, and creates the GitHub Release.
