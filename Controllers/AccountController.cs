using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
namespace AirlineReservation.Controllers;
public class AccountController(ApplicationDbContext db, IPasswordHasher<User> hasher, INotificationDelivery delivery) : Controller
{
    public IActionResult Register() => View();
    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("public-lookup")] public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        if (await db.Users.AnyAsync(x => x.Email == model.Email)) { ModelState.AddModelError("Email", "Email is already registered."); return View(model); }
        var user = new User
        {
            Email = model.Email.Trim(),
            FirstName = model.FirstName.Trim(),
            LastName = model.LastName.Trim(),
            Address = model.Address?.Trim(),
            PhoneNumber = model.Phone?.Trim(),
            Gender = model.Gender?.Trim(),
            Age = model.Age,
            // Never persist a raw card number: store only a masked preferred-payment reference.
            PreferredCreditCard = MaskPayment(model.PreferredPaymentMethod),
            SkyMiles = 0, // Aptech: new accounts start with zero SkyMiles.
            Role = UserRole.RegisteredUser
        };
        user.PasswordHash = hasher.HashPassword(user, model.Password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        StartSession(user);
        return RedirectToAction("Index", "Home");
    }

    // Masks a preferred payment method/card so only the last four digits are retained for the demo.
    private static string? MaskPayment(string? raw) =>
        string.IsNullOrWhiteSpace(raw) ? null : Services.PaymentMask.Mask(raw);
    public IActionResult Login() => View();
    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("public-lookup")] public async Task<IActionResult> Login(string email, string password)
    {
        var user = await db.Users.SingleOrDefaultAsync(x => x.Email == email);
        if (user is null || !VerifyPassword(user, password)) { ModelState.AddModelError("", "Invalid email or password."); return View(); }
        StartSession(user);
        return user.Role == UserRole.Admin ? RedirectToAction("Index", "Dashboard", new { area = "Admin" }) : RedirectToAction("Index", "Home");
    }
    private bool VerifyPassword(User user, string password)
    {
        if (string.IsNullOrEmpty(user.PasswordHash)) return false;
        return hasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
    }
    private void StartSession(User user)
    {
        HttpContext.Session.SetInt32("UserId", user.UserId);
        HttpContext.Session.SetString("UserName", $"{user.FirstName} {user.LastName}");
        HttpContext.Session.SetInt32("UserRole", (int)user.Role);
    }
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Logout() { HttpContext.Session.Clear(); return RedirectToAction(nameof(Login)); }

    // --- Password recovery -------------------------------------------------
    // Mirrors the API forgot/reset flow for the browser. Single-use, time-limited token;
    // account-enumeration-safe; never stores or returns plaintext.
    [HttpGet] public IActionResult ForgotPassword() => View();

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("public-lookup")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var user = await db.Users.SingleOrDefaultAsync(x => x.Email == model.Email.Trim());
        if (user is not null)
        {
            var (storedKey, externalToken) = PasswordResetTokenHelper.GenerateToken(user.UserId);
            user.PasswordResetKey = storedKey;
            user.PasswordResetExpiry = DateTime.UtcNow.AddHours(1);
            await db.SaveChangesAsync();
            try { await delivery.SendPasswordResetAsync(user.Email, externalToken); } catch { /* never reveal state */ }
        }
        TempData["Message"] = "If an account with that email exists, a password reset link has been sent.";
        return RedirectToAction(nameof(Login));
    }

    [HttpGet, Route("reset-password")]
    public IActionResult ResetPassword(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            TempData["Error"] = "Invalid or expired reset link.";
            return RedirectToAction(nameof(Login));
        }
        return View(new ResetPasswordViewModel { Token = token });
    }

    [HttpPost, Route("reset-password"), ValidateAntiForgeryToken, EnableRateLimiting("public-lookup")]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var parts = model.Token.Split(':');
        if (parts.Length != 3 || !string.Equals(parts[0], "pwd-reset", StringComparison.Ordinal) || !int.TryParse(parts[1], out var userId))
        { ModelState.AddModelError("", "Invalid or expired reset link."); return View(model); }

        var user = await db.Users.FindAsync(userId);
        if (user is null || !PasswordResetTokenHelper.ValidateToken(user.PasswordResetKey, model.Token, userId, user.PasswordResetExpiry))
        { ModelState.AddModelError("", "Invalid or expired reset link."); return View(model); }

        user.Password = string.Empty;
        user.PasswordHash = hasher.HashPassword(user, model.Password);
        user.PasswordResetKey = null;
        user.PasswordResetExpiry = null;
        await db.SaveChangesAsync();

        TempData["Message"] = "Your password has been reset. Please sign in.";
        return RedirectToAction(nameof(Login));
    }
}
