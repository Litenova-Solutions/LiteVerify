using LiteVerify.Abstractions.Assertions;
using LiteVerify.Abstractions.Attributes;

namespace LiteVerify.Verification.Support;

/// <summary>
///     Reusable contract suite composed onto <c>ExecutionAndDiscoveryVerification</c> via
///     <see cref="ContractSuiteAttribute{TContract}" />.
/// </summary>
public sealed class SampleContractSuite
{
    /// <summary>
    ///     Verifies contract composition executes public verification methods on the host suite.
    /// </summary>
    [Test]
    public void ContractSuite_ComposedMethod_Runs()
    {
        Expect.That("contract-ok").StartsWith("contract");
    }
}
