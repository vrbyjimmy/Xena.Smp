// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Xena.Smp.Data.Managers;
using Xena.Smp.Data.Security;
using Xena.Smp.Paging;

namespace Xena.Smp.Server.Administration;

/// <summary>A new password of a user, set by an administrator.</summary>
public sealed record SetPasswordRequest(string Password);

/// <summary>What administrators enter for a user group.</summary>
public record UserGroupRequest
{
    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>A description.</summary>
    public required string? Description { get; init; }

    /// <summary>The IDs of all its roles.</summary>
    public required IReadOnlyList<string> RoleIds { get; init; }
}

/// <summary>A change of a user group.</summary>
public sealed record ChangeUserGroupRequest : UserGroupRequest
{
    /// <summary>The version of the group that was read before.</summary>
    public required string Version { get; init; }
}

/// <summary>A role. <c>IsAdministrator</c>, <c>IsLogin</c>: what it allows here; other roles have no meaning for this server.</summary>
public sealed record RoleResponse(string Id, string Name, string? Description, bool IsAdministrator, bool IsLogin);

/// <summary>A new API token.</summary>
public sealed record NewApiTokenRequest
{
    /// <summary>What it is for.</summary>
    public required string? Description { get; init; }

    /// <summary>When it ends; <c>null</c> = never.</summary>
    public required DateTimeOffset? ExpirationDateTime { get; init; }

    /// <summary>The password of the logged-in user, needed for an own token.</summary>
    public string? CurrentPassword { get; init; }
}

/// <summary>An API token without its text.</summary>
public sealed record ApiTokenResponse(
    string Id,
    string UserId,
    string? UserName,
    string? Description,
    DateTimeOffset? CreationDateTime,
    DateTimeOffset? ExpirationDateTime,
    DateTimeOffset? LastUsedDateTime,
    bool Revoked,
    DateTimeOffset? RevocationDateTime,
    bool IsValid);

/// <summary>A new API token with its text, which can not be read again.</summary>
public sealed record NewApiTokenResponse(string Secret, ApiTokenResponse Token);

/// <summary>Users, user groups, roles and API tokens, for administrators.</summary>
internal static class SmpUserEndpoints
{
    public const int DefaultPageSize = 50;

    private const int MaxPageSize = 500;

    /// <summary>The page of the query parameters.</summary>
    public static PagingSpec GetPaging(int? skip, int? take) => new(Math.Max(skip ?? 0, 0), GetTake(take));

    public static int GetTake(int? take) => Math.Clamp(take ?? DefaultPageSize, 1, MaxPageSize);

    public static void Map(IEndpointRouteBuilder api)
    {
        api.MapGet("/users", async (string? search, int? skip, int? take, UserDirectory directory, SmpUserAdministration users, CancellationToken cancellationToken) =>
        {
            var page = await directory.GetPageAsync(search, GetPaging(skip, take), cancellationToken);
            return new PagedResult<UserResponse>([.. page.Items.Select(users.ToResponse)], page.TotalCount);
        });
        api.MapPost("/users", async (NewUserRequest request, SmpUserAdministration users, CancellationToken cancellationToken) =>
        {
            var user = await users.CreateAsync(request, cancellationToken);
            return TypedResults.Json(user, statusCode: StatusCodes.Status201Created);
        });
        api.MapGet("/users/{id}", (string id, SmpUserAdministration users, CancellationToken cancellationToken) => users.GetAsync(id, cancellationToken));
        api.MapPut("/users/{id}", (string id, ChangeUserRequest request, SmpUserAdministration users, ClaimsPrincipal currentUser, CancellationToken cancellationToken) =>
            users.UpdateAsync(id, request, currentUser, cancellationToken));
        api.MapDelete("/users/{id}", (string id, SmpUserAdministration users, ClaimsPrincipal currentUser) => NoContentAsync(users.DeleteAsync(id, currentUser)));
        api.MapPut("/users/{id}/password", (string id, SetPasswordRequest request, SmpUserAdministration users, ClaimsPrincipal currentUser) => NoContentAsync(users.SetPasswordAsync(id, request.Password, currentUser)));
        api.MapPost("/users/{id}/unlock", (string id, SmpUserAdministration users, ClaimsPrincipal currentUser) => NoContentAsync(users.UnlockAsync(id, currentUser)));
        api.MapDelete("/users/{id}/two-factor", (string id, SmpUserAdministration users, ClaimsPrincipal currentUser) => NoContentAsync(users.RemoveTwoFactorAsync(id, currentUser)));

        api.MapGet("/user-groups", (UserGroupManager groups, CancellationToken cancellationToken) => groups.GetAllAsync(cancellationToken));
        api.MapGet("/user-groups/{id}", async (string id, UserGroupManager groups, CancellationToken cancellationToken) =>
            await groups.GetAsync(id, cancellationToken) ?? throw new SmpNotFoundException($"The user group '{id}' does not exist"));
        api.MapPost("/user-groups", async (UserGroupRequest request, UserGroupManager groups, CancellationToken cancellationToken) =>
            TypedResults.Json(await groups.CreateAsync(request.Name, request.Description, [.. request.RoleIds.OfType<string>()], cancellationToken), statusCode: StatusCodes.Status201Created));
        api.MapPut("/user-groups/{id}", (string id, ChangeUserGroupRequest request, UserGroupManager groups, CancellationToken cancellationToken) =>
            groups.UpdateAsync(id, request.Version, request.Name, request.Description, [.. request.RoleIds.OfType<string>()], cancellationToken));
        api.MapDelete("/user-groups/{id}", (string id, UserGroupManager groups, CancellationToken cancellationToken) => NoContentAsync(groups.DeleteAsync(id, cancellationToken)));

        api.MapGet("/roles", async (UserGroupManager groups, CancellationToken cancellationToken) =>
            (await groups.GetRolesAsync(cancellationToken)).Select(r => new RoleResponse(r.Id, r.Name, r.Description, r.Id == SmpRoles.AdministratorId, r.Id == SmpRoles.ConfigId)));

        api.MapGet("/api-tokens", async (int? skip, int? take, ApiTokenManager tokens, UserDirectory directory, TimeProvider time, CancellationToken cancellationToken) =>
        {
            var page = await tokens.GetPageAsync(GetPaging(skip, take), cancellationToken);
            return new PagedResult<ApiTokenResponse>(await CompleteAsync(page.Items, directory, time, cancellationToken), page.TotalCount);
        });
        api.MapGet("/users/{id}/api-tokens", async (string id, ApiTokenManager tokens, UserDirectory directory, TimeProvider time, CancellationToken cancellationToken) =>
            await CompleteAsync(await tokens.GetAllOfUserAsync(id, cancellationToken), directory, time, cancellationToken));
        api.MapPost("/users/{id}/api-tokens", async (string id, NewApiTokenRequest request, HttpContext context, SmpLoginService logins, ApiTokenManager tokens, UserDirectory directory, TimeProvider time, CancellationToken cancellationToken) =>
        {
            if (request.ExpirationDateTime <= time.GetUtcNow())
            {
                throw new SmpBadRequestException("The end of the API token must be in the future");
            }

            // who only has the browser of an administrator must not get an access that outlasts the login
            if (context.User.FindFirstValue(ClaimTypes.NameIdentifier) == id)
            {
                await logins.ConfirmPasswordAsync(context, request.CurrentPassword
                    ?? throw new SmpAdminException(StatusCodes.Status400BadRequest, "PasswordRequired", "Your current password is needed for an API token of your own"));
            }

            var (token, secret) = await tokens.CreateAsync(id, request.Description, request.ExpirationDateTime?.ToUniversalTime(), cancellationToken);
            return TypedResults.Json(
                new NewApiTokenResponse(secret, (await CompleteAsync([token], directory, time, cancellationToken))[0]), statusCode: StatusCodes.Status201Created);
        }).LimitAttempts();
        api.MapPost("/api-tokens/{id}/revoke", async (string id, ApiTokenManager tokens, CancellationToken cancellationToken) =>
        {
            await CheckTokenAsync(id, tokens, cancellationToken);
            await tokens.RevokeAsync(id, cancellationToken);
            return TypedResults.NoContent();
        });
        api.MapDelete("/api-tokens/{id}", async (string id, ApiTokenManager tokens, CancellationToken cancellationToken) =>
        {
            await CheckTokenAsync(id, tokens, cancellationToken);
            await tokens.DeleteAsync(id, cancellationToken);
            return TypedResults.NoContent();
        });
    }

    private static async Task<IResult> NoContentAsync(Task task)
    {
        await task;
        return TypedResults.NoContent();
    }

    private static async Task CheckTokenAsync(string id, ApiTokenManager tokens, CancellationToken cancellationToken)
    {
        if (await tokens.GetAsync(id, cancellationToken) is null)
        {
            throw new SmpNotFoundException($"The API token '{id}' does not exist");
        }
    }

    private static async Task<IReadOnlyList<ApiTokenResponse>> CompleteAsync(IReadOnlyList<SmpApiToken> tokens, UserDirectory directory, TimeProvider time, CancellationToken cancellationToken)
    {
        var names = await directory.GetNamesAsync(tokens.Select(t => t.UserId), cancellationToken);
        var now = time.GetUtcNow();
        return [.. tokens.Select(t => new ApiTokenResponse(
            t.Id, t.UserId, names.GetValueOrDefault(t.UserId), t.Description, t.CreationDateTime, t.ExpirationDateTime, t.LastUsedDateTime, t.Revoked, t.RevocationDateTime, t.IsValidAt(now)))];
    }
}
