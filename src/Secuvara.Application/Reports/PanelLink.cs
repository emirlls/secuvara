namespace Secuvara.Application.Reports;

/// <summary>Where recipients of mail can open the panel, or null when only the machine itself can.</summary>
public sealed record PanelLink(Uri? Address)
{
    public Uri? ToIncident(long id) => Address is null ? null : new Uri(Address, $"/incidents/{id}");
}
