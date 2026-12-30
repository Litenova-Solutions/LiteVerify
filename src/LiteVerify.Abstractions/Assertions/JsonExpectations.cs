using System.Text.Json;

namespace LiteVerify.Abstractions.Assertions;

/// <summary>
///     NativeAOT-compatible semantic JSON comparison extensions on <see cref="Expectation{TValue}" />.
/// </summary>
public static class JsonExpectations
{
    /// <summary>
    ///     Asserts that the observed JSON text is semantically equal to <paramref name="expectedJson" />,
    ///     ignoring insignificant whitespace and object property ordering.
    /// </summary>
    /// <param name="expectation">The JSON text expectation.</param>
    /// <param name="expectedJson">The expected JSON document text.</param>
    /// <param name="because">An optional diagnostic reason.</param>
    [AssertionMethod]
    public static void JsonEquals(
        this Expectation<string?> expectation,
        string expectedJson,
        string? because = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedJson);
        if (string.IsNullOrWhiteSpace(expectation.Actual))
        {
            expectation.Fail(because ?? "Expected valid JSON text, but actual was empty.", "<empty>", expectedJson);
            return;
        }

        using var actualDoc = JsonDocument.Parse(expectation.Actual);
        using var expectedDoc = JsonDocument.Parse(expectedJson);
        if (!JsonElement.DeepEquals(actualDoc.RootElement, expectedDoc.RootElement))
        {
            expectation.Fail(
                because ?? "Expected JSON documents to be semantically equal.",
                actualDoc.RootElement.GetRawText(),
                expectedDoc.RootElement.GetRawText());
        }
    }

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
