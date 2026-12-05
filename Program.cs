using AirlineReservation.Extensions;
using Microsoft.Extensions.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAirlineReservation(builder.Configuration, builder.Environment);
builder.Services.AddAirlineAuthentication(builder.Configuration, builder.Environment);

var app = builder.Build();

// Forwarded headers are honoured ONLY for explicitly trusted proxies/networks. Trusting
// arbitrary forwarded headers would let clients spoof their scheme/IP, so the networks must
// be configured deliberately (e.g. "ForwardedHeaders:KnownProxies" / "KnownNetworks").
// When unconfigured, forwarded headers are not processed at all.
var knownProxies = builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
var knownNetworks = builder.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [];
if (knownProxies.Length > 0 || knownNetworks.Length > 0)
{
    var forwardedOptions = new Microsoft.AspNetCore.Builder.ForwardedHeadersOptions
    {
        ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
                         | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto
    };
    forwardedOptions.ForwardLimit = 1;
    foreach (var p in knownProxies) forwardedOptions.KnownProxies.Add(System.Net.IPAddress.Parse(p));
    foreach (var n in knownNetworks)
    {
        var parts = n.Split('/');
        forwardedOptions.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(System.Net.IPAddress.Parse(parts[0]), parts.Length > 1 ? int.Parse(parts[1]) : 32));
    }
    app.UseForwardedHeaders(forwardedOptions);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/Home/StatusPage", "?code={0}");
app.UseRateLimiter();

// Security headers (Aptech compliance): applied to every response.
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "SAMEORIGIN";
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    headers["Permissions-Policy"] = "geolocation=(), camera=(), microphone=()";
    if (!context.Request.IsHttps)
    {
        // Only assert HSTS over HTTPS to avoid locking out plain-HTTP local development.
    }
    else
    {
        headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
    }
    await next();
});

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapControllerRoute("areas", "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");

app.Run();
