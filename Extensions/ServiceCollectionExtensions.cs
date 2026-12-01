using AirlineReservation.Data;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AirlineReservation.Extensions
{
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddAirlineReservation(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            services.AddControllersWithViews();

            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlServer(configuration.GetConnectionString("DefaultConnection")));

            services.AddDistributedMemoryCache();
            services.AddSession(options =>
            {
                options.Cookie.HttpOnly = true;
                options.Cookie.IsEssential = true;
            });

            services.AddScoped<ReservationService>();
            services.AddScoped<FlightSearchService>();
            services.AddSingleton<IPaymentGateway, SandboxPaymentGateway>();
            services.AddSingleton<INotificationDelivery, LoggingNotificationDelivery>();
            services.AddHostedService<ReservationBackgroundService>();
            services.AddHostedService<DbInitializer>();

            services.AddScoped<IPasswordHasher<Models.User>, PasswordHasher<Models.User>>();

            services.AddAuthorization(options =>
            {
                options.AddPolicy("Admin", policy => policy.RequireRole("Admin"));
                options.AddPolicy("Clerk", policy => policy.RequireRole("Clerk"));
                options.AddPolicy("AdminClerk", policy => policy.RequireRole("Admin", "Clerk"));
                options.AddPolicy("RegisteredUser", policy => policy.RequireRole("RegisteredUser"));
                options.AddPolicy("Guest", policy => policy.RequireRole("Guest"));
                options.AddPolicy("BookingAccess", policy => policy.RequireRole("Admin", "Clerk", "RegisteredUser"));
            });

            return services;
        }
    }
}
