using DotNetEnv;
using Microsoft.EntityFrameworkCore;
using OrderService.Data;
using OrderService.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// 1. Carregar variáveis do ficheiro .env na raiz do projeto
Env.NoClobber().TraversePath().Load();

var dbUser = Environment.GetEnvironmentVariable("POSTGRES_USER")
    ?? throw new InvalidOperationException("POSTGRES_USER não está definida.");

var dbPass = Environment.GetEnvironmentVariable("POSTGRES_PASSWORD")
    ?? throw new InvalidOperationException("POSTGRES_PASSWORD não está definida.");

var dbHost = Environment.GetEnvironmentVariable("DB_HOST")
    ?? throw new InvalidOperationException("DB_HOST não está definida.");

// 2. Construir a Connection String dinamicamente
var connectionString = $"Host={dbHost};Database=orderdb;Username={dbUser};Password={dbPass}";

builder.Services.AddDbContext<OrderDbContext>(options =>
    options.UseNpgsql(connectionString));

// 3. Configurar os Clientes HTTP (OSRM e Identity Service)

// Cliente para o Identity Service (Necessário para a validação do Estafeta)
var identityUrl = Environment.GetEnvironmentVariable("IDENTITY_API_URL")
    ?? throw new InvalidOperationException("IDENTITY_API_URL não está definida.");
builder.Services.AddHttpClient<IIdentityServiceClient, IdentityServiceClient>(client =>
{
    client.BaseAddress = new Uri(identityUrl);
    client.Timeout = TimeSpan.FromSeconds(10);
});

var osrmBaseUrl = Environment.GetEnvironmentVariable("OSRM_BASE_URL")
    ?? throw new InvalidOperationException("OSRM_BASE_URL não está definida.");
builder.Services.AddHttpClient<IOsrmService, OsrmService>(client =>
{
    client.BaseAddress = new Uri(osrmBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(15);
    client.DefaultRequestHeaders.Add("User-Agent", "LestoApp_UPCA/1.0");
});

// Cliente para o Nominatim (geocodificação de moradas em texto livre)
var nominatimBaseUrl = Environment.GetEnvironmentVariable("NOMINATIM_BASE_URL")
    ?? throw new InvalidOperationException("NOMINATIM_BASE_URL não está definida.");
builder.Services.AddHttpClient<IGeocodingService, NominatimGeocodingService>(client =>
{
    client.BaseAddress = new Uri(nominatimBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.Add("User-Agent", "LestoApp_UPCA/1.0");
});

// 4. Adicionar suporte para Controladores
builder.Services.AddControllers();

// 5. Configurar Autenticação JWT
var jwtSecret = Environment.GetEnvironmentVariable("JWT_SECRET");
if (string.IsNullOrWhiteSpace(jwtSecret))
{
    throw new InvalidOperationException("JWT_SECRET não está definida.");
}

var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException("Jwt:Issuer não está configurado.");
var jwtAudience = builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException("Jwt:Audience não está configurado.");

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtIssuer,
        ValidAudience = jwtAudience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),

        RoleClaimType = "http://schemas.microsoft.com/ws/2008/06/identity/claims/role"
    };
});

builder.Services.AddAuthorization();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<OrderDbContext>("database", tags: new[] { "ready" });

// Configurar Swagger com suporte para JWT
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new Microsoft.OpenApi.OpenApiInfo 
    { 
        Title = "Lesto Order API", 
        Version = "v1" 
    });

    c.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.OpenApiSecurityScheme
    {
        Description = "Insira o token JWT desta forma: Bearer {token}",
        Name = "Authorization",
        In = Microsoft.OpenApi.ParameterLocation.Header,
        Type = Microsoft.OpenApi.SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });

    c.AddSecurityRequirement(document => new Microsoft.OpenApi.OpenApiSecurityRequirement
    {
        [new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>()
    });
});

var app = builder.Build();

var instanceName = Environment.GetEnvironmentVariable("INSTANCE_NAME") ?? Environment.MachineName;
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Order-Instance"] = instanceName;
    await next();
});

// Ativar Swagger
app.UseSwagger();
app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "Lesto Order API v1"));

// 6. Aplicar migrações automaticamente no arranque
using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Migrations");
    MigrationRunner.MigrateWithRetry(() => context.Database.Migrate(), logger);
}

// 7. Configurar o Pipeline HTTP
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health/live",
    new HealthCheckOptions { Predicate = _ => false })
    .AllowAnonymous();

app.MapHealthChecks("/health/ready",
    new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") })
    .AllowAnonymous();

app.Run();