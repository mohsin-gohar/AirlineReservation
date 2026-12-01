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
                        "JWT signing key 'Jwt:Key' is required in production. Configure it via environment variable or user-secrets.");
                }

                jwtKey = "development-only-change-this-key-to-a-long-random-value";
            }

            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = false,
                        ValidateAudience = false,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
                    };
                });

            return services;
        }
    }
}
