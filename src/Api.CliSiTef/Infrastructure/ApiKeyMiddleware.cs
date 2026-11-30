using System.Security.Cryptography;
using System.Text;
using Api.CliSiTef.Configuration;
using Microsoft.Extensions.Options;

namespace Api.CliSiTef.Infrastructure;

/// <summary>Optional shared-key protection for /api routes (enabled when Api:ApiKey is filled).</summary>
public sealed class ApiKeyMiddleware(RequestDelegate next, IOptions<ApiSecurityOptions> options)
{
    private readonly byte[]? _expectedKey = string.IsNullOrEmpty(options.Value.ApiKey)
        ? null
        : Encoding.UTF8.GetBytes(options.Value.ApiKey);

    public async Task InvokeAsync(HttpContext context)
    {
        if (_expectedKey is null
            || !context.Request.Path.StartsWithSegments("/api")
            || HttpMethods.IsOptions(context.Request.Method))
        {
            await next(context);
            return;
        }

        var provided = context.Request.Headers[ApiSecurityOptions.ApiKeyHeader].ToString();
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(provided), _expectedKey))
        {
            await Results.Problem("Chave de API ausente ou inválida.", statusCode: StatusCodes.Status401Unauthorized)
                .ExecuteAsync(context);
            return;
        }

        await next(context);
    }
}
