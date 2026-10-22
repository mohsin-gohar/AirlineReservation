using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Controllers;

public class AccountController(ApplicationDbContext db, IPasswordHasher<User> hasher) : Controller
{
    private static readonly System.Text.RegularExpressions.Regex PasswordPolicy =
        new(@"^(?=.*[A-Za-z])(?=.*\d).{8,100}$", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static string NormalizeEmail(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    public IActionResult Register()
    {
        if (HttpContext.Session.GetInt32("UserId") is not null) return RedirectToAction("Index", "Home");
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("auth")]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        model.Email = NormalizeEmail(model.Email);
        if (!PasswordPolicy.IsMatch(model.Password ?? string.Empty))
            ModelState.AddModelError(nameof(model.Password), "Use at least 8 characters including a letter and a number.");
        if (!ModelState.IsValid) return View(model);

        if (await db.Users.AnyAsync(x => x.Email.ToLower() == model.Email))
        {
            ModelState.AddModelError(nameof(model.Email), "Email is already registered.");
            return View(model);
        }

        var user = new User { Email = model.Email, FirstName = model.FirstName.Trim(), LastName = model.LastName.Trim() };
        user.PasswordHash = hasher.HashPassword(user, model.Password!);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        StartSession(user);
        return RedirectToAction("Index", "Home");
    }

    public IActionResult Login()
    {
        if (HttpContext.Session.GetInt32("UserId") is not null) return RedirectToAction("Index", "Home");
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("auth")]
    public async Task<IActionResult> Login(string email, string password)
    {
        email = NormalizeEmail(email);
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            ModelState.AddModelError("", "Email and password are required.");
            return View();
        }

        var user = await db.Users.SingleOrDefaultAsync(x => x.Email.ToLower() == email);
        if (user is null || !VerifyPassword(user, password))
        {
            // Slow down credential stuffing without leaking whether the account exists.
            await Task.Delay(250);
            ModelState.AddModelError("", "Invalid email or password.");
            return View();
        }

        StartSession(user);
        return user.Role == UserRole.Admin
            ? RedirectToAction("Index", "Dashboard", new { area = "Admin" })
            : RedirectToAction("Index", "Home");
    }

    private bool VerifyPassword(User user, string password)
    {
        if (!string.IsNullOrEmpty(user.PasswordHash))
            return hasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
        // Legacy plain-text accounts (older seeded databases) - verified directly.
        return user.Password == password;
    }

    private void StartSession(User user)
    {
        HttpContext.Session.Clear();
        HttpContext.Session.SetInt32("UserId", user.UserId);
        HttpContext.Session.SetString("UserName", $"{user.FirstName} {user.LastName}");
        HttpContext.Session.SetInt32("UserRole", (int)user.Role);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Logout()
    {
        HttpContext.Session.Clear();
        return RedirectToAction(nameof(Login));
    }
}
