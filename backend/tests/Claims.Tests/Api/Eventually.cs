using System.Diagnostics;

namespace Claims.Tests.Api;

/// <summary>Polls an asynchronous condition (real time, not the fake clock) until it holds or the timeout elapses.</summary>
public static class Eventually
{
    public static async Task AssertAsync(Func<Task<bool>> condition, TimeSpan? timeout = null)
    {
        var limit = timeout ?? TimeSpan.FromSeconds(5);
        var watch = Stopwatch.StartNew();
        while (true)
        {
            if (await condition()) return;
            if (watch.Elapsed >= limit) Assert.Fail($"Condition was not met within {limit.TotalSeconds:0.#} s.");
            await Task.Delay(TimeSpan.FromMilliseconds(100));
        }
    }
}
