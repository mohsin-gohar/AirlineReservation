using AirlineReservation.Controllers;
using AirlineReservation.Data;
using AirlineReservation.DTOs;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace AirlineReservation.Tests;

/// <summary>Phase 31 — password-reset delivery and single-use token lifecycle.</summary>
public class Phase31PasswordResetDeliveryTests
{
    private sealed class CapturingDelivery : INotificationDelivery
    {
        public string? Email { get; private set; }
        public string? Token { get; private set; }
        public int PasswordResetSends { get; private set; }

        public Task<NotificationDeliveryResult> SendAsync(Notification notification, CancellationToken ct = default)
            => Task.FromResult(new NotificationDeliveryResult(true, null));

        public Task<NotificationDeliveryResult> SendPasswordResetAsync(string email, string resetToken, CancellationToken ct = default)
        {
            Email = email;
            Token = resetToken;
            PasswordResetSends++;
            return Task.FromResult(new NotificationDeliveryResult(true, null));
        }
    }

    private static ApplicationDbContext CreateDb(User? user = null)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        var db = new ApplicationDbContext(options);
        if (user is not null) { db.Users.Add(user); db.SaveChanges(); }
        return db;
    }

    private static AuthController CreateController(ApplicationDbContext db, CapturingDelivery delivery)
    {
        var hasher = new PasswordHasher<User>();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "unit-test-signing-key-0123456789abcdef",
            ["Jwt:Issuer"] = "SkyPulse",
            ["Jwt:Audience"] = "SkyPulse"
        }).Build();
        return new AuthController(db, hasher, config, delivery);
    }

    private static User ExistingUser()
    {
        var hasher = new PasswordHasher<User>();
        var user = new User { UserId = 1, Email = "reset@example.com", FirstName = "Rita", LastName = "Reset", Password = string.Empty };
        user.PasswordHash = hasher.HashPassword(user, "OriginalPass123!");
        return user;
    }

    [Fact]
    public async Task ForgotPassword_KnownEmail_StoresTokenAndSendsEmail()
    {
        await using var db = CreateDb(ExistingUser());
        var delivery = new CapturingDelivery();
        var controller = CreateController(db, delivery);

        var result = await controller.ForgotPassword(new ForgotPasswordRequest("reset@example.com"));

        Assert.IsType<OkObjectResult>(result);
        Assert.Equal(1, delivery.PasswordResetSends);
        Assert.Equal("reset@example.com", delivery.Email);
        Assert.False(string.IsNullOrWhiteSpace(delivery.Token));
        Assert.StartsWith("pwd-reset:1:", delivery.Token);

        var user = await db.Users.SingleAsync();
        Assert.NotNull(user.PasswordResetKey);
        Assert.NotNull(user.PasswordResetExpiry);
        Assert.True(user.PasswordResetExpiry > DateTime.UtcNow);
        Assert.True(PasswordResetTokenHelper.ValidateToken(user.PasswordResetKey, delivery.Token, user.UserId, user.PasswordResetExpiry));
    }

    [Fact]
    public async Task ForgotPassword_UnknownEmail_ReturnsSameGenericAnswerAndDoesNotSend()
    {
        await using var db = CreateDb();
        var delivery = new CapturingDelivery();
        var controller = CreateController(db, delivery);

        var result = await controller.ForgotPassword(new ForgotPasswordRequest("nobody@example.com"));

        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.Contains("If an account", ok.Value?.ToString());
        Assert.Equal(0, delivery.PasswordResetSends);
    }

    [Fact]
    public async Task ResetPassword_WithDeliveredToken_ChangesPasswordAndConsumesToken()
    {
        await using var db = CreateDb(ExistingUser());
        var delivery = new CapturingDelivery();
        var controller = CreateController(db, delivery);
        await controller.ForgotPassword(new ForgotPasswordRequest("reset@example.com"));

        var result = await controller.ResetPassword(new ResetPasswordRequest(delivery.Token!, "BrandNewPass123!"));

        Assert.IsType<OkObjectResult>(result.Result);
        var user = await db.Users.SingleAsync();
        Assert.Null(user.PasswordResetKey);
        Assert.Null(user.PasswordResetExpiry);
        var hasher = new PasswordHasher<User>();
        Assert.NotEqual(PasswordVerificationResult.Failed,
            hasher.VerifyHashedPassword(user, user.PasswordHash!, "BrandNewPass123!"));
    }

    [Fact]
    public async Task ResetPassword_ReusedToken_IsRejected()
    {
        await using var db = CreateDb(ExistingUser());
        var delivery = new CapturingDelivery();
        var controller = CreateController(db, delivery);
        await controller.ForgotPassword(new ForgotPasswordRequest("reset@example.com"));
        var token = delivery.Token!;

        Assert.IsType<OkObjectResult>((await controller.ResetPassword(new ResetPasswordRequest(token, "BrandNewPass123!"))).Result);
        var second = await controller.ResetPassword(new ResetPasswordRequest(token, "AnotherPass123!"));

        Assert.IsType<BadRequestObjectResult>(second.Result);
    }

    [Fact]
    public async Task ResetPassword_ExpiredToken_IsRejected()
    {
        var user = ExistingUser();
        user.PasswordResetKey = "pwd-reset:1:expired";
        user.PasswordResetExpiry = DateTime.UtcNow.AddMinutes(-1);
        await using var db = CreateDb(user);
        var controller = CreateController(db, new CapturingDelivery());

        var result = await controller.ResetPassword(new ResetPasswordRequest("pwd-reset:1:expired", "BrandNewPass123!"));

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task MvcForgotPassword_ThenResetPassword_ChangesPassword()
    {
        await using var db = CreateDb(ExistingUser());
        var delivery = new CapturingDelivery();
        var hasher = new PasswordHasher<User>();
        var mvc = new AccountController(db, hasher, delivery)
        {
            TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(new Microsoft.AspNetCore.Http.DefaultHttpContext(), new FakeTempDataProvider())
        };

        var forgot = await mvc.ForgotPassword(new ForgotPasswordViewModel { Email = "reset@example.com" });
        Assert.IsType<Microsoft.AspNetCore.Mvc.RedirectToActionResult>(forgot);
        var token = delivery.Token!;
        Assert.False(string.IsNullOrWhiteSpace(token));

        var reset = await mvc.ResetPassword(new ResetPasswordViewModel { Token = token, Password = "BrandNewPass123!", ConfirmPassword = "BrandNewPass123!" });

        var redirect = Assert.IsType<Microsoft.AspNetCore.Mvc.RedirectToActionResult>(reset);
        Assert.Equal(nameof(AccountController.Login), redirect.ActionName);
        var user = await db.Users.SingleAsync();
        Assert.Null(user.PasswordResetKey);
        Assert.NotEqual(Microsoft.AspNetCore.Identity.PasswordVerificationResult.Failed,
            hasher.VerifyHashedPassword(user, user.PasswordHash!, "BrandNewPass123!"));
    }
}
