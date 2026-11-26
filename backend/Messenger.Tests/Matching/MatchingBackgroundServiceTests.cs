using Messenger.Application.Matching;
using Messenger.Infrastructure.Matching;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Messenger.Tests.Matching;

public class MatchingBackgroundServiceTests
{
    private sealed class CountingRunner : IMatchingRunService
    {
        public int Calls;
        public int FailFirst;

        public Task<MatchingRunResult> RunAsync(CancellationToken ct)
        {
            var call = Interlocked.Increment(ref Calls);
            if (call <= FailFirst)
            {
                throw new InvalidOperationException("Absichtlicher Testfehler");
            }

            return Task.FromResult(new MatchingRunResult(0, 0, 0, 0));
        }
    }

    private static MatchingBackgroundService Create(CountingRunner runner, bool enabled, int intervalSeconds = 1)
    {
        var services = new ServiceCollection().AddScoped<IMatchingRunService>(_ => runner).BuildServiceProvider();
        var options = Options.Create(new MatchingJobOptions { JobEnabled = enabled, RunIntervalSeconds = intervalSeconds });
        return new MatchingBackgroundService(
            services.GetRequiredService<IServiceScopeFactory>(), options, NullLogger<MatchingBackgroundService>.Instance);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 6000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }
    }

    [Fact]
    public async Task The_job_runs_right_after_start_and_then_repeatedly()
    {
        var runner = new CountingRunner();
        var job = Create(runner, enabled: true);

        await job.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => runner.Calls >= 1, 3000);
        var afterStart = runner.Calls;
        await WaitUntilAsync(() => runner.Calls >= 2);
        await job.StopAsync(CancellationToken.None);

        Assert.True(afterStart >= 1, "Der erste Lauf soll direkt nach dem Start passieren.");
        Assert.True(runner.Calls >= 2, "Der Job soll im Intervall weiterlaufen.");
    }

    [Fact]
    public async Task A_disabled_job_never_runs()
    {
        var runner = new CountingRunner();
        var job = Create(runner, enabled: false);

        await job.StartAsync(CancellationToken.None);
        await Task.Delay(1500);
        await job.StopAsync(CancellationToken.None);

        Assert.Equal(0, runner.Calls);
    }

    [Fact]
    public async Task A_failing_run_does_not_stop_the_job()
    {
        var runner = new CountingRunner { FailFirst = 1 };
        var job = Create(runner, enabled: true);

        await job.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => runner.Calls >= 2);
        await job.StopAsync(CancellationToken.None);

        Assert.True(runner.Calls >= 2, "Nach einem Fehler muss der nächste Lauf stattfinden.");
    }

    [Fact]
    public async Task Stopping_the_job_ends_it_promptly()
    {
        var runner = new CountingRunner();
        var job = Create(runner, enabled: true, intervalSeconds: 60);
        await job.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => runner.Calls >= 1, 3000);

        var stopping = job.StopAsync(CancellationToken.None);

        Assert.Same(stopping, await Task.WhenAny(stopping, Task.Delay(3000)));
    }
}
