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
///     Parses LiteVerify CLI flags (<c>--seed</c>, <c>--filter</c>, <c>--filter-not</c>, <c>--tag</c>,
///     <c>--exclude-tag</c>, <c>--kind</c>, <c>--shard</c>, <c>--max-concurrency</c>, <c>--fail-fast</c>,
///     <c>--fail-on-skip</c>, <c>--slowest</c>, <c>--report-json</c>, and <c>--update-snapshots</c>), registers the
///     native command-line option provider and TRX report provider, invokes any optional platform configurator, and
///     forwards all remaining arguments to Microsoft.Testing.Platform.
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
    /// <exception cref="ArgumentException">
    ///     Thrown when <c>--shard</c> is supplied with an invalid <c>&lt;index&gt;/&lt;total&gt;</c> value.
    /// </exception>
    public static Task<int> RunAsync(string[] args, Action<LiteVerifyBuilder> configure)
    {
        return RunAsync(args, configure, configurePlatform: null);
    }

    /// <summary>
    ///     Builds and runs a Microsoft.Testing.Platform verification application configured by <paramref name="configure" />
    ///     and optional platform extension registration via <paramref name="configurePlatform" />.
    /// </summary>
    /// <param name="args">Command-line arguments passed to the test executable.</param>
    /// <param name="configure">Configures manifests, fixtures, adapters, and run options.</param>
    /// <param name="configurePlatform">
    ///     Optional callback invoked after <c>AddTrxReportProvider()</c> so consumers can register additional
    ///     Microsoft.Testing.Platform extensions such as code coverage or hang dumps.
    /// </param>
    /// <returns>The process exit code (0 on pass, non-zero on failure).</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="args" /> or <paramref name="configure" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <c>--shard</c>, <c>--seed</c>, <c>--max-concurrency</c>, <c>--slowest</c>, <c>--kind</c>, or
    ///     <c>--report-json</c> is supplied with an invalid value.
    /// </exception>
    public static async Task<int> RunAsync(
        string[] args,
        Action<LiteVerifyBuilder> configure,
        Action<ITestApplicationBuilder>? configurePlatform)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(configure);

        var parsed = ExtractLiteVerifyArguments(args);
        var previousUpdateSnapshots = Environment.GetEnvironmentVariable("LITEVERIFY_UPDATE_SNAPSHOTS");

        try
        {
            if (parsed.UpdateSnapshots)
            {
                Environment.SetEnvironmentVariable("LITEVERIFY_UPDATE_SNAPSHOTS", "1");
            }

            var verifyBuilder = new LiteVerifyBuilder();
            configure(verifyBuilder);

            var options = new RunOptions
            {
                MaxConcurrency = parsed.MaxConcurrency ?? verifyBuilder.Options.MaxConcurrency,
                ExplicitSeed = parsed.Seed ?? verifyBuilder.Options.ExplicitSeed,
                FailFast = parsed.FailFast ?? verifyBuilder.Options.FailFast,
                NameFilters = parsed.NameFilters.Count > 0 ? parsed.NameFilters : verifyBuilder.Options.NameFilters,
                ExcludeNameFilters = parsed.ExcludeNameFilters.Count > 0 ? parsed.ExcludeNameFilters : verifyBuilder.Options.ExcludeNameFilters,
                TagFilters = parsed.TagFilters.Count > 0 ? parsed.TagFilters : verifyBuilder.Options.TagFilters,
                ExcludeTagFilters = parsed.ExcludeTagFilters.Count > 0 ? parsed.ExcludeTagFilters : verifyBuilder.Options.ExcludeTagFilters,
                KindFilters = parsed.KindFilters.Count > 0 ? parsed.KindFilters : verifyBuilder.Options.KindFilters,
                ShardIndex = parsed.ShardIndex ?? verifyBuilder.Options.ShardIndex,
                ShardCount = parsed.ShardCount ?? verifyBuilder.Options.ShardCount,
                FailOnSkip = parsed.FailOnSkip ?? verifyBuilder.Options.FailOnSkip,
                SlowestCount = parsed.SlowestCount ?? verifyBuilder.Options.SlowestCount,
                ReportJsonPath = parsed.ReportJsonPath ?? verifyBuilder.Options.ReportJsonPath,
            };

            var appBuilder = await TestApplication.CreateBuilderAsync(parsed.MtpArgs).ConfigureAwait(false);
            appBuilder.CommandLine.AddProvider(() => new LiteVerifyCommandLineOptionsProvider());
            appBuilder.AddTrxReportProvider();
            configurePlatform?.Invoke(appBuilder);
            appBuilder.RegisterTestFramework(
                _ => new MtpCapabilities(),
                (_, _) => new MtpTestFramework(() => verifyBuilder.Build(), options));

            using var app = await appBuilder.BuildAsync().ConfigureAwait(false);
            return await app.RunAsync().ConfigureAwait(false);
        }
        finally
        {
            if (parsed.UpdateSnapshots)
            {
                Environment.SetEnvironmentVariable("LITEVERIFY_UPDATE_SNAPSHOTS", previousUpdateSnapshots);
            }
        }
    }

    /// <summary>
    ///     Parses a <c>--shard</c> specification in 1-based <c>&lt;index&gt;/&lt;total&gt;</c> format.
    /// </summary>
    /// <param name="value">Raw shard option value.</param>
    /// <param name="shardIndex">Parsed 1-based shard index when valid.</param>
    /// <param name="shardCount">Parsed total shard count when valid.</param>
    /// <param name="errorMessage">Validation error message when invalid.</param>
    /// <returns><see langword="true" /> when the shard specification is valid.</returns>
    internal static bool TryParseShard(string value, out int shardIndex, out int shardCount, out string errorMessage)
    {
        shardIndex = 0;
        shardCount = 0;

        if (string.IsNullOrWhiteSpace(value))
        {
            errorMessage = "Invalid --shard value: expected '<index>/<total>' with 1 <= index <= total.";
            return false;
        }

        var slashIndex = value.IndexOf('/', StringComparison.Ordinal);
        if (slashIndex <= 0 || slashIndex >= value.Length - 1 || value.IndexOf('/', slashIndex + 1) >= 0)
        {
            errorMessage = $"Invalid --shard value '{value}': expected '<index>/<total>' with 1 <= index <= total.";
            return false;
        }

        var indexText = value[..slashIndex];
        var countText = value[(slashIndex + 1)..];
        if (!int.TryParse(indexText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedIndex) ||
            !int.TryParse(countText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedCount) ||
            parsedCount < 1 ||
            parsedIndex < 1 ||
            parsedIndex > parsedCount)
        {
            errorMessage = $"Invalid --shard value '{value}': index must be between 1 and total, and total must be at least 1.";
            return false;
        }

        shardIndex = parsedIndex;
        shardCount = parsedCount;
        errorMessage = string.Empty;
        return true;
    }

    /// <summary>
    ///     Strips consumer-agnostic LiteVerify CLI flags before forwarding standard arguments to MTP.
    /// </summary>
    /// <param name="args">Raw CLI arguments.</param>
    /// <returns>The parsed CLI options and forwarded MTP arguments.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <c>--shard</c> is supplied with an invalid <c>&lt;index&gt;/&lt;total&gt;</c> value.
    /// </exception>
    private static ParsedCliArgs ExtractLiteVerifyArguments(string[] args)
    {
        var forwarded = new List<string>(args.Length);
        Seed? explicitSeed = null;
        int? maxConcurrency = null;
        bool? failFast = null;
        bool? failOnSkip = null;
        bool updateSnapshots = false;
        int? shardIndex = null;
        int? shardCount = null;
        int? slowestCount = null;
        string? reportJsonPath = null;
        var nameFilters = new List<string>();
        var excludeNameFilters = new List<string>();
        var tagFilters = new List<string>();
        var excludeTagFilters = new List<string>();
        var kindFilters = new List<TestKind>();

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];

            if (TryReadOptionValue(args, ref i, "--report-json", out var reportJsonValue))
            {
                if (string.IsNullOrWhiteSpace(reportJsonValue))
                {
                    throw new ArgumentException("Invalid --report-json value: destination path must not be empty.", nameof(args));
                }

                reportJsonPath = reportJsonValue;
                continue;
            }

            if (TryReadOptionValue(args, ref i, "--seed", out var seedText))
            {
                if (!Seed.TryParse(seedText, out var seedValue))
                {
                    throw new ArgumentException($"Invalid --seed value '{seedText}': expected a valid seed.", nameof(args));
                }

                explicitSeed = seedValue;
                continue;
            }

            if (TryReadOptionValue(args, ref i, "--max-concurrency", out var maxConcurrencyText))
            {
                if (!int.TryParse(maxConcurrencyText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) || parsed <= 0)
                {
                    throw new ArgumentException($"Invalid --max-concurrency value '{maxConcurrencyText}': expected a positive integer.", nameof(args));
                }

                maxConcurrency = parsed;
                continue;
            }

            if (TryReadOptionValue(args, ref i, "--slowest", out var slowestText))
            {
                if (!int.TryParse(slowestText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) || parsed <= 0)
                {
                    throw new ArgumentException($"Invalid --slowest value '{slowestText}': expected a positive integer.", nameof(args));
                }

                slowestCount = parsed;
                continue;
            }

            if (TryReadOptionValue(args, ref i, "--filter-not", out var excludeFilterValue))
            {
                excludeNameFilters.Add(excludeFilterValue);
                continue;
            }

            if (TryReadOptionValue(args, ref i, "--filter", out var filterValue))
            {
                nameFilters.Add(filterValue);
                continue;
            }

            if (TryReadOptionValue(args, ref i, "--exclude-tag", out var excludeTagValue))
            {
                excludeTagFilters.Add(excludeTagValue);
                continue;
            }

            if (TryReadOptionValue(args, ref i, "--tag", out var tagValue))
            {
                tagFilters.Add(tagValue);
                continue;
            }

            if (TryReadOptionValue(args, ref i, "--kind", out var kindText))
            {
                if (!Enum.TryParse<TestKind>(kindText, ignoreCase: true, out var kind) || !Enum.IsDefined(kind))
                {
                    throw new ArgumentException(
                        $"Invalid --kind value '{kindText}': expected Test, Property, Simulation, or Theorem.",
                        nameof(args));
                }

                kindFilters.Add(kind);
                continue;
            }

            if (TryReadOptionValue(args, ref i, "--shard", out var shardText))
            {
                if (!TryParseShard(shardText, out var parsedIndex, out var parsedCount, out var error))
                {
                    throw new ArgumentException(error, nameof(args));
                }

                shardIndex = parsedIndex;
                shardCount = parsedCount;
                continue;
            }

            if (string.Equals(arg, "--fail-fast", StringComparison.OrdinalIgnoreCase))
            {
                failFast = true;
                continue;
            }

            if (string.Equals(arg, "--fail-on-skip", StringComparison.OrdinalIgnoreCase))
            {
                failOnSkip = true;
                continue;
            }

            if (string.Equals(arg, "--update-snapshots", StringComparison.OrdinalIgnoreCase))
            {
                updateSnapshots = true;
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
            FailOnSkip = failOnSkip,
            UpdateSnapshots = updateSnapshots,
            ShardIndex = shardIndex,
            ShardCount = shardCount,
            SlowestCount = slowestCount,
            ReportJsonPath = reportJsonPath,
            NameFilters = nameFilters,
            ExcludeNameFilters = excludeNameFilters,
            TagFilters = tagFilters,
            ExcludeTagFilters = excludeTagFilters,
            KindFilters = kindFilters,
        };
    }

    /// <summary>
    ///     Reads the value of a CLI flag supporting both <c>--flag value</c> and <c>--flag=value</c> syntax.
    /// </summary>
    /// <param name="args">Raw CLI arguments.</param>
    /// <param name="index">Current index in <paramref name="args" />; incremented when consuming a separate value argument.</param>
    /// <param name="optionName">Flag name including leading <c>--</c>.</param>
    /// <param name="value">Extracted option value.</param>
    /// <returns><see langword="true" /> when the argument matched <paramref name="optionName" /> and yielded a value.</returns>
    private static bool TryReadOptionValue(string[] args, ref int index, string optionName, out string value)
    {
        var arg = args[index];
        if (string.Equals(arg, optionName, StringComparison.OrdinalIgnoreCase) && index + 1 < args.Length)
        {
            value = args[++index];
            return true;
        }

        if (arg.Length > optionName.Length &&
            arg.StartsWith(optionName, StringComparison.OrdinalIgnoreCase) &&
            arg[optionName.Length] == '=')
        {
            value = arg[(optionName.Length + 1)..];
            return true;
        }

        value = string.Empty;
        return false;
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
        ///     Optional fail-on-skip override.
        /// </summary>
        public bool? FailOnSkip { get; init; }

        /// <summary>
        ///     Whether snapshot baseline updates were requested via <c>--update-snapshots</c>.
        /// </summary>
        public bool UpdateSnapshots { get; init; }

        /// <summary>
        ///     Optional 1-based shard index.
        /// </summary>
        public int? ShardIndex { get; init; }

        /// <summary>
        ///     Optional total shard count.
        /// </summary>
        public int? ShardCount { get; init; }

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
        ///     Collected <c>--filter-not</c> exclusion patterns.
        /// </summary>
        public required List<string> ExcludeNameFilters { get; init; }

        /// <summary>
        ///     Collected <c>--tag</c> filters.
        /// </summary>
        public required List<string> TagFilters { get; init; }

        /// <summary>
        ///     Collected <c>--exclude-tag</c> exclusion filters.
        /// </summary>
        public required List<string> ExcludeTagFilters { get; init; }

        /// <summary>
        ///     Collected <c>--kind</c> filters.
        /// </summary>
        public required List<TestKind> KindFilters { get; init; }
    }
}
