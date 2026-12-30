using System.ComponentModel;
using System.Diagnostics;
using LiteVerify.Abstractions.Fixtures;

namespace LiteVerify.Fixtures.Containers.Host;

/// <summary>
///     Fast, process-cached Docker daemon availability probe shared across container-backed LiteVerify fixtures.
/// </summary>
/// <remarks>
///     Positive results (<see cref="FixtureAvailability.Available" />) are cached permanently on this probe instance
///     until <see cref="ResetCache" /> is called. Unavailable results expire after a short TTL (5 seconds) so transient
///     daemon hiccups do not permanently disable container fixtures for the entire process.
/// </remarks>
public sealed class DockerAvailabilityProbe : IDisposable
{
    /// <summary>
    ///     Default unavailability message returned when the Docker daemon cannot be reached.
    /// </summary>
    public const string DefaultUnavailableReason =
        "Docker daemon is unavailable. Start Docker Desktop or the Docker daemon and run verification again.";

    private static readonly TimeSpan UnavailableCacheTtl = TimeSpan.FromSeconds(5);

    /// <summary>
    ///     Process-wide default probe sharing a memoized availability result across all container fixtures.
    /// </summary>
    public static DockerAvailabilityProbe Default { get; } = new(TimeSpan.FromSeconds(5));

    private readonly TimeSpan _timeout;

    private readonly Func<CancellationToken, ValueTask<FixtureAvailability>>? _probeDelegate;

    private readonly SemaphoreSlim _gate = new(1, 1);

    private CachedAvailability? _cached;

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
    ///     Creates a probe backed by a custom delegate whose availability result is cached using the probe's TTL policy.
    /// </summary>
    /// <param name="probeDelegate">The asynchronous probe delegate evaluated when no valid cache entry exists.</param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="probeDelegate" /> is <see langword="null" />.
    /// </exception>
    public DockerAvailabilityProbe(Func<CancellationToken, ValueTask<FixtureAvailability>> probeDelegate)
    {
        _probeDelegate = probeDelegate ?? throw new ArgumentNullException(nameof(probeDelegate));
        _timeout = TimeSpan.FromSeconds(5);
    }

    /// <summary>
    ///     Checks whether Docker is reachable, caching <see cref="FixtureAvailability.Available" /> permanently and
    ///     unavailable results for 5 seconds.
    /// </summary>
    /// <param name="cancellationToken">Cancels probing while waiting for the gate or <c>docker info</c> process.</param>
    /// <returns>The cached or newly probed <see cref="FixtureAvailability" />.</returns>
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when this probe has already been disposed.
    /// </exception>
    public async ValueTask<FixtureAvailability> CheckAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (TryGetCached() is { } cached)
        {
            return cached;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            if (TryGetCached() is { } existing)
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

            var entry = new CachedAvailability(result, result.IsAvailable ? 0 : Stopwatch.GetTimestamp());
            Volatile.Write(ref _cached, entry);

            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    ///     Clears any cached availability result so the next <see cref="CheckAsync" /> call re-probes the daemon.
    /// </summary>
    public void ResetCache()
    {
        Volatile.Write(ref _cached, null);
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
    ///     Marks this probe as disposed so subsequent checks throw <see cref="ObjectDisposedException" />.
    /// </summary>
    public void Dispose()
    {
        Interlocked.Exchange(ref _disposed, 1);
    }

    private FixtureAvailability? TryGetCached()
    {
        var cached = Volatile.Read(ref _cached);
        if (cached is null)
        {
            return null;
        }

        if (cached.Availability.IsAvailable)
        {
            return cached.Availability;
        }

        if (cached.UnavailableTimestamp != 0 && Stopwatch.GetElapsedTime(cached.UnavailableTimestamp) < UnavailableCacheTtl)
        {
            return cached.Availability;
        }

        return null;
    }

    private sealed class CachedAvailability
    {
        public CachedAvailability(FixtureAvailability availability, long unavailableTimestamp)
        {
            Availability = availability;
            UnavailableTimestamp = unavailableTimestamp;
        }

        public FixtureAvailability Availability { get; }

        public long UnavailableTimestamp { get; }
    }

    private async ValueTask<FixtureAvailability> ProbeDaemonAsync(CancellationToken cancellationToken)
    {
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
                // Drain both output streams concurrently with process exit so verbose output cannot deadlock pipes.
                var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
                var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);
                var waitTask = process.WaitForExitAsync(timeoutCts.Token);
                await Task.WhenAll(stdoutTask, stderrTask, waitTask).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                TryKill(process);
                return FixtureAvailability.Unavailable(DefaultUnavailableReason);
            }
            catch (OperationCanceledException)
            {
                TryKill(process);
                throw;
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
