using System.Collections;
using System.Collections.Immutable;

namespace LiteVerify.SourceGen.Discovery;

/// <summary>
///     Wraps an <see cref="ImmutableArray{T}" /> with structural value equality so Roslyn incremental
///     generator stages cache accurately instead of comparing array references.
/// </summary>
/// <typeparam name="T">Element type implementing structural equality.</typeparam>
internal readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>, IEnumerable<T>
    where T : IEquatable<T>
{
    private readonly T[]? _array;

    /// <summary>
    ///     Creates an <see cref="EquatableArray{T}" /> backed by the provided array instance.
    /// </summary>
    /// <param name="array">The array elements, or <see langword="null" /> for an empty array.</param>
    public EquatableArray(T[]? array)
    {
        _array = array;
    }

    /// <summary>
    ///     An empty <see cref="EquatableArray{T}" /> instance.
    /// </summary>
    public static EquatableArray<T> Empty => default;

    /// <summary>
    ///     Number of elements in the array.
    /// </summary>
    public int Length => _array?.Length ?? 0;

    /// <summary>
    ///     Indicates whether the array contains no elements.
    /// </summary>
    public bool IsEmpty => Length == 0;

    /// <summary>
    ///     Returns the element at <paramref name="index" />.
    /// </summary>
    /// <param name="index">Zero-based element index.</param>
    /// <returns>The element at the specified position.</returns>
    public T this[int index] => (_array ?? [])[index];

    /// <summary>
    ///     Creates an <see cref="EquatableArray{T}" /> from an <see cref="ImmutableArray{T}" />.
    /// </summary>
    /// <param name="source">The source immutable array.</param>
    /// <returns>A value-equatable wrapper containing the same elements.</returns>
    public static EquatableArray<T> From(ImmutableArray<T> source)
    {
        if (source.IsDefaultOrEmpty)
        {
            return Empty;
        }

        var copy = new T[source.Length];
        source.CopyTo(copy, 0);
        return new EquatableArray<T>(copy);
    }

    /// <summary>
    ///     Creates an <see cref="EquatableArray{T}" /> from a list.
    /// </summary>
    /// <param name="source">The source list.</param>
    /// <returns>A value-equatable wrapper containing a snapshot of the list elements.</returns>
    public static EquatableArray<T> From(List<T> source)
    {
        if (source.Count == 0)
        {
            return Empty;
        }

        return new EquatableArray<T>(source.ToArray());
    }

    /// <inheritdoc />
    public bool Equals(EquatableArray<T> other)
    {
        var left = _array;
        var right = other._array;

        if (ReferenceEquals(left, right))
        {
            return true;
        }

        var leftLength = left?.Length ?? 0;
        var rightLength = right?.Length ?? 0;
        if (leftLength != rightLength)
        {
            return false;
        }

        if (leftLength == 0)
        {
            return true;
        }

        var comparer = EqualityComparer<T>.Default;
        for (var i = 0; i < leftLength; i++)
        {
            if (!comparer.Equals(left![i], right![i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is EquatableArray<T> other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var array = _array;
        if (array is null || array.Length == 0)
        {
            return 0;
        }

        unchecked
        {
            var hash = 17;
            var comparer = EqualityComparer<T>.Default;
            for (var i = 0; i < array.Length; i++)
            {
                var item = array[i];
                hash = (hash * 31) + (item is null ? 0 : comparer.GetHashCode(item));
            }

            return hash;
        }
    }

    /// <summary>
    ///     Returns an enumerator over the array elements.
    /// </summary>
    /// <returns>A struct enumerator.</returns>
    public Enumerator GetEnumerator() => new(_array);

    /// <inheritdoc />
    IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>
    ///     Compares two <see cref="EquatableArray{T}" /> values for sequence equality.
    /// </summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true" /> when both arrays contain equal elements in the same order.</returns>
    public static bool operator ==(EquatableArray<T> left, EquatableArray<T> right) => left.Equals(right);

    /// <summary>
    ///     Compares two <see cref="EquatableArray{T}" /> values for inequality.
    /// </summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns><see langword="true" /> when the arrays differ in length or elements.</returns>
    public static bool operator !=(EquatableArray<T> left, EquatableArray<T> right) => !left.Equals(right);

    /// <summary>
    ///     Value-type enumerator for <see cref="EquatableArray{T}" />.
    /// </summary>
    internal struct Enumerator : IEnumerator<T>
    {
        private readonly T[]? _array;
        private int _index;

        internal Enumerator(T[]? array)
        {
            _array = array;
            _index = -1;
        }

        /// <inheritdoc />
        public T Current => _array![_index];

        /// <inheritdoc />
        object? IEnumerator.Current => Current;

        /// <inheritdoc />
        public bool MoveNext()
        {
            if (_array is null)
            {
                return false;
            }

            var next = _index + 1;
            if (next >= _array.Length)
            {
                return false;
            }

            _index = next;
            return true;
        }

        /// <inheritdoc />
        public void Reset() => _index = -1;

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
}
