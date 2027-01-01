// Xena.Smp - .NET port of phoss-SMP. Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Xena.Smp.Data;

/// <summary>Lets <c>dotnet ef migrations add</c> build the context without a running application.</summary>
public sealed class SmpDbContextDesignTimeFactory : IDesignTimeDbContextFactory<SmpDbContext>
{
    /// <inheritdoc/>
    public SmpDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SmpDbContext>()
            .UseNpgsql(Environment.GetEnvironmentVariable("XENA_SMP_DESIGN_CONNECTION") ?? "Host=localhost;Database=xena_smp_design")
            .Options;
        return new SmpDbContext(options, SmpTimeZone.Utc);
    }
}
