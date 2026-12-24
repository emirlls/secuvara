using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.FileProviders;
using Secuvara.Application.Reports;
using Secuvara.Server.Panel.Endpoints;
using Secuvara.Server.Storage;

namespace Secuvara.Server.Panel;

/// <summary>The web panel and its API.</summary>
internal static class PanelRegistration
{
    public const string CredentialsLimit = "credentials";

    private const int CredentialAttemptsPerMinute = 10;

    private static readonly string s_filesDirectory = Path.Combine(AppContext.BaseDirectory, "wwwroot");

    public static void AddPanel(this WebApplicationBuilder builder, PanelOptions options, string dataDirectory)
    {
        var address = options.GetAddress();

        builder.WebHost.UseKestrelHttpsConfiguration();
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Listen(address, options.Port, listen => ConfigureListener(listen, options));
        });

        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton(new PanelLink(options.HostNames.Count > 0 ? new Uri(options.PublicAddress) : null));
        builder.Services.AddPanelAuthentication();
        builder.Services.ConfigureHttpJsonOptions(json =>
        {
            json.SerializerOptions.Converters.Add(
                new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));

            // Refuses requests with missing values instead of failing on them later.
            json.SerializerOptions.RespectNullableAnnotations = true;
            json.SerializerOptions.RespectRequiredConstructorParameters = true;
        });
        builder.Services.Configure<HostFilteringOptions>(filter =>
        {
            filter.AllowedHosts = ["localhost", "127.0.0.1", "[::1]", .. options.HostNames];
            filter.IncludeFailureMessage = false;
        });
        builder.Services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy(CredentialsLimit, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress,
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = CredentialAttemptsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                }));
        });

        AddKeys(builder.Services, Path.Combine(dataDirectory, PrivateDirectory.Keys));
    }

    public static void UsePanel(this WebApplication app)
    {
        app.UseWhen(context => Entrance.Of(context) == Entrance.Panel, panel =>
        {
            panel.UseExceptionHandler(error => error.Run(context =>
                Results.Json(new ApiError("unexpected"), statusCode: StatusCodes.Status500InternalServerError)
                    .ExecuteAsync(context)));
            panel.UseMiddleware<PanelProtection>();
            panel.UseHostFiltering();

            if (Directory.Exists(s_filesDirectory))
            {
                panel.UseStaticFiles(new StaticFileOptions
                {
                    FileProvider = new PhysicalFileProvider(s_filesDirectory),

                    // The names of these files change with their content.
                    OnPrepareResponse = file => file.Context.Response.Headers.CacheControl =
                        file.Context.Request.Path.StartsWithSegments("/assets")
                            ? "public, max-age=31536000, immutable"
                            : "no-cache",
                });
            }
        });

        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
    }

    public static void MapPanel(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        api.MapSession();
        api.MapOwnAccount();
        api.MapIncidents();
        api.MapOverview();
        api.MapTrends();
        api.MapSensors();
        api.MapNetwork();
        api.MapReports();
        api.MapPentests();
        api.MapSelfTests();
        api.MapMail();
        api.MapSettings();
        api.MapRules();
        api.MapUsers();
        api.MapAudit();
        api.MapFallback(() => Results.NotFound()).AllowAnonymous();

        // Every other address is a page of the panel, which decides itself what to show.
        app.MapFallback((HttpResponse response) =>
        {
            response.Headers.CacheControl = "no-cache";
            return File.Exists(IndexFile)
                ? Results.File(IndexFile, "text/html; charset=utf-8")
                : Results.NotFound();
        }).AllowAnonymous();
    }

    private static string IndexFile => Path.Combine(s_filesDirectory, "index.html");

    private static void ConfigureListener(ListenOptions listen, PanelOptions options)
    {
        if (options.UsesHttps)
        {
            listen.UseHttps(LoadCertificate(options));
        }
    }

    private static X509Certificate2 LoadCertificate(PanelOptions options)
    {
        try
        {
            using var certificate = X509Certificate2.CreateFromPemFile(
                options.CertificatePath!, options.CertificateKeyPath!);

            // Windows cannot use a key that only exists in memory.
            return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pkcs12), password: null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or System.Security.Cryptography.CryptographicException)
        {
            throw new InvalidStartupFileException($"The certificate cannot be used. {exception.Message}", exception);
        }
    }

    // The keys protect session cookies. Without a fixed place, a restart would end all sessions.
    private static void AddKeys(IServiceCollection services, string directory)
    {
        PrivateDirectory.Prepare(directory);

        var protection = services.AddDataProtection()
            .SetApplicationName("Secuvara")
            .PersistKeysToFileSystem(new DirectoryInfo(directory));

        if (OperatingSystem.IsWindows())
        {
            // Bound to the machine and not to the account, which a new installation creates again. The
            // permissions of the directory keep other accounts away.
            protection.ProtectKeysWithDpapi(protectToLocalMachine: true);
        }
    }
}

/// <param name="Error">A code that the panel translates.</param>
internal sealed record ApiError(string Error);
