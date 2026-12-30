using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;

namespace LiteVerify.Verification.Support;

/// <summary>
///     Abstract base suite declaring an inherited test method verified on concrete subclasses.
/// </summary>
public abstract class InheritedVerificationBase
{
    /// <summary>
    ///     Inherited verification method executed by concrete subclasses.
    /// </summary>
    [Test]
    public void InheritedTest_FromAbstractBase_Runs()
    {
        Expect.That(GetExpectedSum()).IsEqualTo(10);
    }

    /// <summary>
    ///     Supplies the expected sum from the concrete subclass.
    /// </summary>
    /// <returns>The expected sum.</returns>
    protected abstract int GetExpectedSum();
}
