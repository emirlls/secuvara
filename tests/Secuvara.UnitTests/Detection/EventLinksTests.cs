using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using static Secuvara.UnitTests.Detection.TestEvents;

namespace Secuvara.UnitTests.Detection;

public sealed class EventLinksTests
{
    [Fact]
    public void Somebody_who_logged_in_is_linked_by_address_and_account() =>
        Assert.Equal([$"ip:{Attacker}", "user:server-1:anna"], EventLinks.Of(Success(0, user: "Anna")));

    // Attackers type any name they like. That does not connect them to the owner of the account.
    [Fact]
    public void A_name_that_was_only_tried_is_no_link() =>
        Assert.Equal([$"ip:{Attacker}"], EventLinks.Of(Failure(0, user: "anna")));

    [Fact]
    public void A_change_on_the_machine_is_linked_to_the_account_that_made_it() =>
        Assert.Equal(
            ["user:server-1:anna"],
            EventLinks.Of(Create(EventTypes.AdministratorAdded, 0, user: @"SHOP\anna", target: "mallory")));

    // The file system and the web server know the same file under different names.
    [Fact]
    public void A_file_and_the_request_for_it_have_the_same_link()
    {
        var file = Create(EventTypes.ScriptUploaded, 0) with { File = "/var/www/shop/wp-content/uploads/2026/x.PHP" };
        var request = Create(EventTypes.WebUploadedScript, 0) with { File = "/wp-content/uploads/2026/x.php" };

        Assert.Equal(["file:server-1:uploads/2026/x.php"], EventLinks.Of(file));
        Assert.Equal(EventLinks.Of(file), EventLinks.Of(request));
    }

    [Fact]
    public void Windows_paths_are_understood() =>
        Assert.Equal(
            ["file:server-1:upload/x.aspx"],
            EventLinks.Of(Create(EventTypes.ScriptUploaded, 0) with { File = @"C:\inetpub\wwwroot\Upload\x.aspx" }));
}
