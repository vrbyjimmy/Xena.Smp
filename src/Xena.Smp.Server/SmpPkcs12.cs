// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using System.Security.Cryptography.X509Certificates;

namespace Xena.Smp.Server;

/// <summary>Reads the PKCS#12 files of the configuration.</summary>
internal static class SmpPkcs12
{
    /// <summary>
    /// .NET refuses files with more than 300 000 iterations, as they could come from a stranger and keep the processor
    /// busy. These are of the operator, and keystores of Peppol certificates have 600 000.
    /// </summary>
    private static readonly Pkcs12LoaderLimits Limits = new()
    {
        MacIterationLimit = 10_000_000,
        IndividualKdfIterationLimit = 10_000_000,
        TotalKdfIterationLimit = 50_000_000,
    };

    /// <summary>All certificates of the file.</summary>
    public static X509Certificate2Collection Load(string path, string? password, X509KeyStorageFlags storage = X509KeyStorageFlags.EphemeralKeySet)
        => X509CertificateLoader.LoadPkcs12CollectionFromFile(path, password, storage, Limits);
}
