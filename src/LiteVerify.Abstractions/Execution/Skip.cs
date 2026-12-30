using System.Runtime.InteropServices;

namespace LiteVerify.Abstractions.Execution;

/// <summary>
///     Runtime conditional skip helpers recording explicit skip outcomes when an OS capability, toolchain, or
///     external environment prerequisite is absent.
/// </summary>
/// <remarks>
///     When the runner executes with strict skip enforcement (<c>--fail-on-skip</c>), any call that triggers a skip
///     is promoted to a test failure instead of passing silently.
/// </remarks>
public static class Skip
{
    /// <summary>
    ///     Skips the current verification item unconditionally with <paramref name="reason" />.
    /// </summary>
    /// <param name="reason">The non-empty explanation for skipping.</param>
    /// <exception cref="TestSkippedException">Always thrown to abort execution cleanly.</exception>
    public static void Always(string reason)
    {
        throw new TestSkippedException(reason);
    }

    /// <summary>
    ///     Skips the current verification item when <paramref name="condition" /> is <see langword="true" />.
    /// </summary>
    /// <param name="condition">Condition indicating the test cannot run.</param>
    /// <param name="reason">The non-empty explanation for skipping.</param>
    /// <exception cref="TestSkippedException">Thrown when <paramref name="condition" /> is <see langword="true" />.</exception>
    public static void When(bool condition, string reason)
    {
        if (condition)
        {
            throw new TestSkippedException(reason);
        }
    }

    /// <summary>
    ///     Skips the current verification item unless <paramref name="condition" /> is <see langword="true" />.
    /// </summary>
    /// <param name="condition">Required precondition that must hold for execution to continue.</param>
    /// <param name="reason">The non-empty explanation for skipping.</param>
    /// <exception cref="TestSkippedException">Thrown when <paramref name="condition" /> is <see langword="false" />.</exception>
    public static void Unless(bool condition, string reason)
    {
        if (!condition)
        {
            throw new TestSkippedException(reason);
        }
    }

    /// <summary>
    ///     Skips the current verification item when running on <paramref name="platform" />.
    /// </summary>
    /// <param name="platform">The operating system platform on which the test does not apply.</param>
    /// <param name="reason">The non-empty explanation for skipping.</param>
    /// <exception cref="TestSkippedException">Thrown when running on <paramref name="platform" />.</exception>
    public static void OnPlatform(OSPlatform platform, string reason)
    {
        if (RuntimeInformation.IsOSPlatform(platform))
        {
            throw new TestSkippedException(reason);
        }
    }
}
