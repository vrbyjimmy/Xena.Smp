// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Xena.Smp.Data.Security;

namespace Xena.Smp.Server.Administration;

/// <summary>One reason why a call of the administration failed.</summary>
/// <param name="Code">A fixed code, such as <c>DuplicateUserName</c>.</param>
/// <param name="Message">The reason in English.</param>
public sealed record SmpAdminError(string Code, string Message)
{
    /// <summary>The property of the request it is about, such as <c>documentType.value</c> or <c>entities[0].names[1].name</c>; left out when it is about none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Field { get; init; }
}

/// <summary>Collects what is wrong in a form, to tell it all at once.</summary>
internal sealed class SmpFormErrors
{
    private readonly List<SmpAdminError> _errors = [];

    public int Count => _errors.Count;

    public void Add(string field, string code, string message) => _errors.Add(new SmpAdminError(code, message) { Field = field });

    /// <summary>Refuses the form when something is wrong.</summary>
    public void ThrowIfAny()
    {
        if (_errors.Count > 0)
        {
            throw new SmpAdminException(StatusCodes.Status400BadRequest, _errors);
        }
    }
}

/// <summary>A call of the administration that is refused with a status and a code the user interface can tell apart.</summary>
public sealed class SmpAdminException(int status, IReadOnlyList<SmpAdminError> errors) : Exception(string.Join("; ", errors.Select(e => e.Message)))
{
    /// <summary>A refusal with one reason.</summary>
    public SmpAdminException(int status, string code, string message)
        : this(status, [new SmpAdminError(code, message)])
    {
    }

    /// <summary>The HTTP status.</summary>
    public int Status => status;

    /// <summary>The reasons.</summary>
    public IReadOnlyList<SmpAdminError> Errors => errors;

    /// <summary>The field of the form of a user that an error of ASP.NET Core Identity is about.</summary>
    private static string? GetField(string code, string passwordField) => code switch
    {
        nameof(IdentityErrorDescriber.DuplicateUserName) or nameof(IdentityErrorDescriber.InvalidUserName) => "userName",
        nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.InvalidEmail) => "email",
        nameof(IdentityErrorDescriber.PasswordMismatch) => null,
        _ => code.StartsWith("Password", StringComparison.Ordinal) ? passwordField : null,
    };

    /// <summary>Throws when a change of ASP.NET Core Identity was refused.</summary>
    public static void ThrowIfFailed(IdentityResult result, string passwordField = "password")
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!result.Succeeded)
        {
            var status = result.Errors.Any(e => e.Code is SmpUserStore.LastAdministratorCode or nameof(IdentityErrorDescriber.DuplicateUserName) or nameof(IdentityErrorDescriber.ConcurrencyFailure))
                ? StatusCodes.Status409Conflict
                : StatusCodes.Status400BadRequest;
            throw new SmpAdminException(status, [.. result.Errors.Select(e => new SmpAdminError(e.Code, e.Description) { Field = GetField(e.Code, passwordField) })]);
        }
    }
}
