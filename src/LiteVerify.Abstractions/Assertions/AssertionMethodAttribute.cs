namespace LiteVerify.Abstractions.Assertions;

/// <summary>
///     Marks a helper method or harness assertion as a terminal verification check recognized by analyzer
///     <c>LV1002</c> so custom domain assertions and harness helpers satisfy verification integrity checks
///     without requiring redundant inline <see cref="Expect" /> calls.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class AssertionMethodAttribute : Attribute
{
}
