using Microsoft.Testing.Extensions.TrxReport.Abstractions;
using Microsoft.Testing.Platform.Capabilities.TestFramework;

namespace LiteVerify.TestingPlatform;

/// <summary>
///     Declares the capabilities exposed by LiteVerify to Microsoft.Testing.Platform, including native TRX reporting.
/// </summary>
internal sealed class MtpCapabilities : ITestFrameworkCapabilities
{
    /// <summary>
    ///     TRX report capability instance.
    /// </summary>
    private readonly TrxCapability _trx = new();

    /// <inheritdoc />
    public IReadOnlyCollection<ITestFrameworkCapability> Capabilities => [_trx];

    /// <summary>
    ///     Enables native TRX report metadata emission for Microsoft.Testing.Platform.
    /// </summary>
    private sealed class TrxCapability : ITrxReportCapability
    {
        /// <summary>
        ///     Whether TRX reporting was enabled by the host.
        /// </summary>
        public bool IsEnabled { get; private set; }

        /// <inheritdoc />
        public bool IsSupported => true;

        /// <inheritdoc />
        public void Enable()
        {
            IsEnabled = true;
        }
    }
}
