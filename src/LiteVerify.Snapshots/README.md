# LiteVerify.Snapshots

NativeAOT-compatible golden snapshot verification for LiteVerify with line-ending normalization, canonical sorted-key JSON formatting, unified ASCII diffs, atomic writes, and update mode.

## Installation

```bash
dotnet add package LiteVerify.Snapshots
```

## Quick Start

```csharp
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Snapshots;

public sealed class InvoiceSnapshotVerification
{
    [Test]
    public void RenderReceipt_MatchesGoldenSnapshot()
    {
        var receipt = "Total: 121.00\nVAT: 21.00\n";
        ExpectSnapshot.Matches(receipt);
    }

    [Test]
    public void SerializePayload_MatchesCanonicalJson()
    {
        var json = "{\"b\":2,\"a\":1}";
        ExpectSnapshot.MatchesJson(json);
    }
}
```

Re-run with `--update-snapshots` (or set `LITEVERIFY_UPDATE_SNAPSHOTS=1`) to create or refresh snapshot files.

## Key APIs

- `ExpectSnapshot.Matches(string, string?, SnapshotOptions?, ...)`: Compares normalized text against a stored `.snap` file beside the caller source file (`__snapshots__/` by default), writes `.received` on mismatch, and includes a unified diff in the failure message.
- `ExpectSnapshot.MatchesJson(string, string?, SnapshotOptions?, ...)`: Formats input JSON with indented, ordinal-sorted object keys and compares against a `.json` snapshot.
- `SnapshotOptions`: Configures `DirectoryName`, `SnapshotDirectory`, `Extension`, `NormalizeLineEndings`, and per-call `UpdateSnapshots`.
- `SnapshotSettings`: Exposes global `UpdateOverride` and `IsUpdateEnabled` (`LITEVERIFY_UPDATE_SNAPSHOTS`).

## Compatibility

- Target framework: `.NET 11` (`net11.0`).
- NativeAOT: Yes (`IsAotCompatible` and `EnableTrimAnalyzer` enabled).

## Documentation

- [LiteVerify Repository](https://github.com/Litenova-Solutions/LiteVerify)
- [CLI and Reporting](https://github.com/Litenova-Solutions/LiteVerify/blob/main/docs/cli-and-reporting.md)

MIT License. Created and maintained by [LiteNova Solutions](https://www.litenova.solutions).
