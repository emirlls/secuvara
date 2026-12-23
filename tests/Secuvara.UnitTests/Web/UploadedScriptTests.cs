using Secuvara.Domain.Events;
using Secuvara.Domain.Web;

namespace Secuvara.UnitTests.Web;

public sealed class UploadedScriptTests
{
    [Theory]
    [InlineData("/wp-content/uploads/2026/12/x.php", 200)]
    [InlineData("/uploads/x.PhP?cmd=id", 200)]
    [InlineData("/upload/x.aspx", 302)]
    [InlineData("/uploads/x.phtml/anything", 200)]
    [InlineData("/%75ploads/x.php", 200)]
    [InlineData("/aspnet_client/x.aspx", 200)]
    public void A_script_that_answers_from_an_upload_folder_is_remarkable(string target, int status) =>
        Assert.Contains(EventTypes.WebUploadedScript, Classify(target, status));

    [Theory]
    [InlineData("/uploads/x.php", 404)]
    [InlineData("/uploads/x.php", 403)]
    [InlineData("/uploads/photo.jpg", 200)]
    [InlineData("/uploads/", 200)]
    [InlineData("/upload.php", 200)]
    [InlineData("/index.php", 200)]
    [InlineData("/index.php?file=uploads/x.php", 200)]
    public void Everything_else_is_not(string target, int status) =>
        Assert.DoesNotContain(EventTypes.WebUploadedScript, Classify(target, status));

    private static IReadOnlyList<string> Classify(string target, int status) =>
        WebRequestClassifier.Classify(new WebRequest("GET", target, status, UserAgent: null));
}
