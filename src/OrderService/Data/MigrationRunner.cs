namespace OrderService.Data;

public static class MigrationRunner
{
    /// <summary>
    /// Runs a migration, retrying on failure. Replicas starting at the same time
    /// can collide while applying the same migration; a retry sees it as applied.
    /// </summary>
    public static void MigrateWithRetry(Action migrate, ILogger logger, int maxAttempts = 5, TimeSpan? delay = null)
    {
        var wait = delay ?? TimeSpan.FromSeconds(3);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                migrate();
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts)
            {
                logger.LogWarning(ex, "Database migration attempt {Attempt}/{Max} failed; retrying", attempt, maxAttempts);
                Thread.Sleep(wait);
            }
        }
    }
}
