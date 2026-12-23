using System.Text.Json;
using Secuvara.Application.Users;

namespace Secuvara.Server.Panel.Endpoints;

internal static class UserErrorResults
{
    public static IResult ToResult(this UserError error) => error switch
    {
        UserError.None => Results.NoContent(),
        UserError.NotFound => Results.NotFound(),
        _ => Results.BadRequest(new ApiError(JsonNamingPolicy.CamelCase.ConvertName($"{error}"))),
    };
}
