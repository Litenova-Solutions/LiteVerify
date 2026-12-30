using System.Text.Json;

namespace LiteVerify.Abstractions.Assertions;

/// <summary>
///     NativeAOT-compatible semantic JSON comparison extensions on <see cref="Expectation{TValue}" />.
/// </summary>
public static class JsonExpectations
{
    /// <summary>
    ///     Asserts that two <see cref="JsonElement" /> values are semantically equal.
    /// </summary>
    /// <param name="expectation">The JSON element expectation.</param>
    /// <param name="expected">The expected JSON element.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void JsonEquals(
        this Expectation<JsonElement> expectation,
        JsonElement expected,
        string? because = null)
    {
        if (!JsonElement.DeepEquals(expectation.Actual, expected))
        {
            expectation.Fail(
                because ?? "Expected JSON elements to be semantically equal.",
                expectation.Actual.GetRawText(),
                expected.GetRawText());
        }
    }
}
