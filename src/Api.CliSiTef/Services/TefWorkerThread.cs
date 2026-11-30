using System.Collections.Concurrent;
using System.Globalization;

namespace Api.CliSiTef.Services;

/// <summary>
/// Dedicated thread that executes every CliSiTef call.
/// CliSiTef32I.dll keeps global state and is not thread-safe, so all calls are serialized here.
/// </summary>
public sealed class TefWorkerThread : IDisposable
{
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _thread;
    private readonly CultureInfo _culture;
    private readonly ILogger _logger;

    public TefWorkerThread(CultureInfo culture, ILogger logger)
    {
        _culture = culture;
        _logger = logger;
        _thread = new Thread(Run)
        {
            IsBackground = true,
            Name = "CliSiTef-Worker"
        };
        _thread.Start();
    }

    public Task<T> InvokeAsync<T>(Func<T> work)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add(() =>
        {
            try
            {
                completion.SetResult(work());
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        });
        return completion.Task;
    }

    public Task InvokeAsync(Action work) => InvokeAsync(() =>
    {
        work();
        return true;
    });

    private void Run()
    {
        // Lib.CliSitef formats amounts with ToString("N2") and parses them with Convert.ToDecimal
        // using the current culture, exactly like the WinForms sample running on a pt-BR machine.
        Thread.CurrentThread.CurrentCulture = _culture;
        Thread.CurrentThread.CurrentUICulture = _culture;

        foreach (var work in _queue.GetConsumingEnumerable())
        {
            try
            {
                work();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled error on the CliSiTef worker thread");
            }
        }
    }

    public void Dispose()
    {
        _queue.CompleteAdding();
        if (_thread.Join(TimeSpan.FromSeconds(10)))
            _queue.Dispose();
        else
            _logger.LogWarning("CliSiTef worker thread did not finish within 10 seconds");
    }
}
