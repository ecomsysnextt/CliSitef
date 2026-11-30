using System.Globalization;
using Api.CliSiTef.Models;
using Lib.CliSitef.Classes;

namespace Api.CliSiTef.Services;

/// <summary>
/// Converts the TefRetorno list produced by Lib.CliSitef (same codes as the .tef return files)
/// into the API response model. Field codes are documented in TefSoftwareExpress.ContinuarRequisicao.
/// </summary>
public static class TefResultMapper
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static IReadOnlyList<TefTransactionData> MapTransactions(IEnumerable<TefTransacao> transactions) =>
        transactions.Select(MapTransaction).ToArray();

    public static TefTransactionData MapTransaction(TefTransacao transaction)
    {
        var fields = transaction.Retornos
            .OrderBy(r => r.Codigo)
            .ThenBy(r => r.Indice)
            .ToArray();

        string? Get(int code, int index = 0) =>
            NullIfEmpty(fields.FirstOrDefault(f => f.Codigo == code && f.Indice == index)?.Valor);

        return new TefTransactionData
        {
            Id = transaction.IdentificadorTransacao,
            DocumentNumber = NullIfEmpty(transaction.DocumentoVinculado),
            Amount = transaction.ValorTransacao,
            OperationHeader = Get(0),
            SitefNsu = Get(13),
            HostNsu = Get(12),
            AuthorizationCode = Get(13, 1),
            TransactionDate = Get(22),
            TransactionTime = Get(23),
            AcquirerCode = Get(10),
            AcquirerName = Get(10, 1),
            CardBrandCode = Get(748, 1),
            CardBrandName = Get(748, 2),
            InstitutionName = Get(748),
            PaymentModality = Get(11),
            PaymentGroup = Get(731, 1) ?? Get(731),
            PaymentSubgroup = Get(732, 1) ?? Get(732),
            CardBin = Get(740, 1),
            CardLastDigits = Get(740, 2),
            NfceAcquirerCnpj = Get(600),
            NfceCardBrand = Get(601, 1) ?? Get(601),
            NfceAuthorizationNumber = Get(602),
            ControlCode = Get(27),
            CustomerReceipt = ReceiptLines(fields, 713),
            MerchantReceipt = ReceiptLines(fields, 715),
            Fields = fields.Select(f => new TefFieldValue(f.Codigo, f.Indice, f.Valor)).ToArray()
        };
    }

    /// <summary>Pending transactions returned by functions 130/131 (codes 800 to 806).</summary>
    public static IReadOnlyList<PendingTransaction> MapPendingTransactions(IEnumerable<TefTransacao> transactions)
    {
        var result = new List<PendingTransaction>();
        foreach (var transaction in transactions)
        {
            var total = transaction.Retornos.Find(r => r.Codigo == 800);
            if (total is null || !int.TryParse(total.Valor, out var count) || count <= 0)
                continue;

            var groups = transaction.Retornos
                .Where(r => r.Codigo is >= 801 and <= 806)
                .GroupBy(r => r.Indice)
                .OrderBy(g => g.Key);

            foreach (var group in groups)
            {
                string? Get(int code) => NullIfEmpty(group.FirstOrDefault(r => r.Codigo == code)?.Valor);

                var document = Get(801);
                if (document is null)
                    continue;

                int? functionCode = int.TryParse(Get(805), out var f) ? f : null;
                result.Add(new PendingTransaction
                {
                    DocumentNumber = document,
                    PaymentCouponId = int.TryParse(Get(802), out var id) ? id : null,
                    FiscalDate = Get(803),
                    FiscalTime = Get(804),
                    FunctionCode = functionCode,
                    FunctionDescription = functionCode.HasValue
                        ? new Cupom { FuncaoCodigo = functionCode.Value }.FuncaoDescricao
                        : null,
                    // Code 806 is written by Lib.CliSitef with ToString("N2") in pt-BR
                    Amount = decimal.TryParse(Get(806), NumberStyles.Number, PtBr, out var amount) ? amount : null
                });
            }
        }
        return result;
    }

    private static IReadOnlyList<string> ReceiptLines(IEnumerable<TefRetorno> fields, int code) =>
        fields.Where(f => f.Codigo == code)
            .OrderBy(f => f.Indice)
            .Select(f => Unquote(f.Valor))
            .ToArray();

    // Lib.CliSitef stores receipt lines wrapped in double quotes ("line")
    private static string Unquote(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;
        return value.Length >= 2 && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
