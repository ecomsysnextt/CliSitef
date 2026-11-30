using System.Globalization;
using System.Text.Json.Serialization;
using Api.CliSiTef.Configuration;
using Api.CliSiTef.Endpoints;
using Api.CliSiTef.Infrastructure;
using Api.CliSiTef.Services;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    // Keeps appsettings.json resolution stable when running as a Windows Service
    // (TefService changes the working directory to the CliSiTef folder).
    ContentRootPath = AppContext.BaseDirectory
});

builder.Host.UseWindowsService(options => options.ServiceName = "CliSiTefApi");

builder.Services.Configure<TefOptions>(builder.Configuration.GetSection(TefOptions.SectionName));
builder.Services.Configure<ApiSecurityOptions>(builder.Configuration.GetSection(ApiSecurityOptions.SectionName));

builder.Services.AddSingleton<TefService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<TefService>());

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
});
builder.Services.AddProblemDetails();
var apiSecurity = builder.Configuration.GetSection(ApiSecurityOptions.SectionName).Get<ApiSecurityOptions>() ?? new();

builder.Services.AddOpenApi(options =>
{
    // Adds the "Authorize" button (X-Api-Key header) to Swagger UI when the API key is enabled
    if (!string.IsNullOrEmpty(apiSecurity.ApiKey))
        options.AddDocumentTransformer<ApiKeyOpenApiTransformer>();
});

var allowedOrigins = apiSecurity.AllowedOrigins;
if (allowedOrigins.Length > 0)
{
    builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
        .WithOrigins(allowedOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()));
}

var tefCulture = CultureInfo.GetCultureInfo(builder.Configuration[$"{TefOptions.SectionName}:{nameof(TefOptions.Culture)}"] ?? "pt-BR");
CultureInfo.DefaultThreadCurrentCulture = tefCulture;
CultureInfo.DefaultThreadCurrentUICulture = tefCulture;

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
if (allowedOrigins.Length > 0)
    app.UseCors();
app.UseMiddleware<ApiKeyMiddleware>();

app.MapOpenApi();

// Swagger UI (interactive test page) - enabled by Api:EnableSwagger (true in Development)
if (builder.Configuration.GetValue<bool>($"{ApiSecurityOptions.SectionName}:{nameof(ApiSecurityOptions.EnableSwagger)}"))
{
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "Api.CliSiTef v1");
        options.RoutePrefix = "swagger";
        options.DocumentTitle = "Api.CliSiTef";
    });
}

app.MapTefEndpoints();

app.Run();
