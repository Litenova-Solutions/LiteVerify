using System.Text.Json;
using System.Text.RegularExpressions;
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;

namespace LiteVerify.Verification;

/// <summary>
///     End-to-end verification of all LiteVerify assertion APIs and extension methods.
/// </summary>
[Tag("assertions")]
public sealed class AssertionsVerification
{
    /// <summary>
    ///     Verifies primitive, comparison, equality, comparer, reference, type, and predicate assertions on <see cref="Expect.That{TValue}" />.
    /// </summary>
    [Test]
    public void ExpectThat_PrimitivesAndCoreChecks_Pass()
    {
        var tokenA = new object();
        var tokenB = new object();
        string? nullText = null;
        object boxedDerived = new InvalidOperationException("sample");
        var id = Guid.NewGuid();
        var timestamp = new DateTimeOffset(2026, 5, 1, 12, 0, 0, TimeSpan.Zero);
        var duration = TimeSpan.FromSeconds(30);

        var isEnabled = Environment.ProcessorCount > 0;
        var isImpossible = Environment.ProcessorCount < 0;
        var answer = 21 * 2;
        var large = 50L * 2L;
        var amount = 6.17m * 2m;
        var letter = (char)('a' + 25);
        var idCopy = Guid.Parse(id.ToString("D"));
        var later = timestamp.AddSeconds(5);

        Expect.That(isEnabled).IsTrue();
        Expect.That(isImpossible).IsFalse();
        Expect.That(answer).IsEqualTo(42);
        Expect.That(answer).IsNotEqualTo(7);
        Expect.That(answer).IsGreaterThan(10);
        Expect.That(answer).IsAtLeast(42);
        Expect.That(answer).IsLessThan(100);
        Expect.That(answer).IsAtMost(42);
        Expect.That(large).IsEqualTo(100L);
        Expect.That(3.5).IsGreaterThan(3.0);
        Expect.That(amount).IsEqualTo(12.34m);
        Expect.That(letter).IsEqualTo('z');
        Expect.That(idCopy).IsEqualTo(id);
        Expect.That(later).IsAtLeast(timestamp);
        Expect.That(duration).IsLessThan(TimeSpan.FromMinutes(1));
        Expect.That("LiteVerify").IsEqualTo("liteverify", StringComparer.OrdinalIgnoreCase);
        Expect.That("LiteVerify").Contains("Verify");
        Expect.That(nullText).IsNull();
        Expect.That("value").IsNotNull();
        Expect.That(tokenA).IsSameAs(tokenA);
        Expect.That(tokenA).IsNotSameAs(tokenB);

        var exact = Expect.That(boxedDerived).IsTypeOf<InvalidOperationException>();
        var assignable = Expect.That(boxedDerived).IsAssignableTo<Exception>();
        Expect.That(exact).IsSameAs(assignable);
        Expect.That(16).Satisfies(static x => x % 4 == 0);
    }

    /// <summary>
    ///     Verifies <see cref="Expect.Throws{TException}" /> and <see cref="Expect.DoesNotThrow" /> including failure paths.
    /// </summary>
    [Test]
    public void ExpectThrowsAndDoesNotThrow_SyncOverloads_BehaveCorrectly()
    {
        var thrown = Expect.Throws<InvalidOperationException>(() => throw new InvalidOperationException("boom"));
        Expect.That(thrown.Message).IsEqualTo("boom");

        Expect.DoesNotThrow(static () => { _ = 1 + 1; });

        var wrongType = Expect.Throws<AssertionException>(static () =>
            Expect.Throws<InvalidOperationException>(static () => throw new ArgumentException("wrong")));
        Expect.That(wrongType.Message).Contains("different exception type");

        var missingException = Expect.Throws<AssertionException>(static () =>
            Expect.Throws<InvalidOperationException>(static () => { }));
        Expect.That(missingException.Message).Contains("Expected an exception");

        var unexpectedException = Expect.Throws<AssertionException>(static () =>
            Expect.DoesNotThrow(static () => throw new InvalidOperationException("oops")));
        Expect.That(unexpectedException.Message).Contains("Expected no exception");
    }

    /// <summary>
    ///     Verifies <see cref="Expect.ThrowsAsync{TException}(Func{Task}, string)" />,
    ///     <see cref="Expect.ThrowsAsync{TException}(Func{ValueTask}, string)" />, and both
    ///     <c>DoesNotThrowAsync</c> overloads.
    /// </summary>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask ExpectThrowsAsyncAndDoesNotThrowAsync_TaskAndValueTask_BehaveCorrectly()
    {
        var fromTask = await Expect.ThrowsAsync<InvalidOperationException>(
            static async () =>
            {
                await Task.Yield();
                throw new InvalidOperationException("task-boom");
            });
        Expect.That(fromTask.Message).IsEqualTo("task-boom");

        Func<ValueTask> throwingValueTask = static async () =>
        {
            await Task.Yield();
            throw new ArgumentException("vt-boom");
        };

        var fromValueTask = await Expect.ThrowsAsync<ArgumentException>(throwingValueTask);
        Expect.That(fromValueTask.Message).IsEqualTo("vt-boom");

        await Expect.DoesNotThrowAsync(static () => Task.CompletedTask);

        Func<ValueTask> okValueTask = static () => ValueTask.CompletedTask;
        await Expect.DoesNotThrowAsync(okValueTask);
    }

    /// <summary>
    ///     Verifies <see cref="Expect.CollectAsync{TItem}" /> and <see cref="Expect.StreamEqualsAsync{TItem}" />.
    /// </summary>
    /// <param name="cancellationToken">Cancels enumeration.</param>
    /// <returns>A task representing completion.</returns>
    [Test]
    public async ValueTask ExpectStreams_CollectAndEquals_Pass(CancellationToken cancellationToken)
    {
        var items = await Expect.CollectAsync(GenerateSequenceAsync(cancellationToken), cancellationToken);
        Expect.That(items).SequenceEqual([1, 2, 3]);

        await Expect.StreamEqualsAsync(
            GenerateSequenceAsync(cancellationToken),
            [1, 2, 3],
            cancellationToken: cancellationToken);
    }

    /// <summary>
    ///     Verifies all <see cref="CollectionExpectations" /> helpers across array, list, read-only list, and sequence wrappers.
    /// </summary>
    [Test]
    public void CollectionExpectations_AllHelpers_Pass()
    {
        int[] empty = [];
        int[] array = [1, 2, 3];
        List<int> list = [10, 20, 30];
        IReadOnlyList<int> readOnly = [5];
        IEnumerable<int> enumerable = [2, 4, 6];

        Expect.That(empty).IsEmpty();
        Expect.That(array).IsNotEmpty();
        Expect.That(array).HasCount(3);
        Expect.That(array).ContainsItem(2);
        Expect.That(array).DoesNotContainItem(99);
        Expect.That(array).SequenceEqual([1, 2, 3]);
        Expect.That(array).All(static x => x > 0);
        Expect.That(array).Any(static x => x == 2);

        Expect.That(list).ContainsItem(20);
        Expect.That(list).DoesNotContainItem(5);
        Expect.That(list).SequenceEqual([10, 20, 30]);
        Expect.That(list).All(static x => x >= 10);
        Expect.That(list).Any(static x => x == 30);

        var sole = Expect.That(readOnly).ContainsSingle();
        Expect.That(sole).IsEqualTo(5);

        Expect.Sequence(enumerable).ContainsItem(4);
        Expect.Sequence(enumerable).DoesNotContainItem(3);
        Expect.Sequence(enumerable).SequenceEqual([2, 4, 6]);
        Expect.Sequence(enumerable).All(static x => x % 2 == 0);
        Expect.Sequence(enumerable).Any(static x => x == 6);
    }

    /// <summary>
    ///     Verifies all <see cref="StringExpectations" /> helpers including regex matching and byte equality.
    /// </summary>
    [Test]
    public void StringAndByteExpectations_AllHelpers_Pass()
    {
        string? text = "LiteVerify-v0.2.0";
        string? blank = "   \t";
        string? maybeText = Environment.ProcessorCount > 0 ? "LiteVerify-v0.2.0" : null;
        byte[] actualBytes = [0xDE, 0xAD, 0xBE, 0xEF];
        byte[] expectedBytes = [0xDE, 0xAD, 0xBE, 0xEF];

        Expect.That(text).StartsWith("Lite");
        Expect.That(maybeText).StartsWith("Lite");
        Expect.That(maybeText).Contains("Verify");
        Expect.That(text).EndsWith("0.2.0");
        Expect.That(text).DoesNotContain("legacy");
        Expect.That(text).IsNotNullOrWhiteSpace();
        Expect.That(blank).IsNullOrWhiteSpace();
        Expect.That(text).Matches(new Regex("^LiteVerify-v\\d+\\.\\d+\\.\\d+$", RegexOptions.CultureInvariant));
        Expect.That(actualBytes).BytesEqual(expectedBytes);

        var mismatch = Expect.Throws<AssertionException>(() =>
        {
            byte[] different = [0xDE, 0xAD, 0x00, 0xEF];
            Expect.That(actualBytes).BytesEqual(different);
        });
        Expect.That(mismatch.Message).Contains("offset 2");
    }

    /// <summary>
    ///     Verifies all <see cref="NumericExpectations" /> <c>IsCloseTo</c> overloads.
    /// </summary>
    [Test]
    public void NumericExpectations_IsCloseToOverloads_Pass()
    {
        var anchor = new DateTimeOffset(2026, 1, 15, 8, 30, 0, TimeSpan.Zero);

        Expect.That(0.1 + 0.2).IsCloseTo(0.3, 1e-9);
        Expect.That(10.005m).IsCloseTo(10.00m, 0.01m);
        Expect.That(TimeSpan.FromMilliseconds(1050)).IsCloseTo(TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(100));
        Expect.That(anchor.AddMilliseconds(50)).IsCloseTo(anchor, TimeSpan.FromMilliseconds(100));
    }

    /// <summary>
    ///     Verifies semantic JSON comparison via <see cref="JsonExpectations" /> for both string and <see cref="JsonElement" />.
    /// </summary>
    [Test]
    public void JsonExpectations_StringAndElement_Pass()
    {
        string? leftJson = "{ \"b\": 2, \"a\": [1, 2, 3] }";
        const string rightJson = "{\"a\":[1,2,3],\"b\":2}";

        Expect.That(leftJson).JsonEquals(rightJson);

        using var docA = JsonDocument.Parse(leftJson);
        using var docB = JsonDocument.Parse(rightJson);
        Expect.That(docA.RootElement).JsonEquals(docB.RootElement);
    }

    /// <summary>
    ///     Verifies <see cref="Expect.All" /> collects multiple failures together when checks fail.
    /// </summary>
    [Test]
    public void ExpectAll_AggregatesMultipleFailures()
    {
        var sum = "ok".Length;
        Expect.All(all =>
        {
            all.That(sum).IsEqualTo(2);
            all.That("ok").StartsWith("o");
        });

        var failure = Expect.Throws<AssertionException>(static () =>
        {
            Expect.All(all =>
            {
                all.That(1).IsEqualTo(2);
                all.That("abc").StartsWith("z");
            });
        });

        Expect.That(failure.Failures.Count).IsEqualTo(2);
    }

    /// <summary>
    ///     Produces a small deterministic async sequence for stream assertion tests.
    /// </summary>
    /// <param name="cancellationToken">Cancels enumeration.</param>
    /// <returns>The async sequence of integers 1, 2, and 3.</returns>
    private static async IAsyncEnumerable<int> GenerateSequenceAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        for (var i = 1; i <= 3; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return i;
        }
    }
}
