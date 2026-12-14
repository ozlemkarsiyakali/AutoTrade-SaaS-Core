using AutoTrade.API.Filters;
using AutoTrade.API.Handlers;
using AutoTrade.API.Middlewares;
using AutoTrade.API.Providers;
using AutoTrade.Application;
using AutoTrade.Application.Configuration;
using AutoTrade.Domain.Entities;
using AutoTrade.Application.Interfaces;
using AutoTrade.Application.Validators;
using AutoTrade.Infrastructure;
using AutoTrade.Infrastructure.Persistence;
using AutoTrade.Infrastructure.Repository;
using AutoTrade.Infrastructure.Seeds;
using AutoTrade.Infrastructure.Services;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using System.IdentityModel.Tokens.Jwt;
using System.Text;
using AutoTrade.API.Services;


var builder = WebApplication.CreateBuilder(args);

// 1. Controller & Validation Filter
builder.Services.AddControllers(options =>
{
    options.Filters.Add<ValidationFilter>();
});

// JWT Option Binding
var tokenOptions = builder.Configuration.GetSection("TokenOptions").Get<CustomTokenOptions>()
    ?? throw new InvalidOperationException("TokenOptions section is missing in appsettings.json");

builder.Services.Configure<CustomTokenOptions>(builder.Configuration.GetSection("TokenOptions"));
// Hatalı token ayarıyla uygulama hiç başlamasın
if (Encoding.UTF8.GetByteCount(tokenOptions.SecurityKey) < 32)
    throw new InvalidOperationException("TokenOptions:SecurityKey en az 32 byte olmalı. 'dotnet user-secrets set' ile ayarlayın.");
if (string.IsNullOrWhiteSpace(tokenOptions.Issuer))
    throw new InvalidOperationException("TokenOptions:Issuer boş olamaz.");
if (tokenOptions.Audience.Count == 0)
    throw new InvalidOperationException("TokenOptions:Audience en az bir değer içermelidir.");



// 2. FluentValidation Kaydı
builder.Services.AddValidatorsFromAssemblyContaining<CreateVehicleBrandDtoValidator>();

// 3. AppDbContext & PostgreSQL Kaydı
builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection"));
});

// 4. Repository, Service & UnitOfWork Kayıtları
builder.Services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));
builder.Services.AddScoped(typeof(IService<>), typeof(Service<>));
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
builder.Services.AddScoped<IRoleService, RoleService>();

// Auth & Token Servis DI Kayıtları
builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddScoped<IAuthService, AuthService>();

builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddScoped<IPrivilegeGuard, PrivilegeGuard>();
// Custom Permission Policy DI Kayıtları
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionHandler>();
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

// Varsayılan reddet: [AllowAnonymous] ya da [HasPermission] olmayan her uç nokta giriş ister.
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// 5. Swagger & Bearer JWT Konfigürasyonu
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "AutoTrade SaaS API",
        Version = "v1"
    });

    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Sadece accessToken değerini yapıştırın (başına Bearer yazmayın)."
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = builder.Configuration.GetConnectionString("Redis")
        ?? "localhost:6379,abortConnect=false,connectTimeout=1000,syncTimeout=1000,asyncTimeout=1000";
    options.InstanceName = "AutoTrade_";
});

// Authentication & JwtBearer Service Registration
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
}).AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = tokenOptions.Issuer,
        ValidAudience = tokenOptions.Audience?.FirstOrDefault(),
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(tokenOptions.SecurityKey)),
        ClockSkew = TimeSpan.Zero
    };
});

// ==========================================
var app = builder.Build();
// ==========================================

app.UseCustomException();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

// Sıralama önemli: önce kimlik, sonra yetki
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// DB Migration + rol/izin/SuperAdmin seed
using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();

    var adminEmail = app.Configuration["SeedAdmin:Email"];
    var adminPassword = app.Configuration["SeedAdmin:Password"];
    if (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminPassword))
    {
        app.Logger.LogWarning("SeedAdmin:Email / SeedAdmin:Password tanımlı değil, ilk SuperAdmin oluşturulmayacak.");
    }

    await context.Database.MigrateAsync();
    await AppDbContextSeed.SeedAsync(context, hasher, adminEmail, adminPassword);
}

app.Run();