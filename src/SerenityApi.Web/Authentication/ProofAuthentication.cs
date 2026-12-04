using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using OpenIddict.Abstractions;
using OpenIddict.Validation;
using OpenIddict.Validation.AspNetCore;
using SerenityApi.Warehouse;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace SerenityApi.Authentication;

internal static class ProofAuthentication
{
    internal const string ClientId = "sapi-proof";
    internal const string RedirectUri = "https://client.example.test/callback";
    internal const string WebProbeClientId = "sapi-web-probe";
    internal const string WebProbeOrigin = "http://127.0.0.1:4173";
    internal const string WebProbeRedirectUri = WebProbeOrigin + "/callback";
    internal const string WebProbeCorsPolicy = "WebProbe";
    internal const string DotNetProbeClientId = "sapi-dotnet-probe";
    internal const string DotNetProbeRedirectUri = "http://127.0.0.1:4174/callback";
    internal const string WarehouseAudience = "warehouse-api";
    internal const string WarehouseScope = "warehouse.read";

    internal static void AddProofAuthentication(this IServiceCollection services)
    {
        services.AddDbContext<AuthDbContext>((provider, options) =>
        {
            var connection = provider.GetRequiredService<IConfiguration>()["ConnectionStrings:Default:ConnectionString"];
            options.UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", AuthDbContext.Schema));
            options.UseOpenIddict();
        });
        services.AddScoped<IApiPrincipalAdapter, ApiPrincipalAdapter>();
        services.AddScoped<AccountSignInGate>();
        services.AddSingleton<LoginSourceThrottle>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, WarehouseAuthorizationResultHandler>();
        services.AddHttpContextAccessor();
        services.Configure<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme, (CookieAuthenticationOptions options) =>
        {
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Events.OnCheckSlidingExpiration = async context =>
            {
                if (!context.ShouldRenew)
                    return;

                var gate = context.HttpContext.RequestServices.GetRequiredService<AccountSignInGate>();
                context.ShouldRenew = await gate.ResolveCookieAsync(
                    context.Principal,
                    context.HttpContext.RequestAborted) is not null;
            };
        });
        services.Configure<AntiforgeryOptions>(options => options.Cookie.SecurePolicy = CookieSecurePolicy.Always);
        services.AddCors(options => options.AddPolicy(WebProbeCorsPolicy, policy => policy
            .WithOrigins(WebProbeOrigin)
            .WithMethods(HttpMethods.Post)
            .WithHeaders(HeaderNames.Authorization, HeaderNames.ContentType)));

        services.AddOpenIddict()
            .AddCore(options => options.UseEntityFrameworkCore().UseDbContext<AuthDbContext>())
            .AddServer(options =>
            {
                options.SetAuthorizationEndpointUris("connect/authorize")
                    .SetTokenEndpointUris("connect/token")
                    .AllowAuthorizationCodeFlow()
                    .RequireProofKeyForCodeExchange()
                    .SetAccessTokenLifetime(TimeSpan.FromMinutes(5))
                    .AddDevelopmentSigningCertificate()
                    .AddDevelopmentEncryptionCertificate();
                options.Configure(server =>
                {
                    server.CodeChallengeMethods.Remove(CodeChallengeMethods.Plain);
                    server.PromptValues.Remove(PromptValues.Login);
                    server.PromptValues.Remove(PromptValues.SelectAccount);
                });
                options.UseAspNetCore()
                    .EnableAuthorizationEndpointPassthrough()
                    .EnableTokenEndpointPassthrough();
            })
            .AddValidation(options =>
            {
                options.UseLocalServer();
                options.AddAudiences(WarehouseAudience);
                options.UseAspNetCore()
                    .DisableAccessTokenExtractionFromBodyForm()
                    .DisableAccessTokenExtractionFromQueryString();
                options.AddEventHandler<OpenIddictValidationEvents.ProcessAuthenticationContext>(handler => handler
                    .UseScopedHandler<ResolveBearerPrincipal>()
                    .SetOrder(OpenIddictValidationHandlers.ValidateAccessToken.Descriptor.Order + 1_000));
            });

        services.AddAuthorizationBuilder().AddPolicy(WarehouseEndpoint.ReadPolicy, policy => policy
            .AddAuthenticationSchemes(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .RequireAssertion(context => context.User.HasScope(WarehouseScope)));
    }
}
