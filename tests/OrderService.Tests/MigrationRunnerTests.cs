using Microsoft.Extensions.Logging.Abstractions;
using OrderService.Data;

namespace OrderService.Tests;

public class MigrationRunnerTests
{
    [Fact]
    public void MigrateWithRetry_FailsTwiceThenSucceeds_CallsThreeTimes()
    {
        var calls = 0;
        MigrationRunner.MigrateWithRetry(() =>
        {
            calls++;
            if (calls < 3) throw new InvalidOperationException("boom");
        }, NullLogger.Instance, 5, TimeSpan.Zero);

        Assert.Equal(3, calls);
    }

    [Fact]
    public void MigrateWithRetry_AlwaysFails_RethrowsAfterMaxAttempts()
    {
        var calls = 0;
        var ex = Assert.Throws<InvalidOperationException>(() =>
            MigrationRunner.MigrateWithRetry(() =>
            {
                calls++;
                throw new InvalidOperationException("boom");
            }, NullLogger.Instance, 4, TimeSpan.Zero));

        Assert.Equal("boom", ex.Message);
        Assert.Equal(4, calls);
    }

    [Fact]
    public void MigrateWithRetry_SucceedsFirstTime_CallsOnce()
    {
        var calls = 0;
        MigrationRunner.MigrateWithRetry(() => calls++, NullLogger.Instance, 5, TimeSpan.Zero);
        Assert.Equal(1, calls);
    }
}
