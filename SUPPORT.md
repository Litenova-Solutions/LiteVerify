# Support

LiteVerify is maintained by [LiteNova Solutions](https://www.litenova.solutions). Read [README.md](README.md) and [docs/README.md](docs/README.md) before opening a request, and search existing issues to avoid duplicates.

## Channels

| Need | Channel |
| :--- | :--- |
| Usage questions and architecture discussions | [GitHub Discussions](https://github.com/Litenova-Solutions/LiteVerify/discussions) |
| Bug reports in a package, analyzer, or adapter | [Bug Report form](https://github.com/Litenova-Solutions/LiteVerify/issues/new?template=bug_report.yml) |
| Feature proposals and API improvements | [Feature Request form](https://github.com/Litenova-Solutions/LiteVerify/issues/new?template=feature_request.yml) |
| Undisclosed security vulnerabilities | [SECURITY.md](SECURITY.md) (private reporting only) |

## Required Details

Include these details with bug reports and troubleshooting requests:

- Affected LiteVerify package names and versions.
- `.NET` SDK version (`dotnet --version`), operating system, and whether the issue occurs under JIT, `PublishAot=true`, or both.
- Exact failing `--seed` value and shrunk trace for `[Property]` or `[Simulation]` defects.
- PostgreSQL 18, SQLite, LiteBus, or `libz3` version when reporting an adapter issue.
- A minimal reproducible example and the full compiler or runner output.
