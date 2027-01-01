// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Xena.Smp.Data.Security;

namespace Xena.Smp.Server.Administration;

/// <summary>One reason why a call of the administration failed.</summary>
/// <param name="Code">A fixed code, such as <c>DuplicateUserName</c>.</param>
/// <param name="Message">The reason in English.</param>
public sealed record SmpAdminError(string Code, string Message);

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

    /// <summary>Throws when a change of ASP.NET Core Identity was refused.</summary>
    public static void ThrowIfFailed(IdentityResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!result.Succeeded)
        {
            var status = result.Errors.Any(e => e.Code is SmpUserStore.LastAdministratorCode or nameof(IdentityErrorDescriber.DuplicateUserName) or nameof(IdentityErrorDescriber.ConcurrencyFailure))
                ? StatusCodes.Status409Conflict
                : StatusCodes.Status400BadRequest;
            throw new SmpAdminException(status, [.. result.Errors.Select(e => new SmpAdminError(e.Code, e.Description))]);
        }
    }
}
