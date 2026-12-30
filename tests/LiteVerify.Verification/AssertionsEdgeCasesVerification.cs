using System.Collections;
using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;

namespace LiteVerify.Verification;

/// <summary>
///     Edge-case verification for floating-point NaN/Infinity, overflow-safe <c>IsCloseTo</c>,
///     <see cref="Expect.All" /> failure preservation, <c>char[]</c> string expectations,
///     null <c>IsNotEmpty</c> diagnostics, single-pass sequence previews, and <c>BytesEqual</c>.
/// </summary>
[Tag("assertions")]
public sealed class AssertionsEdgeCasesVerification
{
    /// <summary>
    ///     Verifies <see cref="double.NaN" /> and <see cref="float.NaN" /> fail all relational ordering assertions.
    /// </summary>
    [Test]
    public void NaN_FailsRelationalComparisons()
    {
        Expect.Throws<AssertionException>(() => Expect.That(double.NaN).IsLessThan(1.0));
        Expect.Throws<AssertionException>(() => Expect.That(double.NaN).IsAtMost(1.0));
        Expect.Throws<AssertionException>(() => Expect.That(double.NaN).IsGreaterThan(1.0));
        Expect.Throws<AssertionException>(() => Expect.That(double.NaN).IsAtLeast(1.0));

        Expect.Throws<AssertionException>(() => Expect.That(float.NaN).IsLessThan(1.0f));
        Expect.Throws<AssertionException>(() => Expect.That(float.NaN).IsAtMost(1.0f));
        Expect.Throws<AssertionException>(() => Expect.That(float.NaN).IsGreaterThan(1.0f));
        Expect.Throws<AssertionException>(() => Expect.That(float.NaN).IsAtLeast(1.0f));
    }

    /// <summary>
    ///     Verifies positive and negative infinities fail <c>IsCloseTo</c>.
    /// </summary>
    [Test]
    public void Infinity_FailsIsCloseTo()
    {
        Expect.Throws<AssertionException>(() => Expect.That(double.PositiveInfinity).IsCloseTo(double.PositiveInfinity, 1.0));
        Expect.Throws<AssertionException>(() => Expect.That(double.NegativeInfinity).IsCloseTo(double.NegativeInfinity, 1.0));
        Expect.Throws<AssertionException>(() => Expect.That(double.PositiveInfinity).IsCloseTo(0.0, 100.0));
        Expect.Throws<AssertionException>(() => Expect.That(double.NegativeInfinity).IsCloseTo(0.0, 100.0));
    }

    /// <summary>
    ///     Verifies extreme <see cref="decimal" /> and <see cref="TimeSpan" /> values fail <c>IsCloseTo</c>
    ///     with <see cref="AssertionException" /> rather than <see cref="OverflowException" />.
    /// </summary>
    [Test]
    public void ExtremeDecimalAndTimeSpan_FailIsCloseToWithoutOverflow()
    {
        Expect.Throws<AssertionException>(() =>
            Expect.That(decimal.MaxValue).IsCloseTo(decimal.MinValue, 1m));

        Expect.Throws<AssertionException>(() =>
            Expect.That(TimeSpan.MinValue).IsCloseTo(TimeSpan.Zero, TimeSpan.FromSeconds(1)));

        Expect.Throws<AssertionException>(() =>
            Expect.That(TimeSpan.Zero).IsCloseTo(TimeSpan.MinValue, TimeSpan.FromSeconds(1)));
    }

    /// <summary>
    ///     Verifies <see cref="Expect.All" /> preserves earlier failures when <c>IsTypeOf</c>,
    ///     <c>IsAssignableTo</c>, <c>ContainsSingle</c>, or invalid <c>JsonEquals</c> fails.
    /// </summary>
    [Test]
    public void ExpectAll_PreservesEarlierFailuresAcrossTypeSingleAndJsonChecks()
    {
        object box = "not-an-int";

        var typeOfFailure = Expect.Throws<AssertionException>(() =>
        {
            Expect.All(all =>
            {
                all.That(1).IsEqualTo(2);
                _ = all.That(box).IsTypeOf<int>();
            });
        });

        Expect.That(typeOfFailure.Message).Contains("1");
        Expect.That(typeOfFailure.Message).Contains("Int32");

        var assignableFailure = Expect.Throws<AssertionException>(() =>
        {
            Expect.All(all =>
            {
                all.That(1).IsEqualTo(2);
                _ = all.That(box).IsAssignableTo<IDisposable>();
            });
        });

        Expect.That(assignableFailure.Message).Contains("1");
        Expect.That(assignableFailure.Message).Contains("IDisposable");

        var singleFailure = Expect.Throws<AssertionException>(() =>
        {
            Expect.All(all =>
            {
                all.That(1).IsEqualTo(2);
                _ = all.That(new[] { 10, 20 }).ContainsSingle();
            });
        });

        Expect.That(singleFailure.Message).Contains("1");
        Expect.That(singleFailure.Message).Contains("single");

        var jsonFailure = Expect.Throws<AssertionException>(() =>
        {
            Expect.All(all =>
            {
                all.That("{not valid json").JsonEquals("{}");
                all.That(3).IsEqualTo(4);
            });
        });

        Expect.That(jsonFailure.Message).Contains("JSON");
        Expect.That(jsonFailure.Message).Contains("4");
    }

    /// <summary>
    ///     Verifies non-string values satisfying string generic constraints fail string-only expectations cleanly.
    /// </summary>
    [Test]
    public void NonStringCharSequence_FailsStringExpectations()
    {
        var nonString = new NonStringCharSequence(" a");
        Expect.Throws<AssertionException>(() => Expect.That(nonString).IsNullOrWhiteSpace());
        Expect.Throws<AssertionException>(() => Expect.That(nonString).DoesNotContain("a"));
    }

    /// <summary>
    ///     Verifies <c>IsNotEmpty</c> on <see langword="null" /> reports <c>&lt;null&gt;</c> instead of <c>count=0</c>.
    /// </summary>
    [Test]
    public void IsNotEmpty_OnNull_ReportsNull()
    {
        int[]? missing = null;
        var failure = Expect.Throws<AssertionException>(() => Expect.That(missing).IsNotEmpty());
        Expect.That(failure.Message).Contains("<null>");
        Expect.That(failure.Message).DoesNotContain("count=0");
    }

    /// <summary>
    ///     Verifies collection failure previews enumerate a sequence only once.
    /// </summary>
    [Test]
    public void SinglePassEnumerable_FailurePreview_EnumeratesOnce()
    {
        var sequence = new SingleUseEnumerable([1, 2, 3]);
        var failure = Expect.Throws<AssertionException>(() => Expect.Sequence<int>(sequence).ContainsItem(99));
        Expect.That(sequence.EnumerationCount).IsEqualTo(1);
        Expect.That(failure.Message).Contains("99");
    }

    /// <summary>
    ///     Verifies <c>BytesEqual</c> reports the first mismatching byte index.
    /// </summary>
    [Test]
    public void BytesEqual_ReportsMismatchIndex()
    {
        byte[] actual = [1, 2, 99, 4];
        byte[] expected = [1, 2, 3, 4];
        var failure = Expect.Throws<AssertionException>(() => Expect.That(actual).BytesEqual(expected));
        Expect.That(failure.Message).Contains("2");
    }

    private sealed class SingleUseEnumerable : IEnumerable<int>
    {
        private readonly int[] _items;
        private int _enumerationCount;

        public SingleUseEnumerable(int[] items)
        {
            _items = items;
        }

        public int EnumerationCount => _enumerationCount;

        public IEnumerator<int> GetEnumerator()
        {
            if (Interlocked.Increment(ref _enumerationCount) > 1)
            {
                throw new InvalidOperationException("Sequence was enumerated more than once.");
            }

            foreach (var item in _items)
            {
                yield return item;
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class NonStringCharSequence : IComparable<string>, IEnumerable<char>
    {
        private readonly string _text;

        public NonStringCharSequence(string text)
        {
            _text = text;
        }

        public int CompareTo(string? other) => string.CompareOrdinal(_text, other);

        public IEnumerator<char> GetEnumerator() => _text.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
