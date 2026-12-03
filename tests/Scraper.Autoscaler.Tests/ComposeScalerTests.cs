namespace Scraper.Autoscaler.Tests;

public class ComposeScalerTests
{
    private readonly FakeRunner _runner = new();

    [Fact]
    public async Task Scaling_runs_compose_up_for_the_worker_service_only()
    {
        var scaler = new ComposeScaler(_runner, "/project", "web-scraper");

        await scaler.ScaleAsync(4, CancellationToken.None);

        var (file, arguments) = Assert.Single(_runner.Calls);
        Assert.Equal("docker", file);
        Assert.Equal(
            ["compose", "--project-directory", "/project", "-p", "web-scraper",
             "up", "--detach", "--no-build", "--no-deps", "--no-recreate", "--scale", "worker=4", "worker"],
            arguments);
    }

    [Fact]
    public async Task Counting_lists_the_running_worker_containers()
    {
        _runner.Output = "abc123\ndef456\n";
        var scaler = new ComposeScaler(_runner, "/project", "web-scraper");

        Assert.Equal(2, await scaler.CountWorkersAsync(CancellationToken.None));
        Assert.Equal(
            ["compose", "--project-directory", "/project", "-p", "web-scraper", "ps", "--quiet", "--status", "running", "worker"],
            _runner.Calls[0].Arguments);
    }

    [Fact]
    public async Task A_failing_command_throws_with_its_error()
    {
        _runner.ExitCode = 1;
        _runner.Error = "permission denied";
        var scaler = new ComposeScaler(_runner, "/project", "web-scraper");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => scaler.ScaleAsync(2, CancellationToken.None));
        Assert.Contains("permission denied", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Zero_workers_is_refused()
    {
        var scaler = new ComposeScaler(_runner, "/project", "web-scraper");

        Assert.Throws<ArgumentOutOfRangeException>(() => scaler.ScaleArguments(0));
    }

    [Fact]
    public async Task The_project_name_comes_from_the_container_label()
    {
        _runner.Output = "web-scraper\n";

        var name = await ComposeScaler.DetectProjectNameAsync(_runner, "0123456789ab", CancellationToken.None);

        Assert.Equal("web-scraper", name);
        Assert.Equal(["inspect", "--format", "{{index .Config.Labels \"com.docker.compose.project\"}}", "0123456789ab"], _runner.Calls[0].Arguments);
    }

    private sealed class FakeRunner : IProcessRunner
    {
        public List<(string File, IReadOnlyList<string> Arguments)> Calls { get; } = [];

        public int ExitCode { get; set; }

        public string Output { get; set; } = "";

        public string Error { get; set; } = "";

        public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
        {
            Calls.Add((fileName, arguments));
            return Task.FromResult(new ProcessResult(ExitCode, Output, Error));
        }
    }
}
