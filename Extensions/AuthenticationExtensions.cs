using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using System.Text;

namespace AirlineReservation.Extensions
{
    public static class AuthenticationExtensions
    {
        public const string JwtAuthenticationScheme = JwtBearerDefaults.AuthenticationScheme;

        public static IServiceCollection AddAirlineAuthentication(
            this IServiceCollection services,
            IConfiguration configuration,
            IHostEnvironment environment)
        {
            var jwtKey = configuration["Jwt:Key"];

            if (string.IsNullOrWhiteSpace(jwtKey))
            {
                if (environment.IsProduction())
                {
                    throw new InvalidOperationException(
                        "JWT signing key 'Jwt:Key' is required in production. Configure a strong environment-provided secret (no known development default).");
                }

                jwtKey = "development-only-change-this-key-to-a-long-random-value"; // development only
            }

            // Strong key requirement; production must not use the known development placeholder.
            if (jwtKey.Length < 32 || (environment.IsProduction() && jwtKey.Contains("development-only", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("JWT signing key 'Jwt:Key' must be a strong secret of at least 32 characters and must not be a known development placeholder in production.");

            var issuer = configuration["Jwt:Issuer"] ?? (environment.IsProduction() ? null : "SkyPulse");
            var audience = configuration["Jwt:Audience"] ?? (environment.IsProduction() ? null : "SkyPulse");
            if (environment.IsProduction() && (string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(audience)))
                throw new InvalidOperationException("JWT 'Jwt:Issuer' and 'Jwt:Audience' are required in production.");

            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                        RequireSignedTokens = true,
                        RequireExpirationTime = true,
                        ValidIssuer = issuer,
                        ValidAudience = audience,
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
                        ClockSkew = TimeSpan.FromSeconds(30),
                    };
                });

            return services;
        }
    }
}
