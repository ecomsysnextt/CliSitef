using Lib.CliSitef.ConstantValues;

namespace Api.CliSiTef.Models;

public sealed record SaleRequest
{
    /// <summary>Amount of this payment (must be greater than zero).</summary>
    public decimal Amount { get; init; }

    /// <summary>Fiscal document (coupon) number. Generated when omitted.</summary>
    public string? DocumentNumber { get; init; }

    public string? Operator { get; init; }

    public SalePaymentType PaymentType { get; init; } = SalePaymentType.Any;

    /// <summary>
    /// true (default): the transaction is confirmed right after approval.
    /// false: the transaction stays pending (split payments). Confirm or undo it later with /api/tef/pending/confirm or /undo.
    /// </summary>
    public bool Confirm { get; init; } = true;
}

public sealed record CancellationRequest
{
    public string? DocumentNumber { get; init; }
    public string? Operator { get; init; }
    public CancellationPaymentType PaymentType { get; init; } = CancellationPaymentType.Any;
}

public sealed record DocumentRequest
{
    public string? DocumentNumber { get; init; }
}

public sealed record OpenFieldRequest
{
    /// <summary>Message shown on the pinpad (e.g. DigiteCpf, DigiteCnpj, DigiteCodigoSeguranca).</summary>
    public MensagemExibidaEnum Message { get; init; } = MensagemExibidaEnum.DigiteCpf;

    public int MinLength { get; init; } = 1;
    public int MaxLength { get; init; } = 20;

    /// <summary>Seconds of inactivity before the pinpad aborts. 0 = no limit.</summary>
    public int InactivityTimeoutSeconds { get; init; }
}

public sealed record PinPadDocumentRequest
{
    public PersonDocumentType DocumentType { get; init; } = PersonDocumentType.Cpf;
}

public sealed record PendingFinalizeRequest
{
    public string DocumentNumber { get; init; } = string.Empty;

    /// <summary>
    /// Original fiscal date/time of the pending transaction (from the pending list: fiscalDate + fiscalTime).
    /// Required when the pending transaction is from another day. Default: now.
    /// </summary>
    public DateTime? FiscalDateTime { get; init; }
}

public sealed record PromptAnswerRequest
{
    /// <summary>Optional. When sent, must match the current prompt id (protects against answering a stale prompt).</summary>
    public long? PromptId { get; init; }

    /// <summary>Answer value. Confirmation: "true"/"false". Menu: option code. Text: typed text. Currency: amount.</summary>
    public string? Value { get; init; }

    /// <summary>Go back to the previous menu (when allowed by CliSiTef).</summary>
    public bool Back { get; init; }

    /// <summary>Interrupt the operation.</summary>
    public bool Cancel { get; init; }
}
