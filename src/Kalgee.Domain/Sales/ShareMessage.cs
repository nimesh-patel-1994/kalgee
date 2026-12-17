using System.Globalization;

namespace Kalgee.Domain.Sales;

/// <summary>The ready message of a share link and the targets the user's own device opens (TS-031 step 6, OQ-88). Pure.</summary>
public static class ShareMessage
{
    public const int MaxLength = 300;

    /// <summary>The company name is shortened when the message would be too long; the link is never cut.</summary>
    public static string Build(string number, DateOnly date, string company, decimal total, Uri url)
    {
        ArgumentNullException.ThrowIfNull(company);
        ArgumentNullException.ThrowIfNull(url);
        var name = new string([.. company.Where(c => !char.IsControl(c))]).Trim();
        var text = Text(name);
        var over = text.Length - MaxLength;
        return over <= 0 ? text : Text(name[..Math.Max(0, name.Length - over - 1)].TrimEnd() + "…");

        string Text(string from) => string.Create(
            CultureInfo.InvariantCulture,
            $"Invoice {number} dated {date:d MMM yyyy} from {from} for ₹{total:0.00}. View or download: {url.AbsoluteUri}");
    }

    /// <param name="mobile">As stored, <c>+91XXXXXXXXXX</c>; null lets the user pick the contact.</param>
    /// <param name="message">The ready message.</param>
    public static Uri WhatsappUrl(string? mobile, string message) =>
        new($"https://wa.me/{mobile?.TrimStart('+')}?text={Uri.EscapeDataString(message)}");

#pragma warning disable CA1055 // the contract gives it as text
    public static string SmsUri(string? mobile, string message) => $"sms:{mobile}?body={Uri.EscapeDataString(message)}";
#pragma warning restore CA1055
}
