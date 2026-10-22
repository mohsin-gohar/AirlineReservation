namespace AirlineReservation.Models;
public class ErrorViewModel
{
    public string? RequestId { get; set; }
    public int StatusCode { get; set; } = 500;
    public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
    public string Title => StatusCode switch
    {
        400 => "That request didn't look right",
        401 => "Please sign in",
        403 => "You don't have access to that page",
        404 => "We couldn't find that page",
        429 => "Too many attempts",
        _ => "We hit some turbulence"
    };
    public string Description => StatusCode switch
    {
        400 => "Some of the details sent were invalid. Please go back and try again.",
        401 => "Sign in to continue, or return to the home page.",
        403 => "Your account doesn't have permission to view this page.",
        404 => "The page or booking you're looking for may have moved or no longer exists.",
        429 => "Please wait a moment before trying again.",
        _ => "An error occurred while processing your request. It has been noted — please try again."
    };
}

