using System.Text.RegularExpressions;
using Api.CliSiTef.Models;
using Api.CliSiTef.Services;

namespace Api.CliSiTef.Endpoints;

public static partial class TefEndpoints
{
    private const int MaxLongPollSeconds = 30;

    [GeneratedRegex("^[0-9]{1,20}$")]
    private static partial Regex DocumentNumberRegex();

    public static IEndpointRouteBuilder MapTefEndpoints(this IEndpointRouteBuilder app)
    {
        var tef = app.MapGroup("/api/tef").WithTags("TEF");

        // ---- Status / administration -------------------------------------------------------
        tef.MapGet("/status", (TefService service) => Results.Ok(service.GetStatus()))
            .WithSummary("Status da inicialização da CliSiTef e se há operação em andamento.");

        tef.MapGet("/configuration", (TefService service) => Results.Ok(service.GetConfiguration()))
            .WithSummary("Configuração TEF em uso (somente leitura; a senha do supervisor não é retornada).");

        tef.MapPost("/initialize", async (TefService service) => ToHttp(await service.InitializeAsync(), Results.Ok))
            .WithSummary("(Re)inicializa a CliSiTef com os parâmetros configurados.");

        tef.MapGet("/pinpad", async (TefService service) => ToHttp(await service.CheckPinPadAsync(), Results.Ok))
            .WithSummary("Verifica se o pinpad está conectado.");

        // ---- Operations (asynchronous: returns 202 + operation to be polled) --------------
        var operations = tef.MapGroup("/operations");

        operations.MapPost("/sale", (SaleRequest request, TefService service) =>
            {
                var errors = new Dictionary<string, string[]>();
                if (request.Amount <= 0)
                    errors["amount"] = ["O valor deve ser maior que zero."];
                else if (decimal.Round(request.Amount, 2) != request.Amount)
                    errors["amount"] = ["O valor deve ter no máximo 2 casas decimais."];
                if (!TryResolveDocument(request.DocumentNumber, errors, out var document) || errors.Count > 0)
                    return Results.ValidationProblem(errors);
                return Accepted(service.StartSale(request, document));
            })
            .WithSummary("Pagamento com cartão / carteira digital (CRT).");

        operations.MapPost("/cancellation", (CancellationRequest request, TefService service) =>
                WithDocument(request.DocumentNumber, doc => service.StartCancellation(request, doc)))
            .WithSummary("Cancelamento de uma transação anterior (CNC).");

        operations.MapPost("/administrative", (DocumentRequest? request, TefService service) =>
                WithDocument(request?.DocumentNumber, service.StartAdministrative))
            .WithSummary("Menu administrativo (ADM): reimpressão, relatórios etc.");

        operations.MapPost("/activation", (TefService service) => Accepted(service.StartActivation()))
            .WithSummary("Teste de ativação (ATV).");

        operations.MapPost("/mobile-recharge", (DocumentRequest? request, TefService service) =>
                WithDocument(request?.DocumentNumber, service.StartMobileRecharge))
            .WithSummary("Recarga de celular (função 300).");

        operations.MapPost("/banking-correspondent", (DocumentRequest? request, TefService service) =>
                WithDocument(request?.DocumentNumber, service.StartBankingCorrespondent))
            .WithSummary("Correspondente bancário (função 310).");

        operations.MapPost("/banking-correspondent-recharge", (DocumentRequest? request, TefService service) =>
                WithDocument(request?.DocumentNumber, service.StartBankingCorrespondentRecharge))
            .WithSummary("Recarga via correspondente bancário (função 669).");

        operations.MapPost("/pending-transactions", (DocumentRequest? request, TefService service) =>
                WithDocument(request?.DocumentNumber, doc =>
                    service.StartPendingTransactions(doc, specificDocument: !string.IsNullOrWhiteSpace(request?.DocumentNumber))))
            .WithSummary("Lista as transações pendentes (função 130, ou 131 quando documentNumber for informado).");

        operations.MapPost("/open-field", (OpenFieldRequest request, TefService service) =>
            {
                var errors = new Dictionary<string, string[]>();
                if (request.MinLength < 0 || request.MaxLength <= 0 || request.MinLength > request.MaxLength)
                    errors["length"] = ["Informe minLength >= 0 e maxLength > 0, com minLength <= maxLength."];
                if (request.InactivityTimeoutSeconds < 0)
                    errors["inactivityTimeoutSeconds"] = ["Informe um valor >= 0."];
                return errors.Count > 0 ? Results.ValidationProblem(errors) : Accepted(service.StartOpenField(request));
            })
            .WithSummary("Lê um valor digitado no pinpad (CPF, CNPJ, telefone, código...) - função 789.");

        operations.MapPost("/pinpad-document", (PinPadDocumentRequest request, TefService service) =>
                Accepted(service.StartPinPadDocument(request)))
            .WithSummary("Lê o CPF/CNPJ diretamente no pinpad (ObtemDadoPinPadDiretoEx). Não pode ser cancelada.");

        operations.MapGet("/current", (TefService service) =>
                service.GetCurrentOperation() is { } op ? Results.Ok(op.ToResponse()) : Results.NoContent())
            .WithSummary("Operação em andamento (204 quando ocioso).");

        operations.MapGet("/{id:guid}", async (Guid id, long? knownVersion, int? waitSeconds, TefService service, CancellationToken ct) =>
            {
                var operation = service.GetOperation(id);
                if (operation is null)
                    return OperationNotFound(id);

                if (knownVersion.HasValue && waitSeconds is > 0)
                {
                    var wait = TimeSpan.FromSeconds(Math.Min(waitSeconds.Value, MaxLongPollSeconds));
                    await operation.WaitForChangeAsync(knownVersion.Value, wait, ct);
                }
                return Results.Ok(operation.ToResponse());
            })
            .WithSummary("Estado da operação. Long polling: ?knownVersion={version}&waitSeconds=25 retorna assim que algo mudar.");

        operations.MapPost("/{id:guid}/answer", (Guid id, PromptAnswerRequest request, TefService service) =>
            {
                var operation = service.GetOperation(id);
                if (operation is null)
                    return OperationNotFound(id);

                var result = operation.SubmitAnswer(request.PromptId, new PromptAnswer(request.Value, request.Back, request.Cancel));
                return result.Status switch
                {
                    SubmitAnswerStatus.Accepted => Results.Ok(operation.ToResponse()),
                    SubmitAnswerStatus.Invalid => Results.Problem(result.Error, statusCode: StatusCodes.Status422UnprocessableEntity, title: "Resposta inválida"),
                    _ => Results.Problem(result.Error, statusCode: StatusCodes.Status409Conflict, title: "Nenhuma pergunta pendente")
                };
            })
            .WithSummary("Responde o prompt atual (menu, confirmação, valor digitado).");

        operations.MapPost("/{id:guid}/cancel", (Guid id, TefService service) =>
            {
                var operation = service.GetOperation(id);
                if (operation is null)
                    return OperationNotFound(id);

                return operation.RequestCancel()
                    ? Results.Accepted($"/api/tef/operations/{id}", operation.ToResponse())
                    : Results.Problem("A operação já foi finalizada.", statusCode: StatusCodes.Status409Conflict);
            })
            .WithSummary("Solicita a interrupção. A CliSiTef para no próximo ponto de interrupção (leitura do cartão, senha, QR Code, prompt).");

        // ---- Pending transactions (synchronous) -------------------------------------------
        tef.MapPost("/pending/confirm", async (PendingFinalizeRequest request, TefService service) =>
                await FinalizePending(request, service, confirm: true))
            .WithSummary("Confirma as transações pendentes de um documento (vendas feitas com confirm=false ou listadas como pendentes).");

        tef.MapPost("/pending/undo", async (PendingFinalizeRequest request, TefService service) =>
                await FinalizePending(request, service, confirm: false))
            .WithSummary("Desfaz as transações pendentes de um documento.");

        return app;
    }

    private static async Task<IResult> FinalizePending(PendingFinalizeRequest request, TefService service, bool confirm)
    {
        if (string.IsNullOrWhiteSpace(request.DocumentNumber) || !DocumentNumberRegex().IsMatch(request.DocumentNumber))
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["documentNumber"] = ["Informe o número do documento (somente dígitos, até 20)."]
            });

        var result = await service.FinalizePendingAsync(request.DocumentNumber, request.FiscalDateTime, confirm);
        return ToHttp(result, message => Results.Ok(new { message }));
    }

    private static IResult WithDocument(string? documentNumber, Func<string, ServiceResult<TefOperation>> start)
    {
        var errors = new Dictionary<string, string[]>();
        return TryResolveDocument(documentNumber, errors, out var document)
            ? Accepted(start(document))
            : Results.ValidationProblem(errors);
    }

    /// <summary>Uses the informed document number or generates one (same behavior as the WinForms sample).</summary>
    private static bool TryResolveDocument(string? documentNumber, Dictionary<string, string[]> errors, out string document)
    {
        if (string.IsNullOrWhiteSpace(documentNumber))
        {
            document = TefService.NewDocumentNumber();
            return true;
        }

        document = documentNumber.Trim();
        if (DocumentNumberRegex().IsMatch(document))
            return true;

        errors["documentNumber"] = ["O número do documento deve conter somente dígitos (até 20)."];
        return false;
    }

    private static IResult Accepted(ServiceResult<TefOperation> result) =>
        ToHttp(result, op => Results.Accepted($"/api/tef/operations/{op.Id}", op.ToResponse()));

    private static IResult ToHttp<T>(ServiceResult<T> result, Func<T, IResult> onSuccess) => result.Error switch
    {
        TefServiceError.None => onSuccess(result.Value!),
        TefServiceError.Busy => Results.Problem(result.Message, statusCode: StatusCodes.Status409Conflict, title: "CliSiTef ocupada"),
        TefServiceError.NotInitialized => Results.Problem(result.Message, statusCode: StatusCodes.Status503ServiceUnavailable, title: "CliSiTef não inicializada"),
        TefServiceError.NotFound => Results.Problem(result.Message, statusCode: StatusCodes.Status404NotFound),
        _ => Results.Problem(result.Message, statusCode: StatusCodes.Status400BadRequest)
    };

    private static IResult OperationNotFound(Guid id) =>
        Results.Problem($"Operação {id} não encontrada (o histórico mantém as últimas 50 operações).", statusCode: StatusCodes.Status404NotFound);
}
