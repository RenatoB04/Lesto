using DotNetEnv;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// Carregar o ficheiro .env da raiz do projeto
Env.TraversePath().Load();

// Configurar Autenticação JWT (Igual ao Identity)
var jwtSecret = Environment.GetEnvironmentVariable("JWT_SECRET");
if (string.IsNullOrWhiteSpace(jwtSecret))
{
    throw new InvalidOperationException("JWT_SECRET não está definida.");
}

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
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidAudience = builder.Configuration["Jwt:Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret))
    };
});

builder.Services.AddAuthorization(options =>
{
    // Política por omissão exige que o utilizador esteja autenticado
    options.AddPolicy("RequireAuth", policy => policy.RequireAuthenticatedUser());
});
builder.Services.AddHealthChecks();

// Adicionar o YARP lendo do appsettings.json
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

var instanceName = Environment.GetEnvironmentVariable("INSTANCE_NAME") ?? Environment.MachineName;
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Served-By"] = instanceName;
    await next();
});

app.UseAuthentication();
app.UseAuthorization();

// Mapear o Gateway
app.MapReverseProxy();
app.MapHealthChecks("/health/live",
    new HealthCheckOptions { Predicate = _ => false })
    .AllowAnonymous();

app.MapHealthChecks("/health/ready",
    new HealthCheckOptions { Predicate = _ => false })
    .AllowAnonymous();

app.Run();