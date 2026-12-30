using System.ComponentModel;
using System.Diagnostics;
using LiteVerify.Abstractions.Fixtures;

namespace LiteVerify.Fixtures.Containers.Host;

/// <summary>
///     Fast, process-cached Docker daemon availability probe shared across container-backed LiteVerify fixtures.
/// </summary>
/// <remarks>
///     On Linux hosts where <c>/var/run/docker.sock</c> exists, a stale <c>tcp://</c> <c>DOCKER_HOST</c> override is
///     cleared before probing so local daemon discovery remains reliable.
/// </remarks>
public sealed class DockerAvailabilityProbe : IDisposable
{
    /// <summary>
    ///     Default unavailability message returned when the Docker daemon cannot be reached.
    /// </summary>
    public const string DefaultUnavailableReason =
        "Docker daemon is unavailable. Start Docker Desktop or the Docker daemon and run verification again.";

    /// <summary>
    ///     Process-wide default probe sharing a memoized availability result across all container fixtures.
    /// </summary>
    public static DockerAvailabilityProbe Default { get; } = new(TimeSpan.FromSeconds(5));

    /// <summary>
    ///     Maximum wait duration for the <c>docker info</c> probe process.
    /// </summary>
    private readonly TimeSpan _timeout;

    /// <summary>
    ///     Optional custom probe delegate used by tests to override process execution.
    /// </summary>
    private readonly Func<CancellationToken, ValueTask<FixtureAvailability>>? _probeDelegate;

    /// <summary>
    ///     Serializes the one-time availability check.
    /// </summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    ///     Memoized availability result.
    /// </summary>
    private FixtureAvailability? _cached;

    /// <summary>
    ///     Whether this probe instance has been disposed.
    /// </summary>
    private int _disposed;

    /// <summary>
    ///     Creates a probe that executes <c>docker info</c> with the specified timeout.
    /// </summary>
    /// <param name="timeout">Maximum duration allowed for the <c>docker info</c> probe.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="timeout" /> is zero or negative.
    /// </exception>
    public DockerAvailabilityProbe(TimeSpan timeout)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);
        _timeout = timeout;
    }

    /// <summary>
    ///     Creates a probe backed by a custom delegate evaluated once and memoized for subsequent calls.
    /// </summary>
    /// <param name="probeDelegate">The asynchronous probe delegate evaluated once and cached.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="probeDelegate" /> is <see langword="null" />.
    /// </exception>
    public DockerAvailabilityProbe(Func<CancellationToken, ValueTask<FixtureAvailability>> probeDelegate)
    {
        _probeDelegate = probeDelegate ?? throw new ArgumentNullException(nameof(probeDelegate));
        _timeout = TimeSpan.FromSeconds(5);
    }

    /// <summary>
    ///     Checks whether Docker is reachable and memoizes the result for subsequent calls on this probe instance.
    /// </summary>
    /// <param name="cancellationToken">Cancels probing while waiting for the gate or <c>docker info</c> process.</param>
    /// <returns>The cached or newly probed <see cref="FixtureAvailability" />.</returns>
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when this probe has already been disposed.
    /// </exception>
    public async ValueTask<FixtureAvailability> CheckAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (_cached is { } cached)
        {
            return cached;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            if (_cached is { } existing)
            {
                return existing;
            }

            FixtureAvailability result;
            if (_probeDelegate is not null)
            {
                result = await _probeDelegate(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                result = await ProbeDaemonAsync(cancellationToken).ConfigureAwait(false);
            }

            _cached = result;
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    ///     Inspects an exception chain to determine whether a failure was caused by an unavailable Docker daemon.
    /// </summary>
    /// <param name="exception">The exception thrown during container startup.</param>
    /// <returns><see langword="true" /> when the exception indicates Docker is unavailable.</returns>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="exception" /> is <see langword="null" />.
    /// </exception>
    public static bool IsDockerUnavailable(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        for (var current = exception; current is not null; current = current.InnerException)
        {
            var typeName = current.GetType().FullName;
            if (typeName is "DotNet.Testcontainers.Builders.DockerUnavailableException"
                or "DotNet.Testcontainers.Guard.ArgumentException"
                or "Docker.DotNet.DockerApiException")
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Releases synchronization resources held by this probe instance.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _gate.Dispose();
    }

    /// <summary>
    ///     Probes the local Docker daemon via socket presence and <c>docker info</c>.
    /// </summary>
    /// <param name="cancellationToken">Cancels probing.</param>
    /// <returns>The availability result.</returns>
    private async ValueTask<FixtureAvailability> ProbeDaemonAsync(CancellationToken cancellationToken)
    {
        ClearStaleTcpDockerHost();

        var dockerHost = Environment.GetEnvironmentVariable("DOCKER_HOST");
        if (string.IsNullOrWhiteSpace(dockerHost) &&
            OperatingSystem.IsLinux() &&
            !File.Exists("/var/run/docker.sock"))
        {
            return FixtureAvailability.Unavailable(
                "Docker socket /var/run/docker.sock was not found and DOCKER_HOST is not set.");
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_timeout);

        var startInfo = new ProcessStartInfo("docker")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add("info");
        startInfo.ArgumentList.Add("--format");
        startInfo.ArgumentList.Add("{{.ServerVersion}}");

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return FixtureAvailability.Unavailable(DefaultUnavailableReason);
            }

            try
            {
                await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                TryKill(process);
                return FixtureAvailability.Unavailable(DefaultUnavailableReason);
            }

            return process.ExitCode == 0
                ? FixtureAvailability.Available
                : FixtureAvailability.Unavailable(DefaultUnavailableReason);
        }
        catch (Win32Exception)
        {
            return FixtureAvailability.Unavailable(DefaultUnavailableReason);
        }
        catch (IOException)
        {
            return FixtureAvailability.Unavailable(DefaultUnavailableReason);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return FixtureAvailability.Unavailable(DefaultUnavailableReason);
        }
    }

    /// <summary>
    ///     Clears a stale <c>tcp://</c> <c>DOCKER_HOST</c> override on Linux when the default local socket exists.
    /// </summary>
    private static void ClearStaleTcpDockerHost()
    {
        var dockerHost = Environment.GetEnvironmentVariable("DOCKER_HOST");
        if (dockerHost?.StartsWith("tcp://", StringComparison.OrdinalIgnoreCase) == true &&
            OperatingSystem.IsLinux() &&
            File.Exists("/var/run/docker.sock"))
        {
            Environment.SetEnvironmentVariable("DOCKER_HOST", null);
        }
    }

    /// <summary>
    ///     Terminates a timed-out probe process without throwing if it already exited.
    /// </summary>
    /// <param name="process">The probe process to terminate.</param>
    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // Process already exited.
        }
        catch (Win32Exception)
        {
            // Ignore process termination errors on shutdown.
        }
    }
}
