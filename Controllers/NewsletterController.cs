using System.Net.Mail;
using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Controllers;

public class NewsletterController(ApplicationDbContext db, ILogger<NewsletterController> logger) : Controller
{
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Subscribe(string email)
    {
        email = (email ?? string.Empty).Trim();
        if (!MailAddress.TryCreate(email, out var parsed))
        {
            TempData["Error"] = "Please enter a valid email address to subscribe.";
            return Redirect("/");
        }
        email = parsed.Address.ToLowerInvariant();

        var existing = await db.NewsletterSubscriptions.SingleOrDefaultAsync(x => x.Email == email);
        if (existing is null)
        {
            db.NewsletterSubscriptions.Add(new NewsletterSubscription { Email = email, SubscribedAt = DateTime.UtcNow, Active = true });
            TempData["Message"] = "Welcome aboard! You're subscribed to SkyPulse offers and fare alerts.";
        }
        else
        {
            existing.Active = true;
            existing.SubscribedAt = DateTime.UtcNow;
            TempData["Message"] = "You're already subscribed — new SkyPulse offers will keep coming your way.";
        }

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // A concurrent subscription won the unique-index race; the address is
            // already on the list, so treat this as success.
            logger.LogInformation("Concurrent newsletter subscription for {Email} was collapsed into the existing row.", email);
            TempData["Message"] = "You're already subscribed — new SkyPulse offers will keep coming your way.";
        }
        return Redirect("/");
    }
}
