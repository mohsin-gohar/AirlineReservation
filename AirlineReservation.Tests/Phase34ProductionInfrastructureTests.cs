using AirlineReservation.Extensions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace AirlineReservation.Tests;

// Phase 34 - multi-instance session/cache and shared data-protection key ring.
// These tests verify the real DI decision logic used by the application; they never claim a
// live Redis or multi-instance deployment was exercised.
public class Phase34ProductionInfrastructureTests
{
    private static IConfiguration Config(Dictionary<string, string?> values)
        => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Fact]
    public void Production_WithoutRedis_ThrowsBecauseCacheWouldBeSingleInstance()
    {
        var services = new ServiceCollection();
        var cfg = Config(new()
        {
            ["DataProtection:KeysPath"] = Path.Combine(Path.GetTempPath(), "skypulse-keys-test"),
        });

        var ex = Assert.Throws<InvalidOperationException>(() =>
            services.AddAirlineSessionAndCache(cfg, new FakeEnv(Environments.Production)));
        Assert.Contains("Redis", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Production_WithoutSharedKeysPath_ThrowsBecauseCookiesWouldNotDecryptAcrossInstances()
    {
        var services = new ServiceCollection();
        var cfg = Config(new() { ["ConnectionStrings:Redis"] = "127.0.0.1:6379" });

        var ex = Assert.Throws<InvalidOperationException>(() =>
            services.AddAirlineSessionAndCache(cfg, new FakeEnv(Environments.Production)));
        Assert.Contains("DataProtection:KeysPath", ex.Message);
    }

    [Fact]
    public void Production_WithRedisAndSharedKeys_RegistersRedisCacheAndPersistedKeyRing()
    {
        var keysPath = Path.Combine(Path.GetTempPath(), "skypulse-keys-" + Guid.NewGuid().ToString("N"));
        try
        {
            var services = new ServiceCollection();
            var cfg = Config(new()
            {
                ["ConnectionStrings:Redis"] = "127.0.0.1:6379",
                ["Redis:InstanceName"] = "airline-test:",
                ["DataProtection:KeysPath"] = keysPath,
                ["DataProtection:ApplicationName"] = "AirlineReservation.Tests",
            });

            services.AddAirlineSessionAndCache(cfg, new FakeEnv(Environments.Production));
            using var provider = services.BuildServiceProvider();

            var cache = provider.GetRequiredService<IDistributedCache>();
            Assert.StartsWith("RedisCache", cache.GetType().Name);

            // The data-protection key ring must actually materialise in the shared path.
            var protector = provider.GetRequiredService<IDataProtectionProvider>().CreateProtector("test");
            var roundTrip = protector.Unprotect(protector.Protect("session-cookie"));
            Assert.Equal("session-cookie", roundTrip);
            Assert.NotEmpty(Directory.GetFiles(keysPath, "key-*.xml"));
        }
        finally
        {
            TryDeleteDirectory(keysPath);
        }
    }

    [Fact]
    public void Development_WithoutRedis_UsesInMemoryCache()
    {
        var services = new ServiceCollection();
        services.AddAirlineSessionAndCache(Config(new()), new FakeEnv(Environments.Development));
        using var provider = services.BuildServiceProvider();

        var cache = provider.GetRequiredService<IDistributedCache>();
        Assert.Equal("MemoryDistributedCache", cache.GetType().Name);
    }

    [Fact]
    public void Development_WithRedisUrlKey_UsesRedisCache()
    {
        var services = new ServiceCollection();
        services.AddAirlineSessionAndCache(
            Config(new() { ["Redis:ConnectionString"] = "127.0.0.1:6379" }),
            new FakeEnv(Environments.Development));
        using var provider = services.BuildServiceProvider();

        Assert.StartsWith("RedisCache", provider.GetRequiredService<IDistributedCache>().GetType().Name);
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch
        {
            // Best-effort cleanup; key files are harmless test artifacts.
        }
    }

    private sealed class FakeEnv(string name) : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "AirlineReservation.Tests";
        public string WebRootPath { get; set; } = Path.Combine(Path.GetTempPath(), "skypulse-tests");
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = Path.Combine(Path.GetTempPath(), "skypulse-tests");
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
