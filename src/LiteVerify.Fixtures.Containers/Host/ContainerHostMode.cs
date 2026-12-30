namespace LiteVerify.Fixtures.Containers.Host;

/// <summary>
///     Closed hierarchy describing how a container-backed LiteVerify fixture provisions its session-shared dependency.
/// </summary>
public abstract class ContainerHostMode
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="ContainerHostMode" /> class.
    /// </summary>
    private ContainerHostMode()
    {
    }

    /// <summary>
    ///     Uses a configured external endpoint environment variable when set, otherwise starts one managed container.
    /// </summary>
    public static ContainerHostMode Auto { get; } = new AutoMode();

    /// <summary>
    ///     Connects directly to an already-running external service using <paramref name="endpoint" /> and leaves it
    ///     running when the verification session ends.
    /// </summary>
    /// <param name="endpoint">The external connection string, URL, or bootstrap endpoint.</param>
    /// <returns>An external-host mode instance.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="endpoint" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public static ContainerHostMode External(string endpoint)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);
        return new ExternalMode { Endpoint = endpoint.Trim() };
    }

    /// <summary>
    ///     Always starts one managed Docker container using <paramref name="image" /> and disposes it at session teardown.
    /// </summary>
    /// <param name="image">The container image tag.</param>
    /// <returns>A managed-container mode instance.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="image" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public static ContainerHostMode Container(string image)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(image);
        return new ContainerMode { Image = image.Trim() };
    }

    /// <summary>
    ///     Resolves an external endpoint from this mode or, in <see cref="Auto" /> mode, from
    ///     <paramref name="environmentVariableName" />.
    /// </summary>
    /// <param name="environmentVariableName">
    ///     Optional environment variable name inspected when this mode is <see cref="Auto" />.
    /// </param>
    /// <returns>The trimmed external endpoint, or <see langword="null" /> when a managed container should be started.</returns>
    public string? ResolveExternalEndpoint(string? environmentVariableName)
    {
        if (this is ExternalMode external)
        {
            return external.Endpoint;
        }

        if (this is AutoMode && !string.IsNullOrWhiteSpace(environmentVariableName))
        {
            var value = Environment.GetEnvironmentVariable(environmentVariableName);
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return null;
    }

    /// <summary>
    ///     Resolves the Docker image tag to start, returning <see cref="ContainerMode.Image" /> when explicitly
    ///     configured or <paramref name="defaultImage" /> otherwise.
    /// </summary>
    /// <param name="defaultImage">The fallback image tag.</param>
    /// <returns>The resolved container image tag.</returns>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="defaultImage" /> is <see langword="null" />, empty, or whitespace.
    /// </exception>
    public string ResolveImage(string defaultImage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultImage);
        return this is ContainerMode container ? container.Image : defaultImage;
    }

    /// <summary>
    ///     Automatic provisioning mode checking an external environment variable before starting a managed container.
    /// </summary>
    public sealed class AutoMode : ContainerHostMode
    {
    }

    /// <summary>
    ///     External provisioning mode connecting directly to a pre-started server or broker.
    /// </summary>
    public sealed class ExternalMode : ContainerHostMode
    {
        /// <summary>
        ///     External connection string, URL, or bootstrap endpoint.
        /// </summary>
        public required string Endpoint { get; init; }
    }

    /// <summary>
    ///     Managed container provisioning mode starting a specific Docker image for the verification session.
    /// </summary>
    public sealed class ContainerMode : ContainerHostMode
    {
        /// <summary>
        ///     Docker image tag.
        /// </summary>
        public required string Image { get; init; }
    }
}
