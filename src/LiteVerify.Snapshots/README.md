# LiteVerify.Snapshots

`LiteVerify.Snapshots` provides golden snapshot verification (comparing actual output against stored reference files) for LiteVerify. It normalizes line endings, formats JSON with sorted keys, writes files atomically, prints unified ASCII diffs on mismatch, and supports update mode. Install this package in test projects that assert against committed `.snap` or `.json` files; it targets `.NET 11` (`net11.0`) and supports NativeAOT.

## Installation

Install the package from NuGet:

```bash
dotnet add package LiteVerify.Snapshots
```

## Quick Start

Compare rendered text or JSON strings against snapshot files stored beside the test source file:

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

Pass `--update-snapshots` (or set `LITEVERIFY_UPDATE_SNAPSHOTS=1`) to create or refresh stored snapshot files.

## Key APIs

- `ExpectSnapshot.Matches(string, string?, SnapshotOptions?, ...)`: Compares normalized text against a `.snap` file beside the caller source file (`__snapshots__/` by default), writes a `.received` file on mismatch, and includes a unified diff in the failure message.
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
