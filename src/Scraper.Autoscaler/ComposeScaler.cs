namespace Scraper.Autoscaler;

/// <summary>Counts and sets the number of worker containers.</summary>
public interface IWorkerScaler
{
    Task<int> CountWorkersAsync(CancellationToken cancellationToken);

    Task ScaleAsync(int workers, CancellationToken cancellationToken);
}

/// <summary>
/// Scales the compose "worker" service with the same command the README gives a person (ADR 0018), run through the
/// Docker socket mounted into this container:
/// <code>docker compose --project-directory /project -p &lt;project&gt; up -d --no-build --no-deps --no-recreate --scale worker=N worker</code>
/// Compose keeps the container numbering, labels, network and environment from the one compose file. On scale-in it stops
/// the highest-numbered workers with the service's stop_grace_period, i.e. SIGTERM and the worker's graceful drain.
/// <c>--no-recreate</c> leaves running workers alone even if the file read from <c>/project</c> differs in any detail, and
/// <c>--no-build</c> and <c>--no-deps</c> keep the command to the worker containers only. The only variable part is N,
/// which the policy has already clamped to min..max.
/// </summary>
public sealed class ComposeScaler(IProcessRunner runner, string projectDirectory, string projectName) : IWorkerScaler
{
    public const string Service = "worker";

    // Compose waits for stopped workers' graceful drain (stop_grace_period: 30 s), so allow well beyond that.
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(2);

    public IReadOnlyList<string> CountArguments() =>
        [.. ComposePrefix(), "ps", "--quiet", "--status", "running", Service];

    public IReadOnlyList<string> ScaleArguments(int workers)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(workers, 1);
        return [.. ComposePrefix(), "up", "--detach", "--no-build", "--no-deps", "--no-recreate", "--scale", $"{Service}={workers}", Service];
    }

    public async Task<int> CountWorkersAsync(CancellationToken cancellationToken)
    {
        var result = await Run(CountArguments(), cancellationToken);
        return result.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Length;
    }

    public Task ScaleAsync(int workers, CancellationToken cancellationToken) => Run(ScaleArguments(workers), cancellationToken);

    /// <summary>
    /// The compose project this container belongs to, from its own <c>com.docker.compose.project</c> label (the hostname of
    /// a container is its ID), so the autoscaler works whatever the project is called.
    /// </summary>
    public static async Task<string> DetectProjectNameAsync(IProcessRunner runner, string containerId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(runner);
        var result = await runner.RunAsync("docker",
            ["inspect", "--format", "{{index .Config.Labels \"com.docker.compose.project\"}}", containerId], CommandTimeout, cancellationToken);
        var name = result.StandardOutput.Trim();
        if (result.ExitCode != 0 || name.Length == 0)
        {
            throw new InvalidOperationException(
                $"Could not read this container's compose project (is /var/run/docker.sock mounted?): {result.StandardError.Trim()}");
        }
        return name;
    }

    private string[] ComposePrefix() => ["compose", "--project-directory", projectDirectory, "-p", projectName];

    private async Task<ProcessResult> Run(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var result = await runner.RunAsync("docker", arguments, CommandTimeout, cancellationToken);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"docker {string.Join(' ', arguments)} exited with {result.ExitCode}: {result.StandardError.Trim()}");
        }
        return result;
    }
}
