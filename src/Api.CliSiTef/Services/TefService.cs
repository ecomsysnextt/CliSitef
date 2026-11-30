using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using Api.CliSiTef.Configuration;
using Api.CliSiTef.Models;
using Lib.CliSitef.Classes;
using Lib.Utils.Classes;
using Lib.Utils.Enuns;
using Microsoft.Extensions.Options;

namespace Api.CliSiTef.Services;

public enum TefServiceError
{
    None,
    NotInitialized,
    Busy,
    NotFound,
    Invalid
}

public readonly record struct ServiceResult<T>(T? Value, TefServiceError Error = TefServiceError.None, string? Message = null)
{
    public bool IsSuccess => Error == TefServiceError.None;
    public static ServiceResult<T> Fail(TefServiceError error, string message) => new(default, error, message);
}

/// <summary>
/// Wraps Lib.CliSitef.TefSoftwareExpress for HTTP usage:
/// - every CliSiTef call runs on a single dedicated thread;
/// - only one operation runs at a time (CliSiTef is single-session);
/// - interactive requests from CliSiTef (menus, confirmations, data input) become prompts answered via HTTP.
/// </summary>
public sealed class TefService : IHostedService, IDisposable
{
    private const string CliSiTefLibrary = "CliSiTef32I.dll";
    private const int MaxHistory = 50;
    private const int SupervisorPasswordFieldType = 500;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private readonly TefOptions _options;
    private readonly ILogger<TefService> _logger;
    private readonly CultureInfo _culture;
    private readonly TefWorkerThread _worker;
    private readonly TefSoftwareExpress _tef = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ConcurrentDictionary<Guid, TefOperation> _operations = new();
    private readonly ConcurrentQueue<Guid> _history = new();
    private readonly object _statusSync = new();

    private volatile TefOperation? _current;
    private bool _initialized;
    private int? _initializationCode;
    private string? _initializationMessage;
    private DateTimeOffset? _initializedAt;
    private string _cliSiTefFolder = string.Empty;

    public TefService(IOptions<TefOptions> options, ILogger<TefService> logger)
    {
        _options = options.Value;
        _logger = logger;
        _culture = CultureInfo.GetCultureInfo(string.IsNullOrWhiteSpace(_options.Culture) ? "pt-BR" : _options.Culture);
        _worker = new TefWorkerThread(_culture, logger);

        _tef.OnMessageClient += OnMessageClient;
        _tef.OnCallForm += OnCallForm;
        _tef.OnCallPanelQrCode += OnCallPanelQrCode;
        _tef.OnClosePanelQrCode += OnClosePanelQrCode;
        _tef.OnVerifyDataCollectionInterruption += OnVerifyInterruption;
        _tef.OnDataCollectionCompleted += OnVerifyInterruption;
    }

    private TimeSpan PromptTimeout => TimeSpan.FromSeconds(Math.Max(0, _options.PromptTimeoutSeconds));

    #region Hosting

    public Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            PrepareNativeEnvironment();
        }
        catch (Exception ex)
        {
            _logger.LogCritical(ex, "CliSiTef environment is invalid. The API will start, but TEF operations are unavailable");
            SetInitializationStatus(false, null, ex.Message);
            return Task.CompletedTask;
        }

        // Initialization talks to SiTef/pinpad and may take a while: do not block the host startup.
        _ = Task.Run(async () =>
        {
            var result = await InitializeAsync().ConfigureAwait(false);
            if (result.IsSuccess && result.Value is { Initialized: true })
                _logger.LogInformation("CliSiTef initialized");
            else
                _logger.LogError("CliSiTef initialization failed: {Message}", result.Value?.InitializationMessage ?? result.Message);
        }, CancellationToken.None);

        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        var current = _current;
        if (current is null)
            return;

        _logger.LogWarning("Stopping while operation {OperationId} is running. Requesting cancellation", current.Id);
        current.RequestCancel();
        try
        {
            await _gate.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Host is forcing shutdown.
        }
    }

    public void Dispose()
    {
        _worker.Dispose();
        _gate.Dispose();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetDllDirectory(string lpPathName);

    private void PrepareNativeEnvironment()
    {
        if (Environment.Is64BitProcess)
            throw new InvalidOperationException($"{CliSiTefLibrary} is 32-bit. The API must run as an x86 process.");

        var folder = Path.GetFullPath(_options.CliSiTefFolder);
        _cliSiTefFolder = folder;
        if (!Directory.Exists(folder))
            throw new DirectoryNotFoundException($"CliSiTef folder not found: {folder}");

        var libraryPath = Path.Combine(folder, CliSiTefLibrary);
        if (!File.Exists(libraryPath))
            throw new FileNotFoundException($"{CliSiTefLibrary} not found in {folder}", libraryPath);

        // Dependencies loaded dynamically by CliSiTef (pinpad, libcurl, QR code...) are resolved from this folder.
        if (!SetDllDirectory(folder))
            _logger.LogWarning("SetDllDirectory failed (Win32 error {Error})", Marshal.GetLastWin32Error());

        // CliSiTef reads CliSiTef.ini from the working directory and Lib.Utils writes its Logs folder there.
        Environment.CurrentDirectory = folder;

        NativeLibrary.SetDllImportResolver(typeof(TefSoftwareExpress).Assembly, (name, _, _) =>
            name.StartsWith("CliSiTef32I", StringComparison.OrdinalIgnoreCase)
                ? NativeLibrary.Load(libraryPath)
                : IntPtr.Zero);
    }

    #endregion

    #region Status / administrative commands

    public TefStatusResponse GetStatus()
    {
        var current = _current;
        lock (_statusSync)
        {
            return new TefStatusResponse
            {
                Initialized = _initialized,
                InitializationCode = _initializationCode,
                InitializationMessage = _initializationMessage,
                InitializedAt = _initializedAt,
                Busy = current is not null || _gate.CurrentCount == 0,
                CurrentOperationId = current?.Id,
                CliSiTefFolder = _cliSiTefFolder
            };
        }
    }

    /// <summary>Effective TEF settings. The supervisor password is never returned.</summary>
    public TefConfigurationResponse GetConfiguration() => new()
    {
        CliSiTefFolder = _options.CliSiTefFolder,
        ServerIp = _options.ServerIp,
        StoreId = _options.StoreId,
        StoreCnpj = _options.StoreCnpj,
        TerminalId = _options.TerminalId,
        SoftwareHouseCnpj = _options.SoftwareHouseCnpj,
        PinPadCheck = _options.PinPadCheck,
        PinPadQrCode = _options.PinPadQrCode,
        PinPadPort = _options.PinPadPort,
        PinPadMessage = _options.PinPadMessage,
        ExternalCommunicationType = _options.ExternalCommunicationType,
        PromptTimeoutSeconds = _options.PromptTimeoutSeconds,
        CreateIniIfMissing = _options.CreateIniIfMissing,
        Culture = _culture.Name
    };

    public async Task<ServiceResult<TefStatusResponse>> InitializeAsync()
    {
        if (string.IsNullOrEmpty(_cliSiTefFolder))
            return ServiceResult<TefStatusResponse>.Fail(TefServiceError.NotInitialized, "Ambiente CliSiTef inválido. Verifique o log da aplicação.");

        if (!_gate.Wait(0))
            return BusyResult<TefStatusResponse>();

        try
        {
            var code = await _worker.InvokeAsync(() =>
            {
                EnsureCliSiTefIni();
                return _tef.InicializarTef(BuildTefConfig());
            }).ConfigureAwait(false);

            var message = code == 0 ? "TEF-SiTef inicializado com sucesso." : DescribeInitialization(code);
            SetInitializationStatus(code == 0, code, message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error initializing CliSiTef");
            SetInitializationStatus(false, null, $"Erro ao inicializar a CliSiTef: {ex.Message}");
        }
        finally
        {
            _gate.Release();
        }

        return new ServiceResult<TefStatusResponse>(GetStatus());
    }

    public async Task<ServiceResult<PinPadStatusResponse>> CheckPinPadAsync()
    {
        if (!IsInitialized())
            return NotInitializedResult<PinPadStatusResponse>();
        if (!_gate.Wait(0))
            return BusyResult<PinPadStatusResponse>();

        try
        {
            var code = await _worker.InvokeAsync(() => _tef.VerificarPinpad()).ConfigureAwait(false);
            return new ServiceResult<PinPadStatusResponse>(new PinPadStatusResponse
            {
                Connected = code > 0,
                Code = code,
                Message = DescribePinPad(code)
            });
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Confirms (FinalizaFuncaoSiTefInterativo 1) or undoes (0) the pending transactions of a document.</summary>
    public async Task<ServiceResult<string>> FinalizePendingAsync(string documentNumber, DateTime? fiscalDateTime, bool confirm)
    {
        if (!IsInitialized())
            return NotInitializedResult<string>();
        if (!_gate.Wait(0))
            return BusyResult<string>();

        try
        {
            await _worker.InvokeAsync(() =>
            {
                if (confirm)
                    _tef.ConfirmarTransacaoPendente(documentNumber, fiscalDateTime);
                else
                    _tef.CancelarTransacaoPendente(documentNumber, fiscalDateTime);
            }).ConfigureAwait(false);

            _logger.LogInformation("Pending transactions of document {Document} {Action}", documentNumber, confirm ? "confirmed" : "undone");
            return new ServiceResult<string>(confirm
                ? $"Transações pendentes do documento {documentNumber} confirmadas."
                : $"Transações pendentes do documento {documentNumber} desfeitas.");
        }
        finally
        {
            _gate.Release();
        }
    }

    #endregion

    #region Operations

    public TefOperation? GetOperation(Guid id) => _operations.TryGetValue(id, out var op) ? op : null;

    public TefOperation? GetCurrentOperation() => _current;

    public ServiceResult<TefOperation> StartSale(SaleRequest request, string documentNumber) =>
        StartOperation(OperationType.Sale, documentNumber, () =>
        {
            PrepareCoupon("Crt", documentNumber, request.Amount);
            var code = _tef.Crt(request.Amount, documentNumber, request.Operator ?? string.Empty, (int)request.PaymentType, request.Confirm);
            return BuildResult(code, documentNumber) with { PendingConfirmation = code == 0 && !request.Confirm };
        });

    public ServiceResult<TefOperation> StartCancellation(CancellationRequest request, string documentNumber) =>
        StartOperation(OperationType.Cancellation, documentNumber, () =>
        {
            PrepareCoupon("Cnc", documentNumber, 0m);
            var code = _tef.Cnc(documentNumber, request.Operator ?? string.Empty, (int)request.PaymentType);
            return BuildResult(code, documentNumber);
        });

    public ServiceResult<TefOperation> StartAdministrative(string documentNumber) =>
        StartOperation(OperationType.Administrative, documentNumber, () =>
        {
            PrepareCoupon("Adm", documentNumber, 0m);
            return BuildResult(_tef.Adm(documentNumber), documentNumber);
        });

    public ServiceResult<TefOperation> StartActivation() =>
        StartOperation(OperationType.Activation, null, () =>
        {
            PrepareCoupon("Atv", string.Empty, 0m);
            return BuildResult(_tef.Atv(), null);
        });

    public ServiceResult<TefOperation> StartMobileRecharge(string documentNumber) =>
        StartOperation(OperationType.MobileRecharge, documentNumber, () =>
        {
            PrepareCoupon("Cel", documentNumber, 0m);
            return BuildResult(_tef.RecargaCelular(documentNumber), documentNumber);
        });

    public ServiceResult<TefOperation> StartBankingCorrespondent(string documentNumber) =>
        StartOperation(OperationType.BankingCorrespondent, documentNumber, () =>
        {
            PrepareCoupon("Cbc", documentNumber, 0m);
            return BuildResult(_tef.CorrespondenteBancario(documentNumber), documentNumber);
        });

    public ServiceResult<TefOperation> StartBankingCorrespondentRecharge(string documentNumber) =>
        StartOperation(OperationType.BankingCorrespondentRecharge, documentNumber, () =>
        {
            PrepareCoupon("Cbc", documentNumber, 0m);
            return BuildResult(_tef.CorrespondenteBancarioRecarga(documentNumber), documentNumber);
        });

    /// <summary>Function 130 (all pending) or 131 (pending of a specific document).</summary>
    public ServiceResult<TefOperation> StartPendingTransactions(string documentNumber, bool specificDocument) =>
        StartOperation(OperationType.PendingTransactions, documentNumber, () =>
        {
            PrepareCoupon("Fnc", documentNumber, 0m);
            var code = _tef.FuncaoExecutar(specificDocument ? 131 : 130, documentNumber);
            return BuildResult(code, documentNumber) with
            {
                PendingTransactions = TefResultMapper.MapPendingTransactions(_tef.gCupomVenda.Transacoes)
            };
        });

    public ServiceResult<TefOperation> StartOpenField(OpenFieldRequest request) =>
        StartOperation(OperationType.OpenField, null, () =>
        {
            if (TryGetPinPadError(out var pinPadError))
                return pinPadError;

            PrepareCoupon("Lca", NewDocumentNumber(), 0m);
            var value = _tef.LeituraCampoAberto(new CampoAberto
            {
                MensagemExibidaPinPad = request.Message,
                TamanhoMinimo = request.MinLength,
                TamanhoMaximo = request.MaxLength,
                TempoEsperaInatividade = request.InactivityTimeoutSeconds
            });
            return CapturedValueResult(value);
        });

    public ServiceResult<TefOperation> StartPinPadDocument(PinPadDocumentRequest request) =>
        StartOperation(OperationType.PinPadDocument, null, () =>
        {
            if (TryGetPinPadError(out var pinPadError))
                return pinPadError;

            _current?.SetMessage(request.DocumentType == PersonDocumentType.Cpf
                ? "Digitar o CPF no PinPad e depois confirmar"
                : "Digitar o CNPJ em 2 partes no PinPad: 8 primeiros dígitos e depois os 6 últimos");

            // Direct pinpad read: blocks inside CliSiTef until the customer types; cannot be interrupted.
            var value = _tef.CpfCnpjCapturar(request.DocumentType == PersonDocumentType.Cpf);
            return CapturedValueResult(value);
        });

    private ServiceResult<TefOperation> StartOperation(OperationType type, string? documentNumber, Func<TefOperationResult> body)
    {
        if (!IsInitialized())
            return NotInitializedResult<TefOperation>();
        if (!_gate.Wait(0))
            return BusyResult<TefOperation>();

        var operation = new TefOperation(type, documentNumber);
        _current = operation;
        Remember(operation);
        _logger.LogInformation("Operation {OperationId} {Type} started (document {Document})", operation.Id, type, documentNumber);

        _ = _worker.InvokeAsync(() =>
        {
            try
            {
                operation.MarkRunning();
                var result = body();
                operation.Complete(result);
                _logger.LogInformation("Operation {OperationId} finished with code {Code}", operation.Id, result.ReturnCode);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Operation {OperationId} failed", operation.Id);
                operation.Fail($"Erro inesperado ao executar a operação: {ex.Message}");
            }
            finally
            {
                _current = null;
                _gate.Release();
            }
        });

        return new ServiceResult<TefOperation>(operation);
    }

    private void Remember(TefOperation operation)
    {
        _operations[operation.Id] = operation;
        _history.Enqueue(operation.Id);
        while (_history.Count > MaxHistory && _history.TryDequeue(out var oldest))
            _operations.TryRemove(oldest, out _);
    }

    private void PrepareCoupon(string operationType, string documentNumber, decimal amount)
    {
        // Lib.CliSitef requires both objects: ContinuarRequisicao writes fields into gTefTransacao
        // even for operations that do not create a transaction (e.g. ATV).
        _tef.gCupomVenda = new Cupom
        {
            TipoOperacao = operationType,
            DocumentoVinculado = documentNumber,
            ValorTotal = amount
        };
        _tef.gTefTransacao = new TefTransacao
        {
            DocumentoVinculado = documentNumber,
            ValorTransacao = amount
        };
    }

    private TefOperationResult BuildResult(int code, string? documentNumber)
    {
        var transactions = _tef.gCupomVenda?.Transacoes.Count > 0
            ? TefResultMapper.MapTransactions(_tef.gCupomVenda.Transacoes)
            : _tef.gTefTransacao?.Retornos.Count > 0
                ? [TefResultMapper.MapTransaction(_tef.gTefTransacao)]
                : [];

        return new TefOperationResult
        {
            Success = code == 0,
            ReturnCode = code,
            Message = code == 0 ? "Operação realizada com sucesso." : DescribeOperation(code),
            DocumentNumber = documentNumber,
            Transactions = transactions
        };
    }

    private TefOperationResult CapturedValueResult(string? value)
    {
        var captured = value?.Trim();
        var success = !string.IsNullOrEmpty(captured);
        return new TefOperationResult
        {
            Success = success,
            ReturnCode = success ? 0 : -2,
            Message = success ? "Valor capturado com sucesso." : "Nenhum valor capturado no PinPad.",
            CapturedValue = success ? captured : null,
            Transactions = _tef.gCupomVenda?.Transacoes.Count > 0
                ? TefResultMapper.MapTransactions(_tef.gCupomVenda.Transacoes)
                : []
        };
    }

    private bool TryGetPinPadError(out TefOperationResult error)
    {
        var code = _tef.VerificarPinpad();
        error = new TefOperationResult { Success = false, ReturnCode = code, Message = "PinPad não responde: " + DescribePinPad(code) };
        return code <= 0;
    }

    #endregion

    #region Lib.CliSitef events (always raised on the worker thread)

    private void OnMessageClient(string message, int milliseconds, TefFuncaoInterativa? _)
    {
        _current?.SetMessage(message);
    }

    private void OnVerifyInterruption(TefFuncaoInterativa request)
    {
        request.Interromper = _current?.CancelRequested ?? false;
    }

    private void OnCallPanelQrCode(TefFuncaoInterativa request)
    {
        if (request.FormAberto || string.IsNullOrWhiteSpace(request.Mensagem))
            return;

        _current?.SetQrCode(request.Titulo, request.Mensagem);
        request.FormAberto = true;
    }

    private void OnClosePanelQrCode(TefFuncaoInterativa request)
    {
        _current?.ClearQrCode();
        request.FormAberto = false;
        request.FormFechar = false;
    }

    private void OnCallForm(TefFuncaoInterativa request)
    {
        var operation = _current;
        if (operation is null)
        {
            request.Interromper = true;
            return;
        }

        switch (request.DataType)
        {
            case DataTypeEnum.Await:
                // Command 22: "press a key" notice. Over HTTP the message is exposed and the flow continues.
                operation.SetMessage(request.Mensagem);
                request.RespostaSitef = string.Empty;
                break;

            case DataTypeEnum.Confirmation:
                HandleConfirmation(operation, request);
                break;

            case DataTypeEnum.Menu:
                HandleMenu(operation, request);
                break;

            case DataTypeEnum.Numeric:
                HandleText(operation, request);
                break;

            case DataTypeEnum.Currency:
                HandleCurrency(operation, request);
                break;

            default:
                _logger.LogWarning("Unsupported interactive request {DataType} (field {FieldType})", request.DataType, request.TipoCampo);
                break;
        }
    }

    private void HandleConfirmation(TefOperation operation, TefFuncaoInterativa request)
    {
        var prompt = new TefPrompt
        {
            Type = PromptType.Confirmation,
            Command = 20,
            FieldType = request.TipoCampo,
            Message = request.Mensagem
        };

        var answer = operation.WaitForAnswer(prompt, a => TryParseYesNo(a.Value, out _) ? null : "Informe \"true\" (sim) ou \"false\" (não).", PromptTimeout);
        if (answer.Cancel)
        {
            request.Interromper = true;
            return;
        }

        // CliSiTef: "0" = yes, "1" = no. "Back" is treated as "no" (command 20 has no previous step).
        var yes = !answer.Back && TryParseYesNo(answer.Value, out var parsed) && parsed;
        request.RespostaSitef = yes ? "0" : "1";
    }

    private void HandleMenu(TefOperation operation, TefFuncaoInterativa request)
    {
        var options = ParseMenu(request.ItensMenu);
        var prompt = new TefPrompt
        {
            Type = PromptType.Menu,
            Command = 21,
            FieldType = request.TipoCampo,
            Title = request.Titulo,
            Options = options
        };

        var answer = operation.WaitForAnswer(prompt, a =>
        {
            var value = a.Value?.Trim();
            return options.Any(o => o.Code == value)
                ? null
                : $"Opção inválida. Opções disponíveis: {string.Join(", ", options.Select(o => o.Code))}.";
        }, PromptTimeout);

        if (ApplyNavigation(request, answer))
            return;
        request.RespostaSitef = answer.Value!.Trim();
    }

    private void HandleText(TefOperation operation, TefFuncaoInterativa request)
    {
        var isSupervisorPassword = request.TipoCampo == SupervisorPasswordFieldType;
        var prompt = new TefPrompt
        {
            Type = PromptType.Text,
            Command = 30,
            FieldType = request.TipoCampo,
            Title = request.Titulo,
            MinLength = request.TamanhoMinimo,
            MaxLength = request.TamanhoMaximo,
            Masked = isSupervisorPassword
        };

        var answer = operation.WaitForAnswer(prompt, a =>
        {
            var value = a.Value ?? string.Empty;
            if (request.TamanhoMinimo > 0 && value.Length < request.TamanhoMinimo)
                return $"O valor deve ter no mínimo {request.TamanhoMinimo} caractere(s).";
            if (request.TamanhoMaximo > 0 && value.Length > request.TamanhoMaximo)
                return $"O valor deve ter no máximo {request.TamanhoMaximo} caractere(s).";
            if (isSupervisorPassword && !(int.TryParse(value, NumberStyles.None, Invariant, out var password) && password == _options.SupervisorPassword))
                return "Senha/Código Supervisor inválido.";
            return null;
        }, PromptTimeout);

        if (ApplyNavigation(request, answer))
            return;
        request.RespostaSitef = answer.Value ?? string.Empty;
    }

    private void HandleCurrency(TefOperation operation, TefFuncaoInterativa request)
    {
        var prompt = new TefPrompt
        {
            Type = PromptType.Currency,
            Command = 34,
            FieldType = request.TipoCampo,
            Title = request.Titulo,
            MinLength = request.TamanhoMinimo,
            MaxLength = request.TamanhoMaximo
        };

        var answer = operation.WaitForAnswer(prompt, a =>
            string.IsNullOrWhiteSpace(a.Value) || TryParseAmount(a.Value, out _)
                ? null
                : "Valor inválido. Exemplos: \"10.50\" ou \"10,50\".", PromptTimeout);

        if (ApplyNavigation(request, answer))
            return;

        // Same behavior as the WinForms sample: amount formatted with N2 in the TEF culture, empty when zero.
        request.RespostaSitef = TryParseAmount(answer.Value, out var amount) && amount > 0
            ? amount.ToString("N2", _culture)
            : string.Empty;
    }

    /// <returns>true when the answer was a navigation (cancel/back) and no value must be sent.</returns>
    private static bool ApplyNavigation(TefFuncaoInterativa request, PromptAnswer answer)
    {
        if (answer.Cancel)
        {
            request.Interromper = true;
            return true;
        }
        if (answer.Back)
        {
            request.Voltar = true;
            return true;
        }
        return false;
    }

    #endregion

    #region Helpers

    public static string NewDocumentNumber() => Random.Shared.Next(1, 1_000_000).ToString("000000", Invariant);

    private static IReadOnlyList<MenuOption> ParseMenu(string[]? items)
    {
        var options = new List<MenuOption>();
        if (items is null)
            return options;

        foreach (var raw in items)
        {
            var item = raw?.Trim();
            if (string.IsNullOrEmpty(item))
                continue;

            // CliSiTef format: "1:Text;2:Text;..."
            var separator = item.IndexOf(':');
            options.Add(separator > 0
                ? new MenuOption(item[..separator].Trim(), item[(separator + 1)..].Trim())
                : new MenuOption((options.Count + 1).ToString(Invariant), item));
        }
        return options;
    }

    private static bool TryParseYesNo(string? value, out bool result)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "true" or "sim" or "s" or "yes" or "y":
                result = true;
                return true;
            case "false" or "nao" or "não" or "n" or "no":
                result = false;
                return true;
            default:
                result = false;
                return false;
        }
    }

    private static bool TryParseAmount(string? value, out decimal amount)
    {
        amount = 0m;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var text = value.Trim();
        // "10,50" / "1.234,56" -> pt-BR; "10.50" -> invariant
        var culture = text.Contains(',') ? CultureInfo.GetCultureInfo("pt-BR") : Invariant;
        return decimal.TryParse(text, NumberStyles.Number, culture, out amount) && amount >= 0;
    }

    private bool IsInitialized()
    {
        lock (_statusSync)
            return _initialized;
    }

    private void SetInitializationStatus(bool initialized, int? code, string? message)
    {
        lock (_statusSync)
        {
            _initialized = initialized;
            _initializationCode = code;
            _initializationMessage = message;
            _initializedAt = initialized ? DateTimeOffset.Now : null;
        }
    }

    private ServiceResult<T> BusyResult<T>()
    {
        var current = _current;
        return ServiceResult<T>.Fail(TefServiceError.Busy, current is null
            ? "A CliSiTef está ocupada com outro comando. Tente novamente."
            : $"Já existe uma operação em andamento ({current.Id}).");
    }

    private ServiceResult<T> NotInitializedResult<T>()
    {
        string? message;
        lock (_statusSync)
            message = _initializationMessage;
        return ServiceResult<T>.Fail(TefServiceError.NotInitialized,
            "A CliSiTef não está inicializada." + (string.IsNullOrWhiteSpace(message) ? string.Empty : " " + message));
    }

    private TefConfig BuildTefConfig() => new()
    {
        Tef_PathArquivos = _cliSiTefFolder,
        Tef_Ip = _options.ServerIp,
        Tef_Empresa = _options.StoreId,
        Tef_EmpresaCnpj = _options.StoreCnpj,
        Tef_Terminal = _options.TerminalId,
        Tef_SoftwareHouseCnpj = _options.SoftwareHouseCnpj,
        Tef_PinPadPorta = _options.PinPadPort,
        Tef_PinPadMensagem = _options.PinPadMessage,
        Tef_PinPadVerificar = _options.PinPadCheck,
        Tef_PinPadQrCode = _options.PinPadQrCode,
        Tef_SenhaCodigoSupervisor = _options.SupervisorPassword,
        Tef_TipoComunicacaoExterna = _options.ExternalCommunicationType
    };

    /// <summary>Same default CliSiTef.ini created by the WinForms sample when the file does not exist.</summary>
    private void EnsureCliSiTefIni()
    {
        var path = Path.Combine(_cliSiTefFolder, "CliSiTef.ini");
        if (!_options.CreateIniIfMissing || File.Exists(path))
            return;

        _logger.LogWarning("CliSiTef.ini not found. Creating default file at {Path}", path);
        File.WriteAllLines(path,
        [
            "[PinPad]",
            "Tipo=Compartilhado",
            "",
            "[PinPadCompartilhado]",
            "Porta=" + _options.PinPadPort,
            "",
            "[SiTef]",
            "MantemConexaoAtiva=1",
            "TempoEsperaConexao=10",
            "",
            "[Geral]",
            "TransacoesAdicionaisHabilitadas=7;8;16;26;29;30;40;42;43;3014;3044;4178;",
            "TransacoesDesabilitadas=10;11;12;13;14;17;18;19;31;27;28;32;33;36;44;45;47;3031;3084;3086;3145;3165;3227;3480;3988;3989;",
            "",
            "[SrvCliSiTef]",
            "IpSiTef=" + _options.ServerIp,
            "",
            "[RecargaCelular]",
            ";0-nao solicita/1-Pinpad/2-PDV",
            "TipoConfirmacaoNumeroCelular=2",
            "HabilitaRecargaMultiConcessionaria=1"
        ]);
    }

    private string DescribeInitialization(int code)
    {
        var message = _tef.MensagemTef(code);
        return string.IsNullOrWhiteSpace(message) ? $"Falha ao inicializar a CliSiTef (código {code})." : message;
    }

    private string DescribeOperation(int code)
    {
        // Positive codes returned by the interactive flow mean the transaction was denied by the authorizer.
        if (code > 0)
            return $"Transação negada pelo autorizador (código {code}).";

        var message = _tef.MensagemTef(code);
        return string.IsNullOrWhiteSpace(message) ? $"Operação não concluída (código CliSiTef {code})." : message;
    }

    private static string DescribePinPad(int code) => code switch
    {
        > 0 => "PinPad conectado.",
        0 => "Não existe um PinPad conectado ao micro.",
        _ => "Biblioteca de acesso ao PinPad não encontrada."
    };

    #endregion
}
