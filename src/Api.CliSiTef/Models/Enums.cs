namespace Api.CliSiTef.Models;

public enum OperationType
{
    Sale,
    Cancellation,
    Administrative,
    Activation,
    MobileRecharge,
    BankingCorrespondent,
    BankingCorrespondentRecharge,
    PendingTransactions,
    OpenField,
    PinPadDocument
}

public enum OperationStatus
{
    /// <summary>Accepted, waiting for the TEF thread.</summary>
    Queued,
    /// <summary>Running inside CliSiTef (communicating with SiTef / pinpad).</summary>
    Running,
    /// <summary>CliSiTef is waiting for an answer from the client (see <c>prompt</c>).</summary>
    WaitingInput,
    /// <summary>Finished. Check <c>result.success</c>.</summary>
    Completed,
    /// <summary>Finished after a cancellation request.</summary>
    Canceled,
    /// <summary>Unexpected error (exception) while running the operation.</summary>
    Failed
}

public enum PromptType
{
    /// <summary>Yes/No question (command 20). Answer value: "true"/"false".</summary>
    Confirmation,
    /// <summary>Menu (command 21). Answer value: the option <c>code</c>.</summary>
    Menu,
    /// <summary>Generic field (command 30). Answer value: text between minLength and maxLength.</summary>
    Text,
    /// <summary>Monetary field (command 34). Answer value: amount, e.g. "10.50" or "10,50".</summary>
    Currency
}

/// <summary>Payment type of a sale. The value is the CliSiTef function code.</summary>
public enum SalePaymentType
{
    /// <summary>Function 0 - CliSiTef asks the operator for the payment type.</summary>
    Any = 0,
    Debit = 2,
    Credit = 3,
    DigitalWallet = 122
}

/// <summary>Payment type of a cancellation. The value is the CliSiTef function code.</summary>
public enum CancellationPaymentType
{
    /// <summary>Function 200 - CliSiTef asks the operator which cancellation to perform.</summary>
    Any = 200,
    Debit = 211,
    Credit = 210,
    DigitalWallet = 123
}

public enum PersonDocumentType
{
    Cpf,
    Cnpj
}
