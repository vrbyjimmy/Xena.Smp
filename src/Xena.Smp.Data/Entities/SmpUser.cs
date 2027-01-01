// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Keeps the formats of phoss-SMP and of its libraries ph-oton and ph-commons, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Xena.Smp.Audit;
using Xena.Smp.Data.Security;

namespace Xena.Smp.Data.Entities;

/// <summary>A user of the SMP (<c>smp_secuser</c>), for ASP.NET Core Identity. Saved by <c>UserManager</c>.</summary>
public sealed class SmpUser : SecurityRow
{
    /// <summary>The login name.</summary>
    public string UserName { get; set; } = null!;

    /// <summary>The e-mail address.</summary>
    public string? Email { get; set; }

    /// <summary>How the password is hashed.</summary>
    public string PasswordAlgorithm { get; set; } = SmpPasswordHasher.DefaultAlgorithm;

    /// <summary>The salt of the password (hex).</summary>
    public string PasswordSalt { get; set; } = string.Empty;

    /// <summary>The hash of the password (hex); empty for a user without a password.</summary>
    public string PasswordHashValue { get; set; } = string.Empty;

    /// <summary>The first name.</summary>
    public string? FirstName { get; set; }

    /// <summary>The last name.</summary>
    public string? LastName { get; set; }

    /// <summary>A description.</summary>
    public string? Description { get; set; }

    /// <summary>The preferred language as Java writes it, e.g. <c>en_US</c>.</summary>
    public string? Locale { get; set; }

    /// <summary>The last login to the administration.</summary>
    public DateTimeOffset? LastLoginDateTime { get; set; }

    /// <summary>The number of logins to the administration.</summary>
    public int? LoginCount { get; set; }

    /// <summary>The number of failed logins since the last one that succeeded.</summary>
    public int? FailedLogins { get; set; }

    /// <summary>Whether the user may not log in.</summary>
    public bool Disabled { get; set; }

    /// <summary>Algorithm, salt and hash of the password in one text; <c>null</c> without a password.</summary>
    public string? PasswordHash
    {
        get => SmpPasswordHasher.Join(PasswordAlgorithm, PasswordSalt, PasswordHashValue);
        set => (PasswordAlgorithm, PasswordSalt, PasswordHashValue) = SmpPasswordHasher.Split(value);
    }

    /// <summary>
    /// Changes with everything that ends the logins of the user. A user of phoss-SMP has none until the first change: it
    /// is then made of the password, so that it is the same on every node and changes with the password.
    /// </summary>
    public string SecurityStamp
    {
        get => SmpAttributes.Get(Attributes, SmpAttributes.SecurityStamp)
            ?? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Id + "\n" + PasswordHash)));
        set => Attributes = SmpAttributes.Set(Attributes, SmpAttributes.SecurityStamp, value);
    }

    /// <summary>Changes with every change of the user; <c>null</c> for a user that only phoss-SMP has saved.</summary>
    public string? ConcurrencyStamp
    {
        get => SmpAttributes.Get(Attributes, SmpAttributes.ConcurrencyStamp);
        set => Attributes = SmpAttributes.Set(Attributes, SmpAttributes.ConcurrencyStamp, value);
    }

    /// <summary>The end of the lockout after failed logins.</summary>
    public DateTimeOffset? LockoutEnd
    {
        get => DateTimeOffset.TryParse(SmpAttributes.Get(Attributes, SmpAttributes.LockoutEnd), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var end) ? end : null;
        set => Attributes = SmpAttributes.Set(Attributes, SmpAttributes.LockoutEnd, value?.ToString("O", CultureInfo.InvariantCulture));
    }

    /// <summary>Changes of other tables, saved in the transaction of the next save of the user.</summary>
    internal List<PendingUserChange> PendingChanges { get; } = [];
}

/// <summary>A role of the SMP (<c>smp_secrole</c>), for ASP.NET Core Identity. Users get it through their groups.</summary>
public sealed class SmpRole : SecurityRow
{
    /// <summary>A new role.</summary>
    public SmpRole()
    {
    }

    /// <summary>A new role of the name.</summary>
    public SmpRole(string name)
    {
        Name = name;
    }

    /// <summary>The name.</summary>
    public string Name { get; set; } = null!;

    /// <summary>A description.</summary>
    public string? Description { get; set; }

    /// <summary>Changes with every change of the role; <c>null</c> for a role that was never changed here.</summary>
    public string? ConcurrencyStamp
    {
        get => SmpAttributes.Get(Attributes, SmpAttributes.ConcurrencyStamp);
        set => Attributes = SmpAttributes.Set(Attributes, SmpAttributes.ConcurrencyStamp, value);
    }
}

/// <summary>A change of another table that belongs to a change of a user.</summary>
/// <param name="ApplyAsync">Makes the change in the transaction, or returns why it can not.</param>
/// <param name="AuditAsync">Writes its audit, after the commit.</param>
internal sealed record PendingUserChange(Func<SmpDbContext, CancellationToken, Task<IdentityError?>> ApplyAsync, Func<ISmpAuditor, Task> AuditAsync);
