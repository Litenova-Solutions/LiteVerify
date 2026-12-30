# Security Policy

LiteVerify is maintained by [LiteNova Solutions](https://www.litenova.solutions). Report undisclosed security vulnerabilities privately through GitHub Security Advisories instead of opening a public issue, discussion, or pull request.

## Supported Versions

| Version | Supported |
| :--- | :--- |
| 0.2.x | Yes |
| 0.1.x | No |

## Reporting a Vulnerability

Open a private report through [GitHub Security Advisories](https://github.com/Litenova-Solutions/LiteVerify/security/advisories/new).

Include the affected package and version, a minimal reproduction, the observed or expected impact, and any suggested mitigation. Do not include production credentials, secrets, or personal data.

## Response Expectations

- Acknowledgement within five working days.
- Assessment of severity, affected packages, and affected versions.
- A fix in the supported release line, a published security advisory, and credit to the reporter unless anonymity is requested.

Coordinate public disclosure with the maintainers. The default disclosure window is 90 days from the report, or earlier once a patched release is published.

## Scope

This policy covers all 17 published NuGet packages built from `src/`: `LiteVerify.Abstractions`, `LiteVerify`, `LiteVerify.SourceGen`, `LiteVerify.TestingPlatform`, `LiteVerify.Extensions.Microsoft.DependencyInjection`, `LiteVerify.Fixtures.Containers`, `LiteVerify.Fixtures.PostgreSql`, `LiteVerify.Fixtures.SqlServer`, `LiteVerify.Fixtures.MySql`, `LiteVerify.Fixtures.Sqlite`, `LiteVerify.Fixtures.RabbitMq`, `LiteVerify.Fixtures.Kafka`, `LiteVerify.Fixtures.Workspace`, `LiteVerify.Fixtures.Roslyn`, `LiteVerify.Snapshots`, `LiteVerify.Theorems.Z3`, and `LiteVerify.Harnesses.LiteBus`. Smoke executables under `smoke/` and verification suites under `tests/` are out of scope unless they expose a defect in a shipped package.
