using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using FluentValidation;
using FluentValidation.Results;
using JwtAuth.API.Games;
using JwtAuth.API.Middleware;
using JwtAuth.Application.Configuration;
using JwtAuth.Application.Services;
using JwtAuth.Application.Validators;
using JwtAuth.Infrastructure;
using JwtAuth.Infrastructure.Configuration;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);
ValidateRequiredConfiguration(builder.Configuration);

var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
    ?? throw new InvalidOperationException("Configuration section 'Jwt' is required.");

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
    .ConfigureApiBehaviorOptions(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var failures = context.ModelState
            .Where(entry => entry.Value?.Errors.Count > 0)
            .SelectMany(entry => entry.Value!.Errors.Select(error =>
                new FluentValidation.Results.ValidationFailure(entry.Key, string.IsNullOrWhiteSpace(error.ErrorMessage)
                    ? "The supplied value is invalid."
                    : error.ErrorMessage)));
        throw new ValidationException(failures);
    };
});
builder.Services.AddValidatorsFromAssemblyContaining<RegisterRequestValidator>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Key)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = ClaimTypes.Name,
            RoleClaimType = ClaimTypes.Role
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments("/hubs/game"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            },
            OnChallenge = context =>
            {
                context.HandleResponse();
                return WriteAuthenticationErrorAsync(context.HttpContext, StatusCodes.Status401Unauthorized,
                    "Unauthorized", "A valid Bearer access token is required.");
            },
            OnForbidden = context => WriteAuthenticationErrorAsync(context.HttpContext,
                StatusCodes.Status403Forbidden, "Forbidden", "You are not allowed to access this resource.")
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddSignalR()
    .AddJsonProtocol(options => options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
var gameOptions = builder.Configuration.GetSection(GameOptions.SectionName).Get<GameOptions>() ?? new GameOptions();
builder.Services.AddSingleton(gameOptions);
builder.Services.AddSingleton<GameRoomRegistry>();
builder.Services.AddSingleton<GameConnectionTracker>();
builder.Services.AddScoped<GamePersistenceService>();
builder.Services.AddHostedService<GamePhaseTimerService>();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "JwtAuth API", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "Use Bearer authentication with your access token.",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        [new OpenApiSecurityScheme
        {
            Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
        }] = Array.Empty<string>()
    });
});

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? new[] { "http://localhost:4200" };

builder.Services.AddCors(options => options.AddPolicy("DefaultCors", policy =>
    policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = builder.Build();
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseSwagger();
app.UseSwaggerUI();

app.UseCors("DefaultCors");
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHub<GameHub>("/hubs/game");
app.MapGet("/", () => Results.Redirect("/swagger"));

app.Run();

static void ValidateRequiredConfiguration(IConfiguration configuration)
{
    var missingSettings = new List<string>();
    var connectionString = configuration.GetConnectionString("DefaultConnection");
    if (string.IsNullOrWhiteSpace(connectionString) ||
        connectionString.Equals("SET_VIA_CONNECTIONSTRINGS__DEFAULTCONNECTION", StringComparison.OrdinalIgnoreCase))
    {
        missingSettings.Add("ConnectionStrings:DefaultConnection");
    }

    var jwtKey = configuration[$"{JwtOptions.SectionName}:Key"];
    if (string.IsNullOrWhiteSpace(jwtKey) ||
        Encoding.UTF8.GetByteCount(jwtKey) < 32 ||
        jwtKey.Contains("LOCAL-ONLY-REPLACE", StringComparison.OrdinalIgnoreCase) ||
        jwtKey.StartsWith("<", StringComparison.Ordinal))
    {
        missingSettings.Add("Jwt:Key (at least 32 bytes)");
    }

    if (string.IsNullOrWhiteSpace(configuration[$"{JwtOptions.SectionName}:Issuer"]))
    {
        missingSettings.Add("Jwt:Issuer");
    }

    if (string.IsNullOrWhiteSpace(configuration[$"{JwtOptions.SectionName}:Audience"]))
    {
        missingSettings.Add("Jwt:Audience");
    }

    if (missingSettings.Count > 0)
    {
        throw new InvalidOperationException(
            $"Required application configuration is missing or invalid: {string.Join(", ", missingSettings)}. " +
            "Set these values in appsettings or environment variables. Values are intentionally not logged.");
    }
}

static Task WriteAuthenticationErrorAsync(HttpContext context, int statusCode, string title, string detail)
{
    context.Response.StatusCode = statusCode;
    return context.Response.WriteAsJsonAsync(new ProblemDetails
    {
        Status = statusCode,
        Title = title,
        Detail = detail,
        Extensions =
        {
            ["errors"] = null,
            ["traceId"] = context.TraceIdentifier
        }
    });
}

public partial class Program { }