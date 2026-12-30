using System.Collections.Immutable;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Images;
using DotNet.Testcontainers.Networks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LiteVerify.Verification.Support;

/// <summary>
///     Minimal in-memory <see cref="IContainer" /> double for testing <see cref="LiteVerify.Fixtures.Containers.Host.ContainerFixture{TContainer, TState}" />
///     without a Docker daemon.
/// </summary>
public sealed class FakeContainer : IContainer
{
    private int _startCount;
    private int _stopCount;
    private int _disposeCount;

    /// <summary>
    ///     Optional exception thrown from <see cref="StartAsync" /> to simulate startup failure.
    /// </summary>
    public Exception? StartException { get; init; }

    /// <summary>
    ///     Optional image tag captured from <c>BuildContainer(imageOverride)</c>.
    /// </summary>
    public string? ImageOverride { get; init; }

    /// <summary>
    ///     Number of times <see cref="StartAsync" /> was invoked.
    /// </summary>
    public int StartCount => Volatile.Read(ref _startCount);

    /// <summary>
    ///     Number of times <see cref="StopAsync" /> was invoked.
    /// </summary>
    public int StopCount => Volatile.Read(ref _stopCount);

    /// <summary>
    ///     Number of times <see cref="DisposeAsync" /> was invoked.
    /// </summary>
    public int DisposeCount => Volatile.Read(ref _disposeCount);

    /// <inheritdoc />
    public DateTime CreatedTime { get; } = DateTime.UtcNow;

    /// <inheritdoc />
    public DateTime StartedTime { get; private set; }

    /// <inheritdoc />
    public DateTime StoppedTime { get; private set; }

    /// <inheritdoc />
    public DateTime PausedTime => DateTime.MinValue;

    /// <inheritdoc />
    public DateTime UnpausedTime => DateTime.MinValue;

    /// <inheritdoc />
    public ILogger Logger { get; } = NullLogger.Instance;

    /// <inheritdoc />
    public string Id { get; } = Guid.NewGuid().ToString("N");

    /// <inheritdoc />
    public string Name { get; } = "fake-container";

    /// <inheritdoc />
    public string Hostname { get; } = "127.0.0.1";

    /// <inheritdoc />
    public string IpAddress { get; } = "127.0.0.1";

    /// <inheritdoc />
    public string MacAddress { get; } = "00:00:00:00:00:00";

    /// <inheritdoc />
    public IImage Image { get; } = new DockerImage("fake", "image", "latest");

    /// <inheritdoc />
    public TestcontainersStates State { get; private set; } = TestcontainersStates.Created;

    /// <inheritdoc />
    public TestcontainersHealthStatus Health => TestcontainersHealthStatus.Healthy;

    /// <inheritdoc />
    public long HealthCheckFailingStreak => 0;

    /// <inheritdoc />
    public event EventHandler? Creating { add { } remove { } }

    /// <inheritdoc />
    public event EventHandler? Starting { add { } remove { } }

    /// <inheritdoc />
    public event EventHandler? Pausing { add { } remove { } }

    /// <inheritdoc />
    public event EventHandler? Unpausing { add { } remove { } }

    /// <inheritdoc />
    public event EventHandler? Stopping { add { } remove { } }

    /// <inheritdoc />
    public event EventHandler? Created { add { } remove { } }

    /// <inheritdoc />
    public event EventHandler? Started { add { } remove { } }

    /// <inheritdoc />
    public event EventHandler? Paused { add { } remove { } }

    /// <inheritdoc />
    public event EventHandler? Unpaused { add { } remove { } }

    /// <inheritdoc />
    public event EventHandler? Stopped { add { } remove { } }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken ct = default)
    {
        Interlocked.Increment(ref _startCount);
        if (StartException is not null)
        {
            return Task.FromException(StartException);
        }

        StartedTime = DateTime.UtcNow;
        State = TestcontainersStates.Running;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken ct = default)
    {
        Interlocked.Increment(ref _stopCount);
        StoppedTime = DateTime.UtcNow;
        State = TestcontainersStates.Exited;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task PauseAsync(CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task UnpauseAsync(CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task ConnectAsync(string networkId, CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task ConnectAsync(INetwork network, CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public ushort GetMappedPublicPort() => 0;

    /// <inheritdoc />
    public ushort GetMappedPublicPort(int containerPort) => (ushort)containerPort;

    /// <inheritdoc />
    public ushort GetMappedPublicPort(string containerPort) => ushort.Parse(containerPort);

    /// <inheritdoc />
    public IReadOnlyDictionary<ushort, ushort> GetMappedPublicPorts() => ImmutableDictionary<ushort, ushort>.Empty;

    /// <inheritdoc />
    public Task<long> GetExitCodeAsync(CancellationToken ct = default) => Task.FromResult(0L);

    /// <inheritdoc />
    public Task<(string Stdout, string Stderr)> GetLogsAsync(
        DateTime since = default,
        DateTime until = default,
        bool timestampsEnabled = true,
        CancellationToken ct = default) => Task.FromResult((string.Empty, string.Empty));

    /// <inheritdoc />
    public Task<ExecResult> ExecAsync(IList<string> command, CancellationToken ct = default)
        => Task.FromResult(new ExecResult(string.Empty, string.Empty, 0));

    /// <inheritdoc />
    public Task<byte[]> ReadFileAsync(string filePath, CancellationToken ct = default)
        => Task.FromResult(Array.Empty<byte>());

    /// <inheritdoc />
    public Task CopyAsync(
        byte[] fileContent,
        string filePath,
        uint uid = 0,
        uint gid = 0,
        UnixFileModes fileMode = UnixFileModes.UserRead | UnixFileModes.UserWrite,
        CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task CopyAsync(
        string filePath,
        string targetPath,
        uint uid = 0,
        uint gid = 0,
        UnixFileModes fileMode = UnixFileModes.UserRead | UnixFileModes.UserWrite,
        CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task CopyAsync(
        DirectoryInfo source,
        string target,
        uint uid = 0,
        uint gid = 0,
        UnixFileModes fileMode = UnixFileModes.UserRead | UnixFileModes.UserWrite,
        CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task CopyAsync(
        FileInfo source,
        string target,
        uint uid = 0,
        uint gid = 0,
        UnixFileModes fileMode = UnixFileModes.UserRead | UnixFileModes.UserWrite,
        CancellationToken ct = default) => Task.CompletedTask;

    /// <inheritdoc />
    public string GetConnectionString(ConnectionMode connectionMode = ConnectionMode.Host)
        => $"fake://{Hostname}";

    /// <inheritdoc />
    public string GetConnectionString(string name, ConnectionMode connectionMode = ConnectionMode.Host)
        => $"fake://{Hostname}/{name}";

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Interlocked.Increment(ref _disposeCount);
        State = TestcontainersStates.Exited;
        return ValueTask.CompletedTask;
    }
}
