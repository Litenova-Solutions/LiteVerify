# AI Use Policy

LiteVerify is a maintainer-owned open-source library published by [LiteNova Solutions](https://www.litenova.solutions). AI tools may assist development, but they do not define the architecture, public API, behavior, or release decisions.

## Maintainer Responsibility

- A maintainer is accountable for every merged change.
- AI-generated output is treated as an untrusted draft and must be read, understood, and verified against the repository before use.
- Public API, package boundary, determinism, NativeAOT, and compatibility decisions require maintainer judgment.
- Compiler analyzers, XML documentation rules, tests, NativeAOT checks, and review requirements apply regardless of which tools assisted the author.

## Acceptable Assistance

AI tools may assist with repository navigation, draft code, repetitive edits, test cases, documentation review, and design alternatives. The contributor remains responsible for selecting the approach and verifying the result.

Material AI assistance must be disclosed in the pull request when generated code, prose, tests, or design content remains in the submitted diff. Routine completion, formatting, and search assistance do not require individual disclosure.

## Contribution Requirements

AI-assisted contributions must meet the same requirements as any other contribution:

- Follow [AGENTS.md](AGENTS.md), package boundaries, naming conventions, and XML documentation standards.
- Verify all APIs, CLI flags, diagnostics, examples, and behavioral claims against executable code.
- Run the verification commands covering the changed area and report exact results honestly.
- Review generated code for determinism, NativeAOT compatibility, thread safety, disposal, and failure behavior.
- Confirm that submitted material has acceptable provenance and does not reproduce code or prose under incompatible terms.
- Never submit secrets, credentials, proprietary consumer code, or personal data.

## Unacceptable Contributions

LiteVerify does not accept:

- Bulk-generated code or prose that has not received line-by-line human review.
- Fabricated APIs, tests, benchmarks, citations, or compatibility claims.
- Generated abstractions that widen public APIs without a concrete LiteVerify requirement.
- Documentation written as a chat transcript, development-session record, or promotional copy.
- Contributions whose author cannot explain the behavior, trade-offs, and verification.

Report policy concerns through the channels listed in [SUPPORT.md](SUPPORT.md) and [SECURITY.md](SECURITY.md).
