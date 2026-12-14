using AvaBot.Infra.Interfaces.Repository;
using System.Text;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using AvaBot.Infra.Context;
using FluentValidation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using ModelContextProtocol.Protocol;
using AvaBot.Application;
using AvaBot.Application.Services;
using AvaBot.API.Auth;
using AvaBot.API.Database;
using AvaBot.API.Mcp;
using AvaBot.API.Validators;
using AvaBot.Application.Services.AgentFunctions;
using AvaBot.API.WebSocket;
using AvaBot.Infra.Interfaces.AppServices;

AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

var builder = WebApplication.CreateBuilder(args);

// Logging — troca o provider de console padrao (sem timestamp) por um com data/hora em cada linha
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(options =>
{
    options.TimestampFormat = "yyyy-MM-dd HH:mm:ss.fff ";
    options.SingleLine = true;
});
builder.Logging.AddConfiguration(builder.Configuration.GetSection("Logging"));

// DI
builder.Services.AddAvaBotServices(builder.Configuration);

// Controllers. Feature 028: recurso fora do plano vira 403 num ponto so.
builder.Services.AddControllers(options => options.Filters.Add<AvaBot.API.Filters.PlanFeatureExceptionFilter>());
// Feature 032 (T033): nas rotas com dados de cartao ou CPF/CNPJ ([SensitivePayload]), um erro de model binding
// responde uma mensagem fixa, sem os detalhes do ModelState. Nao ha log de corpo de requisicao (UseHttpLogging).
builder.Services.PostConfigure<Microsoft.AspNetCore.Mvc.ApiBehaviorOptions>(options =>
    options.InvalidModelStateResponseFactory = AvaBot.API.Filters.SensitivePayloadAttribute.WrapFactory(options.InvalidModelStateResponseFactory));

// Validators: consumidos explicitamente pelos controllers (sem auto-validacao global)
builder.Services.AddValidatorsFromAssembly(typeof(Program).Assembly);

// Swagger
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "JWT token. Example: Bearer {token}",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

// Authentication
var jwtSecret = builder.Configuration["Auth:JwtSecret"]
    ?? throw new InvalidOperationException("Auth:JwtSecret is required");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret))
        };
        // O "sub" do token vira ClaimTypes.NameIdentifier (mapeamento padrao); User.GetUserId() le os dois.
        options.MapInboundClaims = true;
    })
    // Token de acesso do agente (feature 029): so vale em /mcp; o JWT do painel nao vale la.
    .AddScheme<AuthenticationSchemeOptions, AgentMcpTokenAuthenticationHandler>(AgentMcpTokenAuthenticationHandler.SchemeName, null);
builder.Services.AddAuthorization(options =>
{
    // Feature 036 (research R3): o [Authorize] padrao do painel exige o e-mail confirmado.
    options.DefaultPolicy = new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
        .RequireAuthenticatedUser()
        .AddRequirements(new EmailVerifiedRequirement())
        .Build();
    // Conta pendente: so auth/me e a confirmacao do e-mail.
    options.AddPolicy(EmailVerifiedRequirement.PendingEmailPolicy, policy =>
        policy.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme).RequireAuthenticatedUser());
    options.AddPolicy(AgentMcpTokenAuthenticationHandler.PolicyName, policy =>
        policy.AddAuthenticationSchemes(AgentMcpTokenAuthenticationHandler.SchemeName).RequireAuthenticatedUser());
});
builder.Services.AddScoped<IAuthorizationHandler, EmailVerifiedHandler>();
// Recusa por e-mail nao confirmado vira 403 com codigo "email_not_verified".
builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, EmailVerificationAuthorizationResultHandler>();
builder.Services.AddSingleton<JwtTokenIssuer>();
builder.Services.AddSingleton<ChatConnectionRegistry>();
// Feature 029: as funcoes do agente validam a entrada com os mesmos validators do painel.
builder.Services.AddScoped<IAgentFunctionInputValidator, AgentFunctionInputValidator>();

// Servidor MCP (features 017 e 029): Streamable HTTP sem estado em /mcp; uma ferramenta por funcao do
// catalogo do agente, sem agentId (o agente vem do token).
builder.Services.AddMcpServer(options =>
    {
        options.ServerInfo = new Implementation
        {
            Name = "avabot",
            Title = "AvaBot",
            Version = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "1.0.0"
        };
        options.ServerInstructions = McpServerInstructions.Text;
    })
    .WithHttpTransport()
    .WithTools(AgentFunctionCatalog.Default.ForToken().Select(f => (ModelContextProtocol.Server.McpServerTool)new AgentFunctionMcpTool(f)))
    .WithRequestFilters(filters =>
    {
        filters.AddCallToolFilter(McpSecretGuardFilter.Create());
        filters.AddCallToolFilter(McpToolExecutionFilter.Create());
    })
    .AddAuthorizationFilters();

// CORS
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        if (builder.Environment.IsDevelopment() || builder.Environment.EnvironmentName == "Docker")
        {
            policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader();
        }
    });
});

var app = builder.Build();

// Ambiente em execução (Development, Docker, Homolog ou Production; feature 024).
app.Logger.LogInformation("Ambiente: {Environment}", app.Environment.EnvironmentName);

// Pagamentos (feature 032): o ambiente do Asaas, nunca a chave. Sem chave, o pagamento fica desligado.
var asaasSettings = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<AvaBot.DTO.Settings.AsaasSettings>>().Value;
if (asaasSettings.IsConfigured)
    app.Logger.LogInformation("Asaas em {AsaasEnvironment} ({AsaasUrl})", asaasSettings.Environment, asaasSettings.ResolveApiUrl());
else
    app.Logger.LogWarning("Pagamento desligado: Asaas__ApiKey não configurado.");

// Banco de dados: aplica as migracoes EF pendentes antes de qualquer outro acesso (a partir de
// AddUsersAndAgentOwner). Bancos anteriores precisam de scripts/seed-ef-migrations-history.sql
// uma vez; sem ele a API nao sobe e o erro explica. Desliga-se com Database:MigrateOnStartup=false.
await StartupMigrator.MigrateAsync(app.Services, app.Configuration);


// Swagger
if (app.Environment.IsDevelopment() || app.Environment.EnvironmentName == "Docker")
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Atras do ingress-nginx e da Cloudflare: o Service e ClusterIP (so o ingress fala com a API),
// entao a API confia em X-Forwarded-For/Proto para ter o IP real do cliente e o esquema https.
var forwardedHeaders = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
};
forwardedHeaders.KnownNetworks.Clear();
forwardedHeaders.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedHeaders);

// No Kubernetes o ingress encaminha /api/* sem reescrever o caminho: PathBase=/api faz a API
// aceitar /api/agents (publico) e continuar aceitando /agents (chamadas internas).
var pathBase = app.Configuration["PathBase"];
if (!string.IsNullOrWhiteSpace(pathBase))
{
    app.UsePathBase(pathBase);
}

app.UseCors();

// WebSocket
app.UseWebSockets();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.MapChatWebSocket();

// Readiness do Kubernetes: 200 so quando o banco responde.
app.MapGet("/health", async (AvaBotContext db, CancellationToken ct) =>
        await db.Database.CanConnectAsync(ct)
            ? Results.Ok(new { status = "ok" })
            : Results.Json(new { status = "database_unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable))
    .AllowAnonymous();

app.MapMcp("/mcp").RequireAuthorization(AgentMcpTokenAuthenticationHandler.PolicyName);

app.Run();
