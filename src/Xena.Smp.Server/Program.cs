// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Security.Authentication;
using Xena.Smp.Server;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(k => k.ConfigureHttpsDefaults(h => h.SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13));
builder.Services.AddSmpServer(builder.Configuration);

var app = builder.Build();

// migrates the database, creates the predefined data, the roles and the first administrator; safe when several nodes start at once
await app.Services.InitializeSmpAsync();

app.UseSmpServer();
await app.RunAsync();

/// <summary>The entry point; public so that tests can host the application.</summary>
public partial class Program;
