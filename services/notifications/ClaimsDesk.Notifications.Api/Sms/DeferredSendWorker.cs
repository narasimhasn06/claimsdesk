namespace ClaimsDesk.Notifications.Api.Sms;

// Sends messages that waited for a patient's quiet hours to end. One container runs one worker, so nothing is sent twice.
public sealed class DeferredSendWorker(IServiceScopeFactory scopes, ILogger<DeferredSendWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<MessageService>().SendDueAsync(ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    log.LogWarning("Sending deferred messages failed: {Reason}", ex.Message);
                }
            }
        }
        catch (OperationCanceledException) { /* shutting down */ }
    }
}