// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Keeps the data of phoss-SMP and of its library ph-oton, Copyright Philip Helger and contributors.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

namespace Xena.Smp.Data.Security;

/// <summary>The predefined roles of the users. A user has a role through its user groups.</summary>
public static class SmpRoles
{
    /// <summary>Administrators: manage Access Points, bulk changes, imports and exports of all service groups, users.</summary>
    /// <remarks>phoss-SMP asks for the user group "Administrators" instead; this role belongs to that group.</remarks>
    public const string Administrator = "Administrator";

    /// <summary>May log in to the administration.</summary>
    public const string Config = "Config user";

    /// <summary>The role of the users of the writable REST API.</summary>
    public const string WritableRestApi = "Writable REST API access";

    /// <summary>The ID of <see cref="Administrator"/>.</summary>
    public const string AdministratorId = "radmin";

    /// <summary>The ID of <see cref="Config"/>.</summary>
    public const string ConfigId = "config";

    /// <summary>The ID of <see cref="WritableRestApi"/>.</summary>
    public const string WritableRestApiId = "writablerestapi";
}
