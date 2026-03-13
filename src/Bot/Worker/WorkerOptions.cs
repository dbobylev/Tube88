namespace Bot.Worker;

public sealed class WorkerOptions
{
    public int PollIntervalMs { get; set; } = 5000;
    public int BatchSize { get; set; } = 1;
    public int MaxRetryCount { get; set; } = 3;
    public int RetryBaseDelayMs { get; set; } = 30000;
    public int MaxModelUnavailableWaitMs { get; set; } = 259_200_000;
}
