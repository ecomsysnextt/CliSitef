using Api.CliSiTef.Models;

namespace Api.CliSiTef.Services;

public readonly record struct PromptAnswer(string? Value, bool Back, bool Cancel)
{
    public static PromptAnswer Canceled => new(null, false, true);
}

public enum SubmitAnswerStatus
{
    Accepted,
    NoPendingPrompt,
    PromptMismatch,
    Invalid
}

public readonly record struct SubmitAnswerResult(SubmitAnswerStatus Status, string? Error = null);

/// <summary>
/// State of a single TEF operation. Written by the TEF worker thread, read/answered by HTTP requests.
/// All members are thread-safe.
/// </summary>
public sealed class TefOperation
{
    private const int MaxMessages = 100;

    private readonly object _sync = new();
    private readonly List<string> _messages = [];
    private TaskCompletionSource _changed = NewSignal();
    private TaskCompletionSource<PromptAnswer>? _pendingAnswer;
    private Func<PromptAnswer, string?>? _validator;
    private long _promptSequence;

    private OperationStatus _status = OperationStatus.Queued;
    private long _version;
    private DateTimeOffset? _finishedAt;
    private string? _currentMessage;
    private TefPrompt? _prompt;
    private QrCodeInfo? _qrCode;
    private TefOperationResult? _result;
    private string? _error;
    private bool _cancelRequested;

    public TefOperation(OperationType type, string? documentNumber)
    {
        Type = type;
        DocumentNumber = documentNumber;
    }

    public Guid Id { get; } = Guid.NewGuid();
    public OperationType Type { get; }
    public string? DocumentNumber { get; }
    public DateTimeOffset CreatedAt { get; } = DateTimeOffset.Now;

    public bool CancelRequested
    {
        get { lock (_sync) return _cancelRequested; }
    }

    public bool IsFinished
    {
        get { lock (_sync) return IsFinal(_status); }
    }

    public void MarkRunning() => Update(() => _status = OperationStatus.Running);

    /// <summary>Registers a message for the operator display. Empty message clears the display.</summary>
    public void SetMessage(string? message) => Update(() =>
    {
        var text = message?.Trim();
        _currentMessage = string.IsNullOrEmpty(text) ? null : text;
        if (_currentMessage is null || (_messages.Count > 0 && _messages[^1] == _currentMessage))
            return;

        _messages.Add(_currentMessage);
        if (_messages.Count > MaxMessages)
            _messages.RemoveAt(0);
    });

    public void SetQrCode(string? title, string content) =>
        Update(() => _qrCode = new QrCodeInfo { Title = title, Content = content });

    public void ClearQrCode() => Update(() => _qrCode = null);

    /// <summary>
    /// Blocks the TEF worker thread until the client answers the prompt, the operation is canceled
    /// or the timeout expires (timeout/cancel return <see cref="PromptAnswer.Canceled"/>).
    /// </summary>
    public PromptAnswer WaitForAnswer(TefPrompt prompt, Func<PromptAnswer, string?> validator, TimeSpan timeout)
    {
        var answer = new TaskCompletionSource<PromptAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_sync)
        {
            if (_cancelRequested)
                return PromptAnswer.Canceled;

            var now = DateTimeOffset.Now;
            _prompt = prompt with
            {
                Id = ++_promptSequence,
                CreatedAt = now,
                ExpiresAt = timeout > TimeSpan.Zero ? now + timeout : null
            };
            _pendingAnswer = answer;
            _validator = validator;
            _status = OperationStatus.WaitingInput;
            SignalChangeLocked();
        }

        bool answered = timeout > TimeSpan.Zero ? answer.Task.Wait(timeout) : WaitInfinite(answer.Task);

        lock (_sync)
        {
            _prompt = null;
            _pendingAnswer = null;
            _validator = null;
            if (!IsFinal(_status))
                _status = OperationStatus.Running;
            SignalChangeLocked();
        }

        if (answered)
            return answer.Task.Result;

        SetMessage("Tempo limite para resposta esgotado. Operação interrompida.");
        return PromptAnswer.Canceled;
    }

    public SubmitAnswerResult SubmitAnswer(long? promptId, PromptAnswer answer)
    {
        lock (_sync)
        {
            if (_pendingAnswer is null || _prompt is null)
                return new(SubmitAnswerStatus.NoPendingPrompt, "Não há pergunta aguardando resposta nesta operação.");

            if (promptId.HasValue && promptId.Value != _prompt.Id)
                return new(SubmitAnswerStatus.PromptMismatch, $"A pergunta atual é a {_prompt.Id}; a resposta enviada é para a {promptId}.");

            if (!answer.Cancel && !answer.Back && _validator is not null)
            {
                var error = _validator(answer);
                if (error is not null)
                    return new(SubmitAnswerStatus.Invalid, error);
            }

            // Canceling through a prompt is the same as an explicit cancel request:
            // keeps interrupting CliSiTef on the next checks and ends the operation as Canceled.
            if (answer.Cancel)
                _cancelRequested = true;

            _pendingAnswer.TrySetResult(answer);
            SignalChangeLocked();
            return new(SubmitAnswerStatus.Accepted);
        }
    }

    /// <summary>Requests interruption. CliSiTef is notified on the next interruption check or pending prompt.</summary>
    public bool RequestCancel()
    {
        lock (_sync)
        {
            if (IsFinal(_status))
                return false;

            _cancelRequested = true;
            _pendingAnswer?.TrySetResult(PromptAnswer.Canceled);
            SignalChangeLocked();
            return true;
        }
    }

    public void Complete(TefOperationResult result) => Update(() =>
    {
        _result = result;
        _status = _cancelRequested && !result.Success ? OperationStatus.Canceled : OperationStatus.Completed;
        _finishedAt = DateTimeOffset.Now;
        _prompt = null;
        _qrCode = null;
    });

    public void Fail(string error) => Update(() =>
    {
        _error = error;
        _status = OperationStatus.Failed;
        _finishedAt = DateTimeOffset.Now;
        _prompt = null;
        _qrCode = null;
    });

    /// <summary>Waits until the version is different from <paramref name="knownVersion"/> or the timeout expires.</summary>
    public async Task WaitForChangeAsync(long knownVersion, TimeSpan timeout, CancellationToken cancellationToken)
    {
        Task signal;
        lock (_sync)
        {
            if (_version != knownVersion || IsFinal(_status))
                return;
            signal = _changed.Task;
        }

        try
        {
            await signal.WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // Long polling timeout: return the current snapshot.
        }
    }

    public TefOperationResponse ToResponse()
    {
        lock (_sync)
        {
            return new TefOperationResponse
            {
                Id = Id,
                Type = Type,
                Status = _status,
                Version = _version,
                CreatedAt = CreatedAt,
                FinishedAt = _finishedAt,
                DocumentNumber = DocumentNumber,
                CancelRequested = _cancelRequested,
                CurrentMessage = _currentMessage,
                Messages = _messages.ToArray(),
                Prompt = _prompt,
                QrCode = _qrCode,
                Result = _result,
                Error = _error
            };
        }
    }

    private void Update(Action change)
    {
        lock (_sync)
        {
            change();
            SignalChangeLocked();
        }
    }

    private void SignalChangeLocked()
    {
        _version++;
        var previous = _changed;
        _changed = NewSignal();
        previous.TrySetResult();
    }

    private static bool WaitInfinite(Task task)
    {
        task.Wait();
        return true;
    }

    private static bool IsFinal(OperationStatus status) =>
        status is OperationStatus.Completed or OperationStatus.Canceled or OperationStatus.Failed;

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
