using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
namespace AirlineReservation.Controllers;
public class AccountController(ApplicationDbContext db, IPasswordHasher<User> hasher) : Controller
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
}
