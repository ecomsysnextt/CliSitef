namespace Api.CliSiTef.Configuration;

public sealed class ApiSecurityOptions
{
    public const string SectionName = "Api";

    public const string ApiKeyHeader = "X-Api-Key";

    /// <summary>When filled, every /api request must send the same value in the X-Api-Key header.</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Origins allowed by CORS (e.g. a web PDV running in the browser). Empty = CORS disabled.</summary>
    public string[] AllowedOrigins { get; set; } = [];

    /// <summary>Exposes the Swagger UI test page at /swagger.</summary>
    public bool EnableSwagger { get; set; }
}
