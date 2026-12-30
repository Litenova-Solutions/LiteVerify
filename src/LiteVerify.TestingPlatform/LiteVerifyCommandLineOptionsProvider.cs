using System.Globalization;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Discovery;
using Microsoft.Testing.Platform.CommandLine;
using Microsoft.Testing.Platform.Extensions;
using Microsoft.Testing.Platform.Extensions.CommandLine;

namespace LiteVerify.TestingPlatform;

/// <summary>
///     Advertises and validates LiteVerify command-line options for Microsoft.Testing.Platform <c>--help</c> output.
/// </summary>
internal sealed class LiteVerifyCommandLineOptionsProvider : ICommandLineOptionsProvider
{
    /// <summary>
    ///     Command-line options exposed by LiteVerify.
    /// </summary>
    private static readonly CommandLineOption[] Options =
    [
        new("seed", "Explicit root seed for deterministic property and simulation replay.", ArgumentArity.ExactlyOne, isHidden: false),
        new("max-concurrency", "Maximum number of verification items allowed to execute concurrently.", ArgumentArity.ExactlyOne, isHidden: false),
        new("fail-fast", "Stop scheduling new verification items after the first failure.", ArgumentArity.Zero, isHidden: false),
        new("filter", "Case-insensitive substring or '*' wildcard pattern selecting tests.", ArgumentArity.OneOrMore, isHidden: false),
        new("filter-not", "Case-insensitive substring or '*' wildcard pattern excluding tests.", ArgumentArity.OneOrMore, isHidden: false),
        new("tag", "Classification tag required on executed tests.", ArgumentArity.OneOrMore, isHidden: false),
        new("exclude-tag", "Classification tag excluded from execution.", ArgumentArity.OneOrMore, isHidden: false),
        new("kind", "Verification primitive kind to execute (Test, Property, Simulation, Theorem).", ArgumentArity.OneOrMore, isHidden: false),
        new("shard", "Deterministic partition selector in <index>/<total> format (1-based index).", ArgumentArity.ExactlyOne, isHidden: false),
        new("fail-on-skip", "Treat skipped tests as failures for strict CI runs.", ArgumentArity.Zero, isHidden: false),
        new("slowest", "Number of slowest tests to print at session end.", ArgumentArity.ExactlyOne, isHidden: false),
        new("report-json", "Destination path for the structured NativeAOT JSON report.", ArgumentArity.ExactlyOne, isHidden: false),
        new("update-snapshots", "Set LITEVERIFY_UPDATE_SNAPSHOTS=1 to update snapshot baselines.", ArgumentArity.Zero, isHidden: false),
    ];

    /// <inheritdoc />
    public string Uid => "LiteNova.LiteVerify.CommandLine";

    /// <inheritdoc />
    public string Version => MtpTestFramework.FrameworkVersion;

    /// <inheritdoc />
    public string DisplayName => "LiteVerify Command Line Options";

    /// <inheritdoc />
    public string Description => "Execution, filtering, sharding, reporting, and snapshot options for LiteVerify.";

    /// <inheritdoc />
    public Task<bool> IsEnabledAsync()
    {
        return Task.FromResult(true);
    }

    /// <inheritdoc />
    public IReadOnlyCollection<CommandLineOption> GetCommandLineOptions()
    {
        return Options;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="commandOption" /> or <paramref name="arguments" /> is <see langword="null" />.
    /// </exception>
    public Task<ValidationResult> ValidateOptionArgumentsAsync(CommandLineOption commandOption, string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(commandOption);
        ArgumentNullException.ThrowIfNull(arguments);

        if (string.Equals(commandOption.Name, "shard", StringComparison.OrdinalIgnoreCase) &&
            arguments.Length == 1 &&
            !LiteVerifyApplication.TryParseShard(arguments[0], out _, out _, out var error))
        {
            return ValidationResult.InvalidTask(error);
        }

        if (string.Equals(commandOption.Name, "seed", StringComparison.OrdinalIgnoreCase) &&
            arguments.Length == 1 &&
            !Seed.TryParse(arguments[0], out _))
        {
            return ValidationResult.InvalidTask($"Invalid --seed value '{arguments[0]}': expected a valid seed.");
        }

        if (string.Equals(commandOption.Name, "max-concurrency", StringComparison.OrdinalIgnoreCase) &&
            arguments.Length == 1 &&
            (!int.TryParse(arguments[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var maxConcurrency) || maxConcurrency <= 0))
        {
            return ValidationResult.InvalidTask($"Invalid --max-concurrency value '{arguments[0]}': expected a positive integer.");
        }

        if (string.Equals(commandOption.Name, "slowest", StringComparison.OrdinalIgnoreCase) &&
            arguments.Length == 1 &&
            (!int.TryParse(arguments[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var slowest) || slowest <= 0))
        {
            return ValidationResult.InvalidTask($"Invalid --slowest value '{arguments[0]}': expected a positive integer.");
        }

        if (string.Equals(commandOption.Name, "report-json", StringComparison.OrdinalIgnoreCase) &&
            arguments.Length == 1 &&
            string.IsNullOrWhiteSpace(arguments[0]))
        {
            return ValidationResult.InvalidTask("Invalid --report-json value: destination path must not be empty.");
        }

        if (string.Equals(commandOption.Name, "kind", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var arg in arguments)
            {
                if (!Enum.TryParse<TestKind>(arg, ignoreCase: true, out var kind) || !Enum.IsDefined(kind))
                {
                    return ValidationResult.InvalidTask(
                        $"Invalid --kind value '{arg}': expected Test, Property, Simulation, or Theorem.");
                }
            }
        }

        return ValidationResult.ValidTask;
    }

    /// <inheritdoc />
    public Task<ValidationResult> ValidateCommandLineOptionsAsync(ICommandLineOptions commandLineOptions)
    {
        return ValidationResult.ValidTask;
    }
}
