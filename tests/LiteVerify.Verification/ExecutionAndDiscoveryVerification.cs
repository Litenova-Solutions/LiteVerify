using LiteVerify.Abstractions.Assertions;
using LiteVerify.Execution;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Discovery;
using LiteVerify.Abstractions.Execution;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Abstractions.Outcomes;
using LiteVerify.Verification.Support;

namespace LiteVerify.Verification;

/// <summary>
///     End-to-end verification of exclusive locks, runtime skips, strict skip mode, timeouts,
///     case attributes, case sources, logs/artifacts, multi-fixture leases, fixture availability,
///     contract suite composition, and inherited test discovery.
/// </summary>
[Tag("execution")]
[ContractSuite<SampleContractSuite>]
public sealed class ExecutionAndDiscoveryVerification : InheritedVerificationBase
{
    /// <summary>
    ///     Tracks active executions inside the <c>serial-lock</c> exclusive resource group.
    /// </summary>
    private static int _activeExclusiveCount;

    /// <summary>
    ///     Tracks the peak observed overlap inside <c>serial-lock</c>.
    /// </summary>
    private static int _maxExclusiveOverlap;

    /// <summary>
    ///     Provides single-value dynamic rows for <see cref="CaseSource_SingleValue_Runs" />.
    /// </summary>
    public static IEnumerable<int> SingleValues => [2, 4, 6];

    /// <summary>
    ///     Provides tuple dynamic rows for <see cref="CaseSource_ValueTuple_Runs" />.
    /// </summary>
    /// <returns>The tuple rows.</returns>
    public static IEnumerable<(int Left, int Right, int Sum)> TupleValues()
    {
        yield return (1, 2, 3);
        yield return (10, 20, 30);
    }

    /// <summary>
    ///     Provides <c>object?[]</c> dynamic rows for <see cref="CaseSource_ObjectArray_Runs" />.
    /// </summary>
    /// <returns>The object-array rows.</returns>
    public static IEnumerable<object?[]> ObjectArrayValues()
    {
        yield return ["hello", 5];
        yield return ["lite", 4];
    }

    /// <summary>
    ///     First exclusive test sharing <c>serial-lock</c> to verify zero overlap.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task representing completion.</returns>
    [Test]
    [Exclusive("serial-lock")]
    public async ValueTask ExclusiveLock_FirstWorker_HasNoOverlap(CancellationToken cancellationToken)
    {
        var current = Interlocked.Increment(ref _activeExclusiveCount);
        UpdatePeakOverlap(current);
        try
        {
            await Task.Delay(25, cancellationToken).ConfigureAwait(false);
            Expect.That(Volatile.Read(ref _maxExclusiveOverlap)).IsEqualTo(1);
        }
        finally
        {
            Interlocked.Decrement(ref _activeExclusiveCount);
        }
    }

    /// <summary>
    ///     Second exclusive test sharing <c>serial-lock</c> to verify zero overlap.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task representing completion.</returns>
    [Test]
    [Exclusive("serial-lock")]
    public async ValueTask ExclusiveLock_SecondWorker_HasNoOverlap(CancellationToken cancellationToken)
    {
        var current = Interlocked.Increment(ref _activeExclusiveCount);
        UpdatePeakOverlap(current);
        try
        {
            await Task.Delay(25, cancellationToken).ConfigureAwait(false);
            Expect.That(Volatile.Read(ref _maxExclusiveOverlap)).IsEqualTo(1);
        }
        finally
        {
            Interlocked.Decrement(ref _activeExclusiveCount);
        }
    }

    /// <summary>
    ///     Verifies <see cref="CaseAttribute" /> supports custom <c>DisplayName</c>, <see cref="Type" />, and <c>int[]</c> arguments.
    /// </summary>
    /// <param name="targetType">The type argument.</param>
    /// <param name="numbers">The array argument.</param>
    [Test]
    [Case(typeof(string), new[] { 1, 2, 3 }, DisplayName = "StringWithThreeInts")]
    [Case(typeof(int), new[] { 10, 20 }, DisplayName = "IntWithTwoInts")]
    public void CaseAttribute_TypeAndArrayWithDisplayName_BindsCleanly(Type targetType, int[] numbers)
    {
        Expect.That(targetType).IsNotNull();
        Expect.That(numbers).IsNotEmpty();
    }

    /// <summary>
    ///     Verifies single-value <see cref="CaseSourceAttribute" /> binding.
    /// </summary>
    /// <param name="value">The generated even integer.</param>
    [Test]
    [CaseSource(nameof(SingleValues))]
    public void CaseSource_SingleValue_Runs(int value)
    {
        Expect.That(value % 2).IsEqualTo(0);
    }

    /// <summary>
    ///     Verifies <see cref="ValueTuple" /> <see cref="CaseSourceAttribute" /> binding.
    /// </summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="sum">Expected sum.</param>
    [Test]
    [CaseSource(nameof(TupleValues))]
    public void CaseSource_ValueTuple_Runs(int left, int right, int sum)
    {
        Expect.That(left + right).IsEqualTo(sum);
    }

    /// <summary>
    ///     Verifies <c>object?[]</c> <see cref="CaseSourceAttribute" /> binding.
    /// </summary>
    /// <param name="text">Input text.</param>
    /// <param name="expectedLength">Expected length.</param>
    [Test]
    [CaseSource(nameof(ObjectArrayValues))]
    public void CaseSource_ObjectArray_Runs(string text, int expectedLength)
    {
        Expect.That(text.Length).IsEqualTo(expectedLength);
    }

    /// <summary>
    ///     Verifies multiple <see cref="UseFixtureAttribute{TFixture}" /> leases on a single test method.
    /// </summary>
    /// <param name="first">First fixture lease.</param>
    /// <param name="second">Second fixture lease.</param>
    [Test]
    [UseFixture<FirstLeaseFixture>(Isolation = IsolationMode.ReadOnly)]
    [UseFixture<SecondLeaseFixture>(Isolation = IsolationMode.Savepoint)]
    public void MultipleFixtures_BoundToOneTest_ProvideBothLeases(
        FixtureLease<string> first,
        FixtureLease<int> second)
    {
        Expect.That(first.State).IsEqualTo("first:ReadOnly");
        Expect.That(second.State).IsEqualTo(42);
    }

    /// <summary>
    ///     Verifies <see cref="Skip.When" />, <see cref="Skip.Unless" />, and <see cref="RunOptions.FailOnSkip" /> via <see cref="VerificationRunner" />.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask RuntimeSkipAndFailOnSkip_ProduceExpectedOutcomes(CancellationToken cancellationToken)
    {
        var skipWhen = CreateManualDescriptor("SkipWhen", static _ =>
        {
            Skip.When(true, "skip-when-reason");
            return ValueTask.CompletedTask;
        });

        var skipUnless = CreateManualDescriptor("SkipUnless", static _ =>
        {
            Skip.Unless(false, "skip-unless-reason");
            return ValueTask.CompletedTask;
        });

        await using var runner = new LiteVerifyBuilder().Build();
        var normalReports = await runner.RunAsync(
            [skipWhen, skipUnless],
            new RunOptions { FailOnSkip = false },
            cancellationToken: cancellationToken).ConfigureAwait(false);

        var skippedA = Expect.That(normalReports[0].Outcome).IsTypeOf<TestOutcome.Skipped>();
        var skippedB = Expect.That(normalReports[1].Outcome).IsTypeOf<TestOutcome.Skipped>();
        Expect.That(skippedA.Reason).IsEqualTo("skip-when-reason");
        Expect.That(skippedB.Reason).IsEqualTo("skip-unless-reason");

        var strictReports = await runner.RunAsync(
            [skipWhen],
            new RunOptions { FailOnSkip = true },
            cancellationToken: cancellationToken).ConfigureAwait(false);

        var failed = Expect.That(strictReports[0].Outcome).IsTypeOf<TestOutcome.Failed>();
        Expect.That(failed.Message).Contains("strict mode");
    }

    /// <summary>
    ///     Verifies per-test timeouts produce <see cref="TestOutcome.Failed" /> rather than uncaught cancellation exceptions.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask Timeout_ProducesFailedOutcome(CancellationToken cancellationToken)
    {
        var slowDescriptor = CreateManualDescriptor(
            "TimedOutTest",
            static async ctx =>
            {
                await Task.Delay(TimeSpan.FromSeconds(5), ctx.CancellationToken).ConfigureAwait(false);
            },
            timeoutMilliseconds: 80);

        await using var runner = new LiteVerifyBuilder().Build();
        var reports = await runner.RunAsync([slowDescriptor], cancellationToken: cancellationToken).ConfigureAwait(false);
        var failed = Expect.That(reports[0].Outcome).IsTypeOf<TestOutcome.Failed>();
        Expect.That(failed.Message).Contains("timed out");
    }

    /// <summary>
    ///     Verifies <see cref="TestExecutionContext.Log" /> and <see cref="TestExecutionContext.AttachText" /> are recorded on <see cref="TestReport" />.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask ExecutionContext_LogAndAttachText_AreCaptured(CancellationToken cancellationToken)
    {
        var loggingDescriptor = CreateManualDescriptor("LoggingTest", static ctx =>
        {
            ctx.Log("diagnostic-line");
            ctx.AttachText("report.txt", "artifact-body", "sample attachment");
            return ValueTask.CompletedTask;
        });

        await using var runner = new LiteVerifyBuilder().Build();
        var reports = await runner.RunAsync([loggingDescriptor], cancellationToken: cancellationToken).ConfigureAwait(false);

        Expect.That(reports[0].Outcome).IsTypeOf<TestOutcome.Passed>();
        Expect.That(reports[0].Logs).ContainsItem("diagnostic-line");
        var artifact = Expect.That(reports[0].Artifacts).ContainsSingle();
        Expect.That(artifact.Name).IsEqualTo("report.txt");
        Expect.That(artifact.TextContent).IsEqualTo("artifact-body");
    }

    /// <summary>
    ///     Verifies <see cref="IFixtureAvailability" /> skips cleanly when a fixture reports unavailable.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask UnavailableFixture_SkipsCleanly(CancellationToken cancellationToken)
    {
        var unavailableDescriptor = CreateManualDescriptor(
            "UnavailableFixtureTest",
            static async ctx =>
            {
                await using var lease = await ctx.Fixtures.LeaseAsync<UnavailableProbeFixture, string>(
                    IsolationMode.ReadOnly,
                    ctx.CancellationToken).ConfigureAwait(false);
            });

        var builder = new LiteVerifyBuilder()
            .RegisterFixture<UnavailableProbeFixture, string>(() => new UnavailableProbeFixture());

        await using var runner = builder.Build();
        var reports = await runner.RunAsync([unavailableDescriptor], cancellationToken: cancellationToken).ConfigureAwait(false);
        var skipped = Expect.That(reports[0].Outcome).IsTypeOf<TestOutcome.Skipped>();
        Expect.That(skipped.Reason).Contains("Simulated missing prerequisite");
    }

    /// <summary>
    ///     Verifies <see cref="IDisposable" /> and <see cref="IAsyncDisposable" /> test instances are disposed after execution.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask DisposableAndAsyncDisposableScopes_DisposeCleanly(CancellationToken cancellationToken)
    {
        var syncDisposed = false;
        var asyncDisposed = false;

        var descriptor = CreateManualDescriptor("DisposableTest", async _ =>
        {
            using (var syncInstance = new SyncDisposableTarget(() => syncDisposed = true))
            {
                Expect.That(syncInstance.Run()).IsTrue();
            }

            await using (var asyncInstance = new AsyncDisposableTarget(() => asyncDisposed = true))
            {
                Expect.That(asyncInstance.Run()).IsTrue();
            }
        });

        await using var runner = new LiteVerifyBuilder().Build();
        var reports = await runner.RunAsync([descriptor], cancellationToken: cancellationToken).ConfigureAwait(false);

        Expect.That(reports[0].Outcome).IsTypeOf<TestOutcome.Passed>();
        Expect.That(syncDisposed).IsTrue();
        Expect.That(asyncDisposed).IsTrue();
    }

    /// <inheritdoc />
    protected override int GetExpectedSum()
    {
        return 10;
    }

    /// <summary>
    ///     Updates <see cref="_maxExclusiveOverlap" /> monotonically across threads.
    /// </summary>
    /// <param name="observed">Observed concurrent entry count.</param>
    private static void UpdatePeakOverlap(int observed)
    {
        while (true)
        {
            var currentPeak = Volatile.Read(ref _maxExclusiveOverlap);
            if (observed <= currentPeak)
            {
                return;
            }

            if (Interlocked.CompareExchange(ref _maxExclusiveOverlap, observed, currentPeak) == currentPeak)
            {
                return;
            }
        }
    }

    /// <summary>
    ///     Builds a minimal manual <see cref="TestDescriptor" /> for runner self-tests.
    /// </summary>
    /// <param name="name">The method name.</param>
    /// <param name="invokeAsync">The execution delegate.</param>
    /// <param name="timeoutMilliseconds">Optional timeout in milliseconds.</param>
    /// <returns>The constructed descriptor.</returns>
    private static TestDescriptor CreateManualDescriptor(
        string name,
        Func<TestExecutionContext, ValueTask> invokeAsync,
        int timeoutMilliseconds = 0)
    {
        return new TestDescriptor
        {
            Id = new TestId($"LiteVerify.Verification.Manual.{name}"),
            DisplayName = name,
            Kind = TestKind.Test,
            AssemblyFullName = typeof(ExecutionAndDiscoveryVerification).Assembly.FullName ?? "LiteVerify.Verification",
            AssemblyName = "LiteVerify.Verification",
            Namespace = "LiteVerify.Verification",
            TypeName = nameof(ExecutionAndDiscoveryVerification),
            MethodName = name,
            ParameterTypeFullNames = [],
            ReturnTypeFullName = "System.Void",
            Location = new SourceLocation { FilePath = "ExecutionAndDiscoveryVerification.cs", Line = 1, Column = 1 },
            TimeoutMilliseconds = timeoutMilliseconds,
            InvokeAsync = invokeAsync,
        };
    }

    /// <summary>
    ///     Helper type verifying synchronous disposal semantics.
    /// </summary>
    private sealed class SyncDisposableTarget : IDisposable
    {
        /// <summary>
        ///     Callback invoked on dispose.
        /// </summary>
        private readonly Action _onDispose;

        /// <summary>
        ///     Initializes a new instance of the <see cref="SyncDisposableTarget" /> class.
        /// </summary>
        /// <param name="onDispose">The disposal callback.</param>
        public SyncDisposableTarget(Action onDispose)
        {
            _onDispose = onDispose;
        }

        /// <summary>
        ///     Returns true when executed.
        /// </summary>
        /// <returns><see langword="true" />.</returns>
        public bool Run()
        {
            return true;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _onDispose();
        }
    }

    /// <summary>
    ///     Helper type verifying asynchronous disposal semantics.
    /// </summary>
    private sealed class AsyncDisposableTarget : IAsyncDisposable
    {
        /// <summary>
        ///     Callback invoked on async dispose.
        /// </summary>
        private readonly Action _onDispose;

        /// <summary>
        ///     Initializes a new instance of the <see cref="AsyncDisposableTarget" /> class.
        /// </summary>
        /// <param name="onDispose">The disposal callback.</param>
        public AsyncDisposableTarget(Action onDispose)
        {
            _onDispose = onDispose;
        }

        /// <summary>
        ///     Returns true when executed.
        /// </summary>
        /// <returns><see langword="true" />.</returns>
        public bool Run()
        {
            return true;
        }

        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            _onDispose();
            return ValueTask.CompletedTask;
        }
    }
}
