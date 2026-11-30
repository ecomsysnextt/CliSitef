namespace Api.CliSiTef.Models;

public sealed record TefStatusResponse
{
    public bool Initialized { get; init; }
    public int? InitializationCode { get; init; }
    public string? InitializationMessage { get; init; }
    public DateTimeOffset? InitializedAt { get; init; }
    public bool Busy { get; init; }
    public Guid? CurrentOperationId { get; init; }
    public string CliSiTefFolder { get; init; } = string.Empty;
}

/// <summary>Effective TEF settings (read-only; the supervisor password is not exposed).</summary>
public sealed record TefConfigurationResponse
{
    public string CliSiTefFolder { get; init; } = string.Empty;
    public string ServerIp { get; init; } = string.Empty;
    public string StoreId { get; init; } = string.Empty;
    public string StoreCnpj { get; init; } = string.Empty;
    public string TerminalId { get; init; } = string.Empty;
    public string SoftwareHouseCnpj { get; init; } = string.Empty;
    public bool PinPadCheck { get; init; }
    public bool PinPadQrCode { get; init; }
    public string PinPadPort { get; init; } = string.Empty;
    public string PinPadMessage { get; init; } = string.Empty;
    public string ExternalCommunicationType { get; init; } = string.Empty;
    public int PromptTimeoutSeconds { get; init; }
    public bool CreateIniIfMissing { get; init; }
    public string Culture { get; init; } = string.Empty;
}

public sealed record PinPadStatusResponse
{
    public bool Connected { get; init; }
    public int Code { get; init; }
    public string Message { get; init; } = string.Empty;
}

public sealed record MenuOption(string Code, string Text);

public sealed record TefPrompt
{
    /// <summary>Sequential id of the prompt inside the operation.</summary>
    public long Id { get; init; }
    public PromptType Type { get; init; }
    /// <summary>CliSiTef command (20, 21, 30, 34).</summary>
    public int Command { get; init; }
    /// <summary>CliSiTef field type (TipoCampo).</summary>
    public long FieldType { get; init; }
    public string? Title { get; init; }
    public string? Message { get; init; }
    public IReadOnlyList<MenuOption>? Options { get; init; }
    public int MinLength { get; init; }
    public int MaxLength { get; init; }
    /// <summary>The value is sensitive (e.g. supervisor password) and should be masked by the client UI.</summary>
    public bool Masked { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ExpiresAt { get; init; }
}

public sealed record QrCodeInfo
{
    public string? Title { get; init; }
    /// <summary>QR code content. The client must render it (the API does not print or draw anything).</summary>
    public string Content { get; init; } = string.Empty;
}

public sealed record TefFieldValue(int Code, int Index, string? Value);

public sealed record TefTransactionData
{
    public Guid Id { get; init; }
    public string? DocumentNumber { get; init; }
    public decimal Amount { get; init; }
    public string? OperationHeader { get; init; }
    public string? SitefNsu { get; init; }
    public string? HostNsu { get; init; }
    public string? AuthorizationCode { get; init; }
    /// <summary>Transaction date (ddMMyyyy) as returned by SiTef.</summary>
    public string? TransactionDate { get; init; }
    /// <summary>Transaction time (HHmmss) as returned by SiTef.</summary>
    public string? TransactionTime { get; init; }
    public string? AcquirerCode { get; init; }
    public string? AcquirerName { get; init; }
    public string? CardBrandCode { get; init; }
    public string? CardBrandName { get; init; }
    public string? InstitutionName { get; init; }
    public string? PaymentModality { get; init; }
    public string? PaymentGroup { get; init; }
    public string? PaymentSubgroup { get; init; }
    public string? CardBin { get; init; }
    public string? CardLastDigits { get; init; }
    public string? NfceAcquirerCnpj { get; init; }
    public string? NfceCardBrand { get; init; }
    public string? NfceAuthorizationNumber { get; init; }
    public string? ControlCode { get; init; }
    public IReadOnlyList<string> CustomerReceipt { get; init; } = [];
    public IReadOnlyList<string> MerchantReceipt { get; init; } = [];
    /// <summary>Raw CliSiTef return fields (same codes as the .tef return file of the WinForms sample).</summary>
    public IReadOnlyList<TefFieldValue> Fields { get; init; } = [];
}

public sealed record PendingTransaction
{
    public string DocumentNumber { get; init; } = string.Empty;
    public int? PaymentCouponId { get; init; }
    /// <summary>Fiscal date as returned by CliSiTef (yyyyMMdd).</summary>
    public string? FiscalDate { get; init; }
    /// <summary>Fiscal time as returned by CliSiTef (HHmmss).</summary>
    public string? FiscalTime { get; init; }
    public int? FunctionCode { get; init; }
    public string? FunctionDescription { get; init; }
    public decimal? Amount { get; init; }
}

public sealed record TefOperationResult
{
    public bool Success { get; init; }
    /// <summary>CliSiTef return code (0 = success).</summary>
    public int ReturnCode { get; init; }
    public string Message { get; init; } = string.Empty;
    public string? DocumentNumber { get; init; }
    /// <summary>true when the sale was approved with confirm=false and must be confirmed/undone later.</summary>
    public bool PendingConfirmation { get; init; }
    public IReadOnlyList<TefTransactionData> Transactions { get; init; } = [];
    /// <summary>Pending transactions (operation PendingTransactions).</summary>
    public IReadOnlyList<PendingTransaction>? PendingTransactions { get; init; }
    /// <summary>Value captured on the pinpad (operations OpenField and PinPadDocument).</summary>
    public string? CapturedValue { get; init; }
}

public sealed record TefOperationResponse
{
    public Guid Id { get; init; }
    public OperationType Type { get; init; }
    public OperationStatus Status { get; init; }
    /// <summary>Incremented on every change. Use with ?knownVersion= for long polling.</summary>
    public long Version { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; init; }
    public string? DocumentNumber { get; init; }
    public bool CancelRequested { get; init; }
    /// <summary>Message to show on the operator display (CliSiTef commands 1, 2, 3).</summary>
    public string? CurrentMessage { get; init; }
    public IReadOnlyList<string> Messages { get; init; } = [];
    public TefPrompt? Prompt { get; init; }
    public QrCodeInfo? QrCode { get; init; }
    public TefOperationResult? Result { get; init; }
    public string? Error { get; init; }
}
