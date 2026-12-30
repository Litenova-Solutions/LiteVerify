# AI Use Policy

LiteVerify is a maintainer-owned open-source library published by [LiteNova Solutions](https://www.litenova.solutions). AI tools may assist development, but they do not define architecture, public API, behavior, or release decisions.

## Maintainer Responsibility

- A maintainer is accountable for every merged change.
- Treat AI-generated output as an untrusted draft; read, understand, and verify it against the repository before use.
- Maintainer judgment is required for public API, package boundary, determinism, NativeAOT, and compatibility decisions.
- Compiler analyzers, XML documentation rules, tests, NativeAOT checks, and review requirements apply regardless of which tools the author used.

## Acceptable Assistance

AI tools may assist with repository navigation, draft code, repetitive edits, test cases, documentation review, and design alternatives. The contributor remains responsible for selecting the approach and verifying the result.

Disclose material AI assistance in the pull request when generated code, prose, tests, or design content remains in the submitted diff. Routine completion, formatting, and search assistance do not require individual disclosure.

## Contribution Requirements

AI-assisted contributions must meet the same requirements as any other contribution:

- Follow [AGENTS.md](AGENTS.md), package boundaries, naming conventions, and XML documentation standards.
- Verify all APIs, CLI flags, diagnostics, examples, and behavioral claims against executable code.
- Run the verification commands that cover the changed area and report exact results honestly.
- Review generated code for determinism, NativeAOT compatibility, thread safety, disposal, and failure behavior.
- Confirm that submitted material has acceptable provenance and does not reproduce code or prose under incompatible terms.
- Do not submit secrets, credentials, proprietary consumer code, or personal data.

## Unacceptable Contributions

LiteVerify does not accept:

- Bulk-generated code or prose without line-by-line human review.
- Fabricated APIs, tests, benchmarks, citations, or compatibility claims.
- Generated abstractions that widen public APIs without a concrete LiteVerify requirement.
- Documentation written as a chat transcript, development-session record, or promotional copy.
- Contributions whose author cannot explain the behavior, trade-offs, and verification.

Report policy concerns through the channels listed in [SUPPORT.md](SUPPORT.md) and [SECURITY.md](SECURITY.md).
