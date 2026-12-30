using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;
using LiteVerify.Abstractions.Discovery;
using LiteVerify.Abstractions.Execution;
using LiteVerify.Abstractions.Fixtures;
using LiteVerify.Abstractions.Outcomes;
using LiteVerify.Execution;

namespace LiteVerify.Verification;

/// <summary>
///     Verification suite covering <c>FixtureRegistry</c> composition, cycle detection, parallel initialization,
///     disposal error aggregation, root-cause preservation, and <see cref="VerificationRunner" /> lifecycle semantics.
/// </summary>
[Tag("fixtures")]
[Tag("runner")]
public sealed class FixtureRegistryAndRunnerVerification
{
    /// <summary>
    ///     Verifies a composite fixture calling <see cref="IFixtureRegistry.LeaseAsync{TFixture, TState}" />
    ///     inside <see cref="ITestFixture{TState}.InitializeAsync" /> succeeds without deadlocking.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask CompositeFixture_LeasingDependencyDuringInitialize_DoesNotDeadlock(CancellationToken cancellationToken)
    {
        var builder = new LiteVerifyBuilder()
            .RegisterFixture<LeafFixture, string>(() => new LeafFixture("leaf-value"))
            .RegisterFixture<CompositeFixture, string>(registry => new CompositeFixture(registry));

        string? observedState = null;
        builder.AddManifest(new InlineManifest(
        [
            CreateDescriptor("Composite.Test", async ctx =>
            {
                await using var lease = await ctx.Fixtures
                    .LeaseAsync<CompositeFixture, string>(IsolationMode.ReadOnly, ctx.CancellationToken)
                    .ConfigureAwait(false);
                observedState = lease.State;
            }),
        ]));

        await using var runner = builder.Build();
        var reports = await runner.RunAsync(runner.Discover(), cancellationToken: cancellationToken).ConfigureAwait(false);

        Expect.That(reports).HasCount(1);
        Expect.That(reports[0].Outcome is TestOutcome.Passed).IsTrue();
        Expect.That(observedState).IsEqualTo("composite:leaf-value");
    }

    /// <summary>
    ///     Verifies circular fixture dependencies (<c>A -> B -> A</c>) throw <see cref="InvalidOperationException" />
    ///     naming the cycle participants.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask CircularFixtureDependency_ThrowsInvalidOperationNamingCycle(CancellationToken cancellationToken)
    {
        var builder = new LiteVerifyBuilder()
            .RegisterFixture<CycleFixtureA, string>(registry => new CycleFixtureA(registry))
            .RegisterFixture<CycleFixtureB, string>(registry => new CycleFixtureB(registry));

        builder.AddManifest(new InlineManifest(
        [
            CreateDescriptor("Cycle.Test", async ctx =>
            {
                await using var _ = await ctx.Fixtures
                    .LeaseAsync<CycleFixtureA, string>(IsolationMode.ReadOnly, ctx.CancellationToken)
                    .ConfigureAwait(false);
            }),
        ]));

        await using var runner = builder.Build();
        var reports = await runner.RunAsync(runner.Discover(), cancellationToken: cancellationToken).ConfigureAwait(false);

        Expect.That(reports).HasCount(1);
        Expect.That(reports[0].Outcome).IsTypeOf<TestOutcome.Failed>();
        var failed = (TestOutcome.Failed)reports[0].Outcome;
        Expect.That(failed.Message).Contains("Circular fixture dependency");
        Expect.That(failed.Message).Contains(nameof(CycleFixtureA));
        Expect.That(failed.Message).Contains(nameof(CycleFixtureB));
    }

    /// <summary>
    ///     Verifies two independent fixtures initialize concurrently by requiring both to reach a barrier.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask IndependentFixtures_InitializeConcurrently(CancellationToken cancellationToken)
    {
        var firstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var builder = new LiteVerifyBuilder()
            .RegisterFixture<BarrierFixtureOne, string>(() => new BarrierFixtureOne(firstEntered, secondEntered))
            .RegisterFixture<BarrierFixtureTwo, string>(() => new BarrierFixtureTwo(secondEntered, firstEntered));

        builder.AddManifest(new InlineManifest(
        [
            CreateDescriptor("Barrier.First", async ctx =>
            {
                await using var lease = await ctx.Fixtures
                    .LeaseAsync<BarrierFixtureOne, string>(IsolationMode.ReadOnly, ctx.CancellationToken)
                    .ConfigureAwait(false);
                Expect.That(lease.State).IsEqualTo("one");
            }),
            CreateDescriptor("Barrier.Second", async ctx =>
            {
                await using var lease = await ctx.Fixtures
                    .LeaseAsync<BarrierFixtureTwo, string>(IsolationMode.ReadOnly, ctx.CancellationToken)
                    .ConfigureAwait(false);
                Expect.That(lease.State).IsEqualTo("two");
            }),
        ]));

        await using var runner = builder.Build();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));

        var reports = await runner.RunAsync(
            runner.Discover(),
            new RunOptions { MaxConcurrency = 2 },
            cancellationToken: timeoutCts.Token).ConfigureAwait(false);

        Expect.That(reports).HasCount(2);
        Expect.That(reports[0].Outcome is TestOutcome.Passed).IsTrue();
        Expect.That(reports[1].Outcome is TestOutcome.Passed).IsTrue();
    }

    /// <summary>
    ///     Verifies <c>DisposeAsync</c> attempts disposal of every initialized fixture even when multiple fixtures throw,
    ///     and leasing after disposal throws <see cref="ObjectDisposedException" />.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask DisposeAsync_AttemptsAllFixturesAndBlocksSubsequentLease(CancellationToken cancellationToken)
    {
        var disposedLog = new List<string>();
        IFixtureRegistry? capturedRegistry = null;

        var builder = new LiteVerifyBuilder()
            .RegisterFixture<ThrowingDisposeFixtureOne, string>(() => new ThrowingDisposeFixtureOne("f1", disposedLog))
            .RegisterFixture<ThrowingDisposeFixtureTwo, string>(() => new ThrowingDisposeFixtureTwo("f2", disposedLog));

        builder.AddManifest(new InlineManifest(
        [
            CreateDescriptor("Dispose.All", async ctx =>
            {
                capturedRegistry = ctx.Fixtures;
                await using var l1 = await ctx.Fixtures
                    .LeaseAsync<ThrowingDisposeFixtureOne, string>(IsolationMode.ReadOnly, ctx.CancellationToken)
                    .ConfigureAwait(false);
                await using var l2 = await ctx.Fixtures
                    .LeaseAsync<ThrowingDisposeFixtureTwo, string>(IsolationMode.ReadOnly, ctx.CancellationToken)
                    .ConfigureAwait(false);
            }),
        ]));

        var runner = builder.Build();
        _ = await runner.RunAsync(runner.Discover(), cancellationToken: cancellationToken).ConfigureAwait(false);

        var disposeEx = await Expect.ThrowsAsync<AggregateException>(async () =>
        {
            await runner.DisposeAsync().ConfigureAwait(false);
        }).ConfigureAwait(false);

        Expect.That(disposeEx.InnerExceptions).HasCount(2);
        Expect.That(disposedLog).ContainsItem("f1");
        Expect.That(disposedLog).ContainsItem("f2");
        Expect.That(capturedRegistry).IsNotNull();

        await Expect.ThrowsAsync<ObjectDisposedException>(async () =>
        {
            await capturedRegistry!
                .LeaseAsync<ThrowingDisposeFixtureOne, string>(IsolationMode.ReadOnly, cancellationToken)
                .ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    /// <summary>
    ///     Verifies the root-cause <see cref="ITestFixture{TState}.InitializeAsync" /> failure is preserved
    ///     even when fallback disposal also throws.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask InitializeFailure_PreservesRootCauseWhenFallbackDisposeThrows(CancellationToken cancellationToken)
    {
        var builder = new LiteVerifyBuilder()
            .RegisterFixture<FailInitAndDisposeFixture, string>(() => new FailInitAndDisposeFixture());

        builder.AddManifest(new InlineManifest(
        [
            CreateDescriptor("InitFail.Preserve", async ctx =>
            {
                await using var _ = await ctx.Fixtures
                    .LeaseAsync<FailInitAndDisposeFixture, string>(IsolationMode.ReadOnly, ctx.CancellationToken)
                    .ConfigureAwait(false);
            }),
        ]));

        await using var runner = builder.Build();
        var reports = await runner.RunAsync(runner.Discover(), cancellationToken: cancellationToken).ConfigureAwait(false);

        Expect.That(reports).HasCount(1);
        Expect.That(reports[0].Outcome).IsTypeOf<TestOutcome.Failed>();
        var failed = (TestOutcome.Failed)reports[0].Outcome;
        Expect.That(failed.Message).Contains("root-init-failure");
        Expect.That(failed.Exception).IsTypeOf<AggregateException>();
        var aggregate = (AggregateException)failed.Exception!;
        Expect.That(aggregate.InnerExceptions.Any(e => e.Message.Contains("root-init-failure", StringComparison.Ordinal))).IsTrue();
        Expect.That(aggregate.InnerExceptions.Any(e => e.Message.Contains("fallback-dispose-failure", StringComparison.Ordinal))).IsTrue();
    }

    /// <summary>
    ///     Verifies <see cref="VerificationRunner" /> honors <see cref="RunOptions.FailFast" />,
    ///     <see cref="RunOptions.MaxConcurrency" />, idempotent <see cref="VerificationRunner.DisposeAsync" />,
    ///     and throws <see cref="ObjectDisposedException" /> on <see cref="VerificationRunner.RunAsync" /> after disposal.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>Completes when assertions finish.</returns>
    [Test]
    public async ValueTask VerificationRunner_FailFastMaxConcurrencyAndDispose_Work(CancellationToken cancellationToken)
    {
        var active = 0;
        var maxObserved = 0;
        var builder = new LiteVerifyBuilder();
        builder.AddManifest(new InlineManifest(
        [
            CreateDescriptor("FailFast.First", _ =>
            {
                Expect.Fail("intentional failure");
                return ValueTask.CompletedTask;
            }),
            CreateDescriptor("FailFast.Second", _ => ValueTask.CompletedTask),
            CreateDescriptor("FailFast.Third", _ => ValueTask.CompletedTask),
        ]));

        var runner = builder.Build();
        var failFastReports = await runner.RunAsync(
            runner.Discover(),
            new RunOptions { MaxConcurrency = 1, FailFast = true },
            cancellationToken: cancellationToken).ConfigureAwait(false);

        Expect.That(failFastReports).HasCount(3);
        Expect.That(failFastReports[0].Outcome is TestOutcome.Failed).IsTrue();
        Expect.That(failFastReports[1].Outcome is TestOutcome.Skipped).IsTrue();
        Expect.That(failFastReports[2].Outcome is TestOutcome.Skipped).IsTrue();

        var concurrencyBuilder = new LiteVerifyBuilder();
        var descriptors = new List<TestDescriptor>();
        for (var i = 0; i < 6; i++)
        {
            descriptors.Add(CreateDescriptor($"Conc.{i}", async ctx =>
            {
                var current = Interlocked.Increment(ref active);
                int snapshot;
                while (current > (snapshot = Volatile.Read(ref maxObserved)))
                {
                    if (Interlocked.CompareExchange(ref maxObserved, current, snapshot) == snapshot)
                    {
                        break;
                    }
                }

                try
                {
                    await Task.Delay(20, ctx.CancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    Interlocked.Decrement(ref active);
                }
            }));
        }

        concurrencyBuilder.AddManifest(new InlineManifest(descriptors));
        var concurrencyRunner = concurrencyBuilder.Build();
        var concReports = await concurrencyRunner.RunAsync(
            concurrencyRunner.Discover(),
            new RunOptions { MaxConcurrency = 2 },
            cancellationToken: cancellationToken).ConfigureAwait(false);

        Expect.That(concReports).HasCount(6);
        Expect.That(Volatile.Read(ref maxObserved)).IsAtMost(2);

        await concurrencyRunner.DisposeAsync().ConfigureAwait(false);
        await concurrencyRunner.DisposeAsync().ConfigureAwait(false);
        await runner.DisposeAsync().ConfigureAwait(false);

        await Expect.ThrowsAsync<ObjectDisposedException>(async () =>
        {
            await runner.RunAsync(runner.Discover(), cancellationToken: cancellationToken).ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    /// <summary>
    ///     Creates a minimal <see cref="TestDescriptor" /> for in-memory runner verification.
    /// </summary>
    /// <param name="name">Display and identifier name.</param>
    /// <param name="invokeAsync">Delegate invoked for the test.</param>
    /// <returns>The constructed descriptor.</returns>
    private static TestDescriptor CreateDescriptor(string name, Func<TestExecutionContext, ValueTask> invokeAsync)
    {
        return new TestDescriptor
        {
            Id = new TestId($"LiteVerify.Verification.{name}"),
            DisplayName = name,
            Kind = TestKind.Test,
            AssemblyFullName = typeof(FixtureRegistryAndRunnerVerification).Assembly.FullName ?? string.Empty,
            AssemblyName = typeof(FixtureRegistryAndRunnerVerification).Assembly.GetName().Name ?? string.Empty,
            Namespace = "LiteVerify.Verification",
            TypeName = nameof(FixtureRegistryAndRunnerVerification),
            MethodName = name.Replace('.', '_'),
            ParameterTypeFullNames = [],
            ReturnTypeFullName = typeof(ValueTask).FullName ?? "System.Threading.Tasks.ValueTask",
            Location = new SourceLocation("FixtureRegistryAndRunnerVerification.cs", 1, 1),
            InvokeAsync = invokeAsync,
        };
    }

    private sealed class InlineManifest : IVerificationManifest
    {
        public InlineManifest(IReadOnlyList<TestDescriptor> tests)
        {
            Tests = tests;
        }

        public IReadOnlyList<TestDescriptor> Tests { get; }
    }

    private sealed class LeafFixture : ITestFixture<string>
    {
        private readonly string _value;

        public LeafFixture(string value)
        {
            _value = value;
        }

        public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<FixtureLease<string>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new FixtureLease<string>(_value, isolation, static () => ValueTask.CompletedTask));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class CompositeFixture : ITestFixture<string>
    {
        private readonly IFixtureRegistry _registry;
        private string _state = string.Empty;

        public CompositeFixture(IFixtureRegistry registry)
        {
            _registry = registry;
        }

        public async ValueTask InitializeAsync(CancellationToken cancellationToken)
        {
            await using var leaf = await _registry
                .LeaseAsync<LeafFixture, string>(IsolationMode.ReadOnly, cancellationToken)
                .ConfigureAwait(false);
            _state = $"composite:{leaf.State}";
        }

        public ValueTask<FixtureLease<string>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new FixtureLease<string>(_state, isolation, static () => ValueTask.CompletedTask));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class CycleFixtureA : ITestFixture<string>
    {
        private readonly IFixtureRegistry _registry;

        public CycleFixtureA(IFixtureRegistry registry)
        {
            _registry = registry;
        }

        public async ValueTask InitializeAsync(CancellationToken cancellationToken)
        {
            await using var _ = await _registry
                .LeaseAsync<CycleFixtureB, string>(IsolationMode.ReadOnly, cancellationToken)
                .ConfigureAwait(false);
        }

        public ValueTask<FixtureLease<string>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new FixtureLease<string>("a", isolation, static () => ValueTask.CompletedTask));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class CycleFixtureB : ITestFixture<string>
    {
        private readonly IFixtureRegistry _registry;

        public CycleFixtureB(IFixtureRegistry registry)
        {
            _registry = registry;
        }

        public async ValueTask InitializeAsync(CancellationToken cancellationToken)
        {
            await using var _ = await _registry
                .LeaseAsync<CycleFixtureA, string>(IsolationMode.ReadOnly, cancellationToken)
                .ConfigureAwait(false);
        }

        public ValueTask<FixtureLease<string>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new FixtureLease<string>("b", isolation, static () => ValueTask.CompletedTask));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class BarrierFixtureOne : ITestFixture<string>
    {
        private readonly TaskCompletionSource _mine;
        private readonly TaskCompletionSource _other;

        public BarrierFixtureOne(TaskCompletionSource mine, TaskCompletionSource other)
        {
            _mine = mine;
            _other = other;
        }

        public async ValueTask InitializeAsync(CancellationToken cancellationToken)
        {
            _mine.TrySetResult();
            await _other.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        public ValueTask<FixtureLease<string>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new FixtureLease<string>("one", isolation, static () => ValueTask.CompletedTask));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class BarrierFixtureTwo : ITestFixture<string>
    {
        private readonly TaskCompletionSource _mine;
        private readonly TaskCompletionSource _other;

        public BarrierFixtureTwo(TaskCompletionSource mine, TaskCompletionSource other)
        {
            _mine = mine;
            _other = other;
        }

        public async ValueTask InitializeAsync(CancellationToken cancellationToken)
        {
            _mine.TrySetResult();
            await _other.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        public ValueTask<FixtureLease<string>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new FixtureLease<string>("two", isolation, static () => ValueTask.CompletedTask));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class ThrowingDisposeFixtureOne : ITestFixture<string>
    {
        private readonly string _name;
        private readonly List<string> _disposedLog;

        public ThrowingDisposeFixtureOne(string name, List<string> disposedLog)
        {
            _name = name;
            _disposedLog = disposedLog;
        }

        public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<FixtureLease<string>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new FixtureLease<string>(_name, isolation, static () => ValueTask.CompletedTask));

        public ValueTask DisposeAsync()
        {
            lock (_disposedLog)
            {
                _disposedLog.Add(_name);
            }

            throw new InvalidOperationException($"dispose-failed-{_name}");
        }
    }

    private sealed class ThrowingDisposeFixtureTwo : ITestFixture<string>
    {
        private readonly string _name;
        private readonly List<string> _disposedLog;

        public ThrowingDisposeFixtureTwo(string name, List<string> disposedLog)
        {
            _name = name;
            _disposedLog = disposedLog;
        }

        public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<FixtureLease<string>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new FixtureLease<string>(_name, isolation, static () => ValueTask.CompletedTask));

        public ValueTask DisposeAsync()
        {
            lock (_disposedLog)
            {
                _disposedLog.Add(_name);
            }

            throw new InvalidOperationException($"dispose-failed-{_name}");
        }
    }

    private sealed class FailInitAndDisposeFixture : ITestFixture<string>
    {
        public ValueTask InitializeAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("root-init-failure");

        public ValueTask<FixtureLease<string>> LeaseAsync(IsolationMode isolation, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new FixtureLease<string>("never", isolation, static () => ValueTask.CompletedTask));

        public ValueTask DisposeAsync() =>
            throw new InvalidOperationException("fallback-dispose-failure");
    }
}
