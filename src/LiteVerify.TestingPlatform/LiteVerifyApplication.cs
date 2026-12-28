using System.Globalization;
using LiteVerify.Abstractions.Determinism;
using LiteVerify.Abstractions.Discovery;
using LiteVerify.Execution;
using Microsoft.Testing.Extensions;
using Microsoft.Testing.Platform.Builder;

namespace LiteVerify.TestingPlatform;

/// <summary>
///     Entry point hosting a LiteVerify verification executable on Microsoft.Testing.Platform.
/// </summary>
/// <remarks>
///     Parses LiteVerify CLI flags (<c>--seed</c>, <c>--filter</c>, <c>--tag</c>, <c>--kind</c>,
///     <c>--max-concurrency</c>, <c>--fail-fast</c>, <c>--slowest</c>, and <c>--report-json</c>), registers the
///     native TRX report provider, and forwards all remaining arguments to Microsoft.Testing.Platform.
/// </remarks>
/// <example>
///     <code>
/// return await LiteVerifyApplication.RunAsync(args, builder =>
/// {
///     builder.AddGeneratedManifest();
/// });
///     </code>
/// </example>
public static class LiteVerifyApplication
{
    /// <summary>
    ///     Builds and runs a Microsoft.Testing.Platform verification application configured by <paramref name="configure" />.
    /// </summary>
    /// <param name="args">Command-line arguments passed to the test executable.</param>
    /// <param name="configure">Configures manifests, fixtures, adapters, and run options.</param>
    /// <returns>The process exit code (0 on pass, non-zero on failure).</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="args" /> or <paramref name="configure" /> is <see langword="null" />.
    /// </exception>
    public static async Task<int> RunAsync(string[] args, Action<LiteVerifyBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(configure);

        var parsed = ExtractLiteVerifyArguments(args);

        var verifyBuilder = new LiteVerifyBuilder();
        configure(verifyBuilder);

        var options = new RunOptions
        {
            MaxConcurrency = parsed.MaxConcurrency ?? verifyBuilder.Options.MaxConcurrency,
            ExplicitSeed = parsed.Seed ?? verifyBuilder.Options.ExplicitSeed,
            FailFast = parsed.FailFast ?? verifyBuilder.Options.FailFast,
            NameFilters = parsed.NameFilters.Count > 0 ? parsed.NameFilters : verifyBuilder.Options.NameFilters,
            TagFilters = parsed.TagFilters.Count > 0 ? parsed.TagFilters : verifyBuilder.Options.TagFilters,
            KindFilters = parsed.KindFilters.Count > 0 ? parsed.KindFilters : verifyBuilder.Options.KindFilters,
            SlowestCount = parsed.SlowestCount ?? verifyBuilder.Options.SlowestCount,
            ReportJsonPath = parsed.ReportJsonPath ?? verifyBuilder.Options.ReportJsonPath,
        };

        var appBuilder = await TestApplication.CreateBuilderAsync(parsed.MtpArgs).ConfigureAwait(false);
        appBuilder.AddTrxReportProvider();
        appBuilder.RegisterTestFramework(
            _ => new MtpCapabilities(),
            (_, _) => new MtpTestFramework(() => verifyBuilder.Build(), options));

        using var app = await appBuilder.BuildAsync().ConfigureAwait(false);
        return await app.RunAsync().ConfigureAwait(false);
    }

    /// <summary>
    ///     Strips consumer-agnostic LiteVerify CLI flags (<c>--seed</c>, <c>--max-concurrency</c>, <c>--fail-fast</c>,
    ///     <c>--filter</c>, <c>--tag</c>, <c>--kind</c>, <c>--slowest</c>, <c>--report-json</c>) before forwarding
    ///     standard arguments to MTP.
    /// </summary>
    /// <param name="args">Raw CLI arguments.</param>
    /// <returns>The parsed CLI options and forwarded MTP arguments.</returns>
    private static ParsedCliArgs ExtractLiteVerifyArguments(string[] args)
    {
        var forwarded = new List<string>(args.Length);
        Seed? explicitSeed = null;
        int? maxConcurrency = null;
        bool? failFast = null;
        int? slowestCount = null;
        string? reportJsonPath = null;
        var nameFilters = new List<string>();
        var tagFilters = new List<string>();
        var kindFilters = new List<TestKind>();

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (string.Equals(arg, "--report-json", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                reportJsonPath = args[++i];
                continue;
            }

            if (arg.StartsWith("--report-json=", StringComparison.OrdinalIgnoreCase))
            {
                var value = arg["--report-json=".Length..];
                if (!string.IsNullOrWhiteSpace(value))
                {
                    reportJsonPath = value;
                }

                continue;
            }

            if (string.Equals(arg, "--seed", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                if (Seed.TryParse(args[++i], out var seedValue))
                {
                    explicitSeed = seedValue;
                }

                continue;
            }

            if (string.Equals(arg, "--max-concurrency", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                if (int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed > 0)
                {
                    maxConcurrency = parsed;
                }

                continue;
            }

            if (string.Equals(arg, "--slowest", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                if (int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed > 0)
                {
                    slowestCount = parsed;
                }

                continue;
            }

            if (string.Equals(arg, "--filter", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                nameFilters.Add(args[++i]);
                continue;
            }

            if (string.Equals(arg, "--tag", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                tagFilters.Add(args[++i]);
                continue;
            }

            if (string.Equals(arg, "--kind", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                if (Enum.TryParse<TestKind>(args[++i], ignoreCase: true, out var kind))
                {
                    kindFilters.Add(kind);
                }

                continue;
            }

            if (string.Equals(arg, "--fail-fast", StringComparison.OrdinalIgnoreCase))
            {
                failFast = true;
                continue;
            }

            forwarded.Add(arg);
        }

        return new ParsedCliArgs
        {
            MtpArgs = [.. forwarded],
            Seed = explicitSeed,
            MaxConcurrency = maxConcurrency,
            FailFast = failFast,
            SlowestCount = slowestCount,
            ReportJsonPath = reportJsonPath,
            NameFilters = nameFilters,
            TagFilters = tagFilters,
            KindFilters = kindFilters,
        };
    }

    /// <summary>
    ///     Parsed CLI argument carrier separating LiteVerify flags from MTP arguments.
    /// </summary>
    private sealed class ParsedCliArgs
    {
        /// <summary>
        ///     Arguments forwarded to MTP.
        /// </summary>
        public required string[] MtpArgs { get; init; }

        /// <summary>
        ///     Optional seed override.
        /// </summary>
        public Seed? Seed { get; init; }

        /// <summary>
        ///     Optional concurrency override.
        /// </summary>
        public int? MaxConcurrency { get; init; }

        /// <summary>
        ///     Optional fail-fast override.
        /// </summary>
        public bool? FailFast { get; init; }

        /// <summary>
        ///     Optional slowest-test report count.
        /// </summary>
        public int? SlowestCount { get; init; }

        /// <summary>
        ///     Optional structured JSON report destination path.
        /// </summary>
        public string? ReportJsonPath { get; init; }

        /// <summary>
        ///     Collected <c>--filter</c> patterns.
        /// </summary>
        public required List<string> NameFilters { get; init; }

        /// <summary>
        ///     Collected <c>--tag</c> filters.
        /// </summary>
        public required List<string> TagFilters { get; init; }

        /// <summary>
        ///     Collected <c>--kind</c> filters.
        /// </summary>
        public required List<TestKind> KindFilters { get; init; }
    }
}
