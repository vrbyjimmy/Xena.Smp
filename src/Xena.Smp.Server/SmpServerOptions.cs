// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Xena.Smp.Identifiers;
using Xena.Smp.Publishing;

namespace Xena.Smp.Server;

/// <summary>
/// The configuration of the SMP server (section <c>Smp</c>), the counterpart of the <c>smp.*</c> properties of
/// phoss-SMP. Changes need a restart.
/// </summary>
public sealed class SmpServerOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Smp";

    /// <summary>The identifier rules: <c>peppol</c>, <c>peppol-lax</c>, <c>simple</c>, <c>bdxr1</c>, <c>bdxr2</c> or <c>dbnalliance</c> (<c>smp.identifiertype</c>).</summary>
    public string IdentifierType { get; set; } = "peppol";

    /// <summary>The REST API: <c>peppol</c>, <c>bdxr</c> (OASIS BDXR SMP 1) or <c>bdxr2</c> (<c>smp.rest.type</c>).</summary>
    public string RestType { get; set; } = "peppol";

    /// <summary>
    /// The public URL of the SMP with the path of the application, e.g. <c>https://smp.example.org/smp</c>: the base of
    /// the URLs of the responses (<c>smp.publicurl</c>).
    /// </summary>
    public string? PublicUrl { get; set; }

    /// <summary>
    /// The addresses or networks (<c>10.0.0.5</c>, <c>10.0.0.0/8</c>) of the reverse proxies where HTTPS ends; only they
    /// may say by a header that a request came by HTTPS. A proxy on the same machine needs no entry.
    /// </summary>
    public IList<string> TrustedProxies { get; } = [];

    /// <summary>
    /// How the URL of the responses is found: <c>default</c> (<see cref="PublicUrl"/>, else the request),
    /// <c>request</c>, <c>x-forwarded-header</c> or <c>forwarded-header</c> (<c>smp.publicurl.mode</c>).
    /// </summary>
    public string PublicUrlMode { get; set; } = "default";

    /// <summary>
    /// Whether the URLs built from the request leave out the path base of the application (<c>smp.forceroot</c>); a
    /// configured <see cref="PublicUrl"/> is used as it is.
    /// </summary>
    public bool ForceRoot { get; set; }

    /// <summary>The key that signs the responses.</summary>
    public SmpKeystoreOptions Keystore { get; set; } = new();

    /// <summary>
    /// The certificates of the authorities that may issue the certificates of the SML (and of the Peppol Directory,
    /// unless it has its own) and of other SMPs. Without a path those of the Peppol production network, when the REST API
    /// is that of Peppol; an empty path = those of the system (<c>smp.truststore.*</c>).
    /// </summary>
    public SmpTruststoreOptions Truststore { get; set; } = new();

    /// <summary>The proxy for all calls to the outside; empty = that of the system (<c>HTTPS_PROXY</c>, <c>NO_PROXY</c>).</summary>
    public SmpHttpProxyOptions HttpProxy { get; set; } = new();

    /// <summary>The readable names of the document types and processes.</summary>
    public SmpIdentifierNameOptions IdentifierNames { get; set; } = new();

    /// <summary>The REST API.</summary>
    public SmpRestOptions Rest { get; set; } = new();

    /// <summary>The distributed cache.</summary>
    public SmpCacheOptions Cache { get; set; } = new();

    /// <summary>The SML.</summary>
    public SmpSmlOptions Sml { get; set; } = new();

    /// <summary>The Peppol Directory.</summary>
    public SmpDirectoryOptions Directory { get; set; } = new();

    /// <summary>The check of the participants in the DNS.</summary>
    public SmpDnsCheckOptions DnsCheck { get; set; } = new();

    /// <summary>The jobs that run in the background.</summary>
    public SmpJobOptions Jobs { get; set; } = new();

    /// <summary>
    /// The runtime settings as long as they were never saved, e.g. <c>Smp:Settings:SmlEnabled</c> (the <c>sml.*</c> and
    /// <c>smp.directory.*</c> properties with which phoss-SMP makes its first settings).
    /// </summary>
    public Domain.SmpSettings Settings { get; set; } = new();

    /// <summary>Traces, metrics and logs for an OpenTelemetry collector.</summary>
    public SmpOpenTelemetryOptions OpenTelemetry { get; set; } = new();

    /// <summary>
    /// Whether the SMP only answers the public reads (<c>smp.readonly</c>): no write API, no management. For nodes that
    /// only serve the published data. Such a node writes neither to the database, which may be a replica, nor to Garnet.
    /// </summary>
    public bool ReadOnly { get; set; }

    /// <summary>
    /// The time zone of the times in the database, and of dates and times without a zone in requests
    /// (<c>smp.timezone</c>), e.g. <c>Europe/Vienna</c>. It must stay what it was when the data was written.
    /// </summary>
    public string TimeZone { get; set; } = "UTC";

    /// <summary>Whether <c>/smp-status/</c> tells the configuration (<c>smp.status.enabled</c>).</summary>
    public bool StatusEnabled { get; set; }

    /// <summary>Whether <c>/smp-status/</c> tells the validity of the signing certificate (<c>smp.status.show.certificate.dates</c>).</summary>
    public bool StatusShowCertificateDates { get; set; } = true;

    /// <summary>The extension of the Croatian eDelivery.</summary>
    public SmpHrEDeliveryOptions HrEDelivery { get; set; } = new();

    /// <summary>The name, the logo, the public page and the imprint.</summary>
    public SmpAppearanceOptions Appearance { get; set; } = new();

    /// <summary>The mail server and who gets the errors by e-mail.</summary>
    public SmpMailOptions Mail { get; set; } = new();

    /// <summary>How long the checks of <c>/smp-ready</c> may take (<c>smp.ready.timeout</c>); zero = no limit.</summary>
    public TimeSpan ReadyTimeout { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The first administrator, created at the start when the database has no user yet. Leave empty once it exists.
    /// </summary>
    public SmpInitialAdministratorOptions InitialAdministrator { get; set; } = new();

    /// <summary>The logins of the administration.</summary>
    public SmpAdministrationOptions Administration { get; set; } = new();

    /// <summary>The MimeCode of certificates in OASIS BDXR SMP 2 responses (<c>smp.bdxr2.certificate.mimecode</c>).</summary>
    public string Bdxr2CertificateMimeCode { get; set; } = SmpXmlOptions.DefaultBdxr2CertificateMimeCode;

    /// <summary>The TypeCode of certificates in OASIS BDXR SMP 2 responses (<c>smp.bdxr2.certificate.typecode</c>).</summary>
    public string Bdxr2CertificateTypeCode { get; set; } = SmpXmlOptions.DefaultBdxr2CertificateTypeCode;

    /// <summary>The identifier rules as a value.</summary>
    public SmpIdentifierType GetIdentifierType()
        => SmpIdentifierTypes.FromId(IdentifierType) ?? throw new InvalidOperationException($"Unknown Smp:IdentifierType '{IdentifierType}'");

    /// <summary>Gives the truststore its default, and finds the files that come with the server from any working directory.</summary>
    internal void CompleteTruststores(string workingDirectory)
    {
        if (Truststore.Path is null && SmpRestTypes.FromId(RestType) == SmpRestType.Peppol)
        {
            Truststore.Path = SmpTruststoreOptions.PeppolPath;
        }

        Truststore.Path = SmpTruststoreOptions.FindFile(Truststore.Path, workingDirectory);
        Directory.Truststore.Path = SmpTruststoreOptions.FindFile(Directory.Truststore.Path, workingDirectory);
    }

    /// <summary>The REST API as a value.</summary>
    public SmpRestType GetRestType()
        => SmpRestTypes.FromId(RestType) ?? throw new InvalidOperationException($"Unknown Smp:RestType '{RestType}'");

    /// <summary>The trusted proxies as networks.</summary>
    public IReadOnlyList<System.Net.IPNetwork> GetTrustedProxies() => [.. TrustedProxies.Select(p =>
        System.Net.IPNetwork.TryParse(p, out var network) ? network
        : System.Net.IPAddress.TryParse(p, out var address) ? new System.Net.IPNetwork(address, address.GetAddressBytes().Length * 8)
        : throw new InvalidOperationException($"Smp:TrustedProxies '{p}' is no address and no network"))];

    /// <summary>The URL mode as a value.</summary>
    public SmpPublicUrlMode GetPublicUrlMode() => PublicUrlMode?.Trim().ToLowerInvariant() switch
    {
        null or "" or "default" => SmpPublicUrlMode.Default,
        "request" => SmpPublicUrlMode.Request,
        "x-forwarded-header" => SmpPublicUrlMode.XForwardedHeader,
        "forwarded-header" => SmpPublicUrlMode.ForwardedHeader,
        _ => throw new InvalidOperationException($"Unknown Smp:PublicUrlMode '{PublicUrlMode}'"),
    };

    /// <summary>The time zone as a value.</summary>
    public SmpTimeZone GetTimeZone() => SmpTimeZone.Of(TimeZone);

    /// <summary>The XML options.</summary>
    public SmpXmlOptions GetXmlOptions() => new() { Bdxr2CertificateMimeCode = Bdxr2CertificateMimeCode, Bdxr2CertificateTypeCode = Bdxr2CertificateTypeCode, TimeZone = GetTimeZone(), HrAccessPointOib = HrEDelivery.Enabled ? HrEDelivery.AccessPointOib : null };
}

/// <summary>
/// The extension of the Croatian eDelivery: the OASIS BDXR SMP 1 service metadata tells the OIB numbers of the
/// participant (its custom property <c>hr.oib</c>, or the value of its identifier <c>9934:…</c>) and of the Access Point.
/// </summary>
public sealed class SmpHrEDeliveryOptions
{
    /// <summary>Whether it is used (<c>smp.hredelivery.extension</c>).</summary>
    public bool Enabled { get; set; }

    /// <summary>The OIB number of the Access Point, 11 digits (<c>smp.hredelivery.accesspointoib</c>).</summary>
    public string? AccessPointOib { get; set; }
}

/// <summary>How the SMP shows itself to people.</summary>
public sealed class SmpAppearanceOptions
{
    /// <summary>The name of the application on all pages and in the status.</summary>
    public string ApplicationName { get; set; } = "Xena.Smp";

    /// <summary>Whether all pages say that this is a test system (<c>webapp.testversion</c>).</summary>
    public bool TestVersion { get; set; }

    /// <summary>The name of the Peppol Directory (<c>webapp.directory.name</c>).</summary>
    public string DirectoryName { get; set; } = "Peppol Directory";

    /// <summary>The path of an image file to show as the logo (<c>webapp.logo.internalurl</c>, <c>webapp.logo.inline</c>).</summary>
    public string? LogoPath { get; set; }

    /// <summary>The https URL of an image to show as the logo, when there is no <see cref="LogoPath"/> (<c>webapp.logo.externalurl</c>).</summary>
    public string? LogoUrl { get; set; }

    /// <summary>Whether the public page tells the name and version of the application (<c>webapp.public.showappname</c>).</summary>
    public bool ShowApplicationName { get; set; } = true;

    /// <summary>Whether the public page links to the source code (<c>webapp.public.showsource</c>).</summary>
    public bool ShowSource { get; set; } = true;

    /// <summary>Whether the public page tells the authors (<c>webapp.public.showauthor</c>).</summary>
    public bool ShowAuthor { get; set; } = true;

    /// <summary>The text of the imprint at the end of all pages; empty = none (<c>webapp.imprint.text</c>).</summary>
    public string? ImprintText { get; set; }

    /// <summary>The http or https URL or <c>mailto:</c> address it leads to (<c>webapp.imprint.href</c>).</summary>
    public string? ImprintUrl { get; set; }

    /// <summary>Whether it opens in a new tab (<c>webapp.imprint.target</c>).</summary>
    public bool ImprintInNewTab { get; set; }

    /// <summary>Whether the addresses can be used.</summary>
    public bool IsValid => !string.IsNullOrWhiteSpace(ApplicationName) && !string.IsNullOrWhiteSpace(DirectoryName)
        && (string.IsNullOrWhiteSpace(LogoUrl) || (Uri.TryCreate(LogoUrl, UriKind.Absolute, out var logo) && logo.Scheme == Uri.UriSchemeHttps))
        && (string.IsNullOrWhiteSpace(ImprintUrl) || (Uri.TryCreate(ImprintUrl, UriKind.Absolute, out var imprint) && imprint.Scheme is "http" or "https" or "mailto"));
}

/// <summary>
/// Traces, metrics and logs, sent by OTLP to an OpenTelemetry collector. What is empty comes from the standard
/// <c>OTEL_*</c> environment variables, else it has the default.
/// </summary>
public sealed class SmpOpenTelemetryOptions
{
    /// <summary>The service name when none is configured.</summary>
    public const string DefaultServiceName = "xena-smp";

    /// <summary>How often the metrics are sent when nothing is configured.</summary>
    public static readonly TimeSpan DefaultMetricsInterval = TimeSpan.FromSeconds(30);

    /// <summary>Whether telemetry is sent.</summary>
    public bool Enabled { get; set; }

    /// <summary>The service name, the same on all nodes (<c>OTEL_SERVICE_NAME</c>, default <see cref="DefaultServiceName"/>).</summary>
    public string? ServiceName { get; set; }

    /// <summary>The address of the collector (<c>OTEL_EXPORTER_OTLP_ENDPOINT</c>, default <c>http://localhost:4317</c>, gRPC).</summary>
    public string? Endpoint { get; set; }

    /// <summary>How often the metrics are sent (<c>OTEL_METRIC_EXPORT_INTERVAL</c>, default 30 s).</summary>
    public TimeSpan? MetricsInterval { get; set; }

    /// <summary>Whether the endpoint and the interval can be used.</summary>
    public bool IsValid => !Enabled
        || ((string.IsNullOrWhiteSpace(Endpoint) || (Uri.TryCreate(Endpoint, UriKind.Absolute, out var url) && url.Scheme is "http" or "https"))
            && (MetricsInterval is not { } interval || (interval >= TimeSpan.FromSeconds(1) && interval <= TimeSpan.FromDays(1))));
}

/// <summary>How the URL of the responses is found.</summary>
public enum SmpPublicUrlMode
{
    /// <summary>The configured public URL, else the request.</summary>
    Default,

    /// <summary>The request.</summary>
    Request,

    /// <summary>The headers <c>X-Forwarded-Proto</c>, <c>X-Forwarded-Host</c> and <c>X-Forwarded-Port</c>.</summary>
    XForwardedHeader,

    /// <summary>The header <c>Forwarded</c> (RFC 7239).</summary>
    ForwardedHeader,
}

/// <summary>The key that signs the responses: a PKCS#12 file, or a PEM certificate with its PEM private key.</summary>
public sealed class SmpKeystoreOptions
{
    /// <summary>The path of the PKCS#12 file or of the PEM certificate (<c>smp.keystore.path</c>).</summary>
    public string? Path { get; set; }

    /// <summary>The password of the PKCS#12 file (<c>smp.keystore.password</c>).</summary>
    public string? Password { get; set; }

    /// <summary>The alias of the key in the PKCS#12 file; empty = the only key (<c>smp.keystore.key.alias</c>).</summary>
    public string? KeyAlias { get; set; }

    /// <summary>The path of the PEM private key, when <see cref="Path"/> is a PEM certificate.</summary>
    public string? PrivateKeyPath { get; set; }

    /// <summary>The password of an encrypted PEM private key.</summary>
    public string? PrivateKeyPassword { get; set; }
}

/// <summary>Certificates that are trusted: a PKCS#12 or PEM file. A chain must end in a root certificate of it.</summary>
public sealed class SmpTruststoreOptions
{
    /// <summary>The file with the authorities of the Peppol production network, which comes with the server; beside it is <c>peppol-test.pem</c>.</summary>
    public static readonly string PeppolPath = System.IO.Path.Combine(AppContext.BaseDirectory, "truststores", "peppol.pem");

    /// <summary>A relative path is one of the working directory, or else of the folder of the server.</summary>
    internal static string? FindFile(string? path, string workingDirectory)
        => !string.IsNullOrWhiteSpace(path) && !File.Exists(System.IO.Path.Combine(workingDirectory, path))
            && System.IO.Path.Combine(AppContext.BaseDirectory, path) is var beside && File.Exists(beside) ? beside : path;

    /// <summary>The path of the file (<c>smp.truststore.path</c>).</summary>
    public string? Path { get; set; }

    /// <summary>The password of a PKCS#12 file (<c>smp.truststore.password</c>).</summary>
    public string? Password { get; set; }
}

/// <summary>An HTTP proxy.</summary>
public sealed class SmpHttpProxyOptions
{
    /// <summary>Its address, e.g. <c>http://proxy.example.org:8080</c> (<c>http.proxy.host</c>, <c>http.proxy.port</c>).</summary>
    public string? Address { get; set; }

    /// <summary>The user name, if it needs one (<c>http.proxy.username</c>).</summary>
    public string? UserName { get; set; }

    /// <summary>The password (<c>http.proxy.password</c>).</summary>
    public string? Password { get; set; }

    /// <summary>The hosts that are called without it; <c>*</c> stands for anything (<c>http.proxy.nonProxyHosts</c>).</summary>
    public IList<string> Bypass { get; } = [];
}

/// <summary>Own lists of readable names instead of the built-in ones, in the XML format of phoss-SMP.</summary>
public sealed class SmpIdentifierNameOptions
{
    /// <summary>The path of the file of the document types (<c>webapp.nicename.doctypes.path</c>).</summary>
    public string? DocumentTypesPath { get; set; }

    /// <summary>The path of the file of the processes (<c>webapp.nicename.processes.path</c>).</summary>
    public string? ProcessesPath { get; set; }
}

/// <summary>The REST API.</summary>
public sealed class SmpRestOptions
{
    /// <summary>Whether error responses tell the reason in a text body (<c>smp.rest.payload.on.error</c>).</summary>
    public bool PayloadOnError { get; set; } = true;

    /// <summary>The <c>max-age</c> of the HTTP caching of GET responses; zero = none (<c>smp.rest.cache.http.maxage</c>).</summary>
    public TimeSpan HttpCacheMaxAge { get; set; }

    /// <summary>Whether GET responses have an <c>ETag</c> and answer <c>If-None-Match</c> (<c>smp.rest.cache.http.etag</c>).</summary>
    public bool HttpCacheETag { get; set; }

    /// <summary>
    /// Whether GET responses of service groups and service metadata have a <c>Last-Modified</c> and answer
    /// <c>If-Modified-Since</c> (<c>smp.rest.cache.http.lastmodified</c>).
    /// </summary>
    public bool HttpCacheLastModified { get; set; }

    /// <summary>
    /// Whether a failed authentication tells why (<c>webapp.security.login.errordetails</c>); otherwise every failure
    /// says "Username and/or password are invalid!".
    /// </summary>
    public bool AuthErrorDetails { get; set; }

    /// <summary>
    /// Whether the REST API takes Basic authentication with the login name and password. Users with two-factor
    /// authentication always need an API token.
    /// </summary>
    public bool BasicAuthEnabled { get; set; } = true;

    /// <summary>Whether a DELETE of something that does not exist answers 204 instead of 404 (<c>smp.rest.delete.notfound.ok</c>).</summary>
    public bool DeleteNotFoundOk { get; set; }

    /// <summary>Whether the log has the whole exception of a request that failed, with its stack trace (<c>smp.rest.log.exceptions</c>).</summary>
    public bool LogExceptions { get; set; }

    /// <summary>
    /// Whether everybody may ask this SMP to look up participants of other SMPs: <c>/smpquery/…</c> and
    /// <c>/businesscardquery/…</c> (<c>smp.rest.remote.queryapi.disabled</c> is its opposite).
    /// </summary>
    public bool RemoteQueryEnabled { get; set; }

    /// <summary>How long one call of another SMP may take.</summary>
    public TimeSpan RemoteQueryTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>How many of these lookups a node does at a time; the others wait, after 10 seconds they are answered 503.</summary>
    public int RemoteQueryParallelism { get; set; } = 16;

    /// <summary>
    /// Whether the other SMPs may have addresses of private networks. Off, nobody can use the lookup to reach the
    /// servers beside this one.
    /// </summary>
    public bool RemoteQueryPrivateNetworks { get; set; }

    /// <summary>The largest body of a write request, in bytes.</summary>
    public long MaxRequestBodySize { get; set; } = 10 * 1024 * 1024;

    /// <summary>The largest body of an import, in bytes.</summary>
    public long MaxImportBodySize { get; set; } = 512L * 1024 * 1024;

    /// <summary>Whether any HTTP caching is enabled (then HEAD requests are answered too).</summary>
    public bool IsAnyHttpCachingEnabled => HttpCacheMaxAge > TimeSpan.Zero || HttpCacheETag || HttpCacheLastModified;
}

/// <summary>
/// The cache of the public data. Without a Garnet (or Redis) address each node caches in its memory alone; with one,
/// the nodes share a second level in Garnet and tell each other of every change over it.
/// </summary>
public sealed class SmpCacheOptions
{
    /// <summary>Whether the public data is cached at all.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The StackExchange.Redis configuration of Garnet, e.g. <c>garnet:6379</c>; empty = memory alone. Also <c>ConnectionStrings:Garnet</c>.</summary>
    public string? Garnet { get; set; }

    /// <summary>The prefix of all keys and channels in Garnet, so that several SMPs can share one Garnet.</summary>
    public string KeyPrefix { get; set; } = "xena-smp";

    /// <summary>How long a node remembers that a participant does not exist (in its memory only).</summary>
    public TimeSpan MissDuration { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>The most values a node keeps in its memory; the least used go first.</summary>
    public long MaxMemoryEntries { get; set; } = 100_000;

    /// <summary>How long a value is kept in Garnet.</summary>
    public TimeSpan Duration { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>How long a value is kept in the memory of a node. With Garnet it is short, as a missed message can leave it old that long.</summary>
    public TimeSpan MemoryDuration { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// After this time an invalidation is repeated on all nodes, which removes a value that a read of another node
    /// started before the change and wrote after it.
    /// </summary>
    public TimeSpan SecondInvalidationDelay { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>How long a call to Garnet may take before the database is used instead.</summary>
    public TimeSpan GarnetTimeout { get; set; } = TimeSpan.FromMilliseconds(500);
}

/// <summary>The SML. Which SML is used, and whether, is a runtime setting.</summary>
public sealed class SmpSmlOptions
{
    /// <summary>The ID of this SMP in the SML (<c>sml.smpid</c>).</summary>
    public string? SmpId { get; set; }

    /// <summary>The URL under which this SMP is registered in the SML; empty = the public URL (<c>sml.smp.hostname</c>).</summary>
    public string? LogicalAddress { get; set; }

    /// <summary>How long a call may take; zero = no limit (<c>sml.request.timeout</c>).</summary>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>How long the connection may take (<c>sml.connection.timeout</c>).</summary>
    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// How many participants a node registers, removes or migrates at a time. Each keeps a connection to the database, so
    /// it must stay well below the pool of PgBouncer.
    /// </summary>
    public int Parallelism { get; set; } = 4;

    /// <summary>The pause between two pages of participants (<c>sml.sync.page.delay</c>).</summary>
    public TimeSpan SyncPageDelay { get; set; }

    /// <summary>For how many days the reports of comparisons are kept; zero = for ever (<c>sml.sync.retention.days</c>).</summary>
    public int SyncRetentionDays { get; set; } = 30;

    /// <summary>How many participants a repair sends in one call (<c>sml.repair.chunk.size</c>).</summary>
    public int RepairChunkSize { get; set; } = 100;
}

/// <summary>The jobs that run in the background.</summary>
public sealed class SmpJobOptions
{
    /// <summary>For how many days the files of exports are kept; zero = for ever (<c>smp.export.retention.days</c>).</summary>
    public int ExportRetentionDays { get; set; } = 30;

    /// <summary>For how many days the reports of imports, and of checks of a file, are kept; zero = for ever.</summary>
    public int ImportRetentionDays { get; set; } = 365;
}

/// <summary>The Peppol Directory. Its address, and whether it is used, are runtime settings.</summary>
public sealed class SmpDirectoryOptions
{
    /// <summary>The key with which the SMP identifies itself; empty = the one that signs the responses (<c>pdclient.keystore.*</c>).</summary>
    public SmpKeystoreOptions Keystore { get; set; } = new();

    /// <summary>The trusted authorities; empty = those of <c>Smp:Truststore</c> (<c>pdclient.truststore.*</c>).</summary>
    public SmpTruststoreOptions Truststore { get; set; } = new();

    /// <summary>How long the connection may take (<c>pdclient.http.connect.timeout</c>).</summary>
    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>How long a call may take; zero = no limit.</summary>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>How many calls a node sends at a time.</summary>
    public int Parallelism { get; set; } = 4;
}

/// <summary>The check of the participants in the DNS.</summary>
public sealed class SmpDnsCheckOptions
{
    /// <summary>The IP addresses of the DNS servers; empty = those of the system.</summary>
    public IList<string> Servers { get; } = [];

    /// <summary>How many lookups run at a time (<c>smp.dnscheck.threads</c>).</summary>
    public int Parallelism { get; set; } = 8;

    /// <summary>The DNS servers as addresses.</summary>
    public IReadOnlyList<System.Net.IPAddress> GetServers() => [.. Servers.Select(s =>
        System.Net.IPAddress.TryParse(s, out var address) ? address : throw new InvalidOperationException($"Smp:DnsCheck:Servers '{s}' is no IP address"))];
}

/// <summary>The first administrator, created when the database has no user.</summary>
public sealed class SmpInitialAdministratorOptions
{
    /// <summary>The login name (and e-mail address).</summary>
    public string? UserName { get; set; }

    /// <summary>The password; it must meet the password rules of ASP.NET Core Identity.</summary>
    public string? Password { get; set; }
}

/// <summary>The logins of the administration (<c>Smp:Administration</c>).</summary>
public sealed class SmpAdministrationOptions
{
    /// <summary>A login ends this long after the last <c>GET /api/session</c>, which the web application calls while it is used.</summary>
    public TimeSpan SessionTimeout { get; set; } = TimeSpan.FromHours(1);

    /// <summary>A login ends after this time even when it is used all the time.</summary>
    public TimeSpan LongestSession { get; set; } = TimeSpan.FromHours(12);

    /// <summary>
    /// How many passwords and two-factor codes a client address may try on a node per minute; 0 = no limit. The lockout
    /// of a user after 5 failures does not depend on it. The same number of wrong passwords is allowed for the Basic
    /// authentication of the REST API, counted apart.
    /// </summary>
    public int LoginAttemptsPerMinute { get; set; } = 20;

    /// <summary>Tell why a login failed (<c>webapp.security.login.errordetails</c> of phoss-SMP); else nobody learns which users exist.</summary>
    public bool LoginErrorDetails { get; set; }

    /// <summary>The name of this SMP in authenticator apps (<c>smp.totp.issuer</c> of phoss-SMP).</summary>
    public string TwoFactorIssuer { get; set; } = "Xena.Smp";

    /// <summary>
    /// Whether the two-factor login can be used (<c>smp.totp.enabled</c>). Off, no login asks for a code, not even of
    /// users who have set it up.
    /// </summary>
    public bool TwoFactorEnabled { get; set; } = true;

    /// <summary>Whether the list of the service groups shows their extensions (<c>webapp.servicegroups.extensions.show</c>).</summary>
    public bool ShowExtensions { get; set; }

    /// <summary>Whether the system message may have Markdown: paragraphs, lists, links and emphasis (<c>webapp.systemmsg.usemarkdown</c>).</summary>
    public bool SystemMessageMarkdown { get; set; } = true;

    /// <summary>Whether administrators see the logins and may end them (<c>webapp.page.admin.monitoring.sessions.disabled</c> is its opposite).</summary>
    public bool ShowSessions { get; set; } = true;

    /// <summary>Whether administrators see the environment variables of the server (<c>webapp.page.admin.sysinfo.envvars.disabled</c> is its opposite).</summary>
    public bool ShowEnvironmentVariables { get; set; } = true;

    /// <summary>Whether administrators may call addresses and try ports from the server, to find out what it can reach.</summary>
    public bool NetworkTools { get; set; } = true;

    /// <summary>The Content Security Policy of the pages.</summary>
    public SmpContentSecurityOptions ContentSecurity { get; set; } = new();
}

/// <summary>E-mails about the errors of the server (<c>Smp:Mail</c>); without host, sender and receiver none are sent.</summary>
public sealed class SmpMailOptions
{
    /// <summary>The name of the SMTP server (<c>smp.smtp.hostname</c>).</summary>
    public string? Host { get; set; }

    /// <summary>Its port (<c>smp.smtp.port</c>); empty = 465 with <see cref="Ssl"/>, 587 with <see cref="StartTls"/>, else 25.</summary>
    public int? Port { get; set; }

    /// <summary>The user name, if it needs one (<c>smp.smtp.username</c>).</summary>
    public string? UserName { get; set; }

    /// <summary>The password (<c>smp.smtp.password</c>).</summary>
    public string? Password { get; set; }

    /// <summary>TLS from the start (<c>smp.smtp.ssl</c>).</summary>
    public bool Ssl { get; set; }

    /// <summary>TLS after the greeting (<c>smp.smtp.starttls</c>, which is off in phoss-SMP); without effect with <see cref="Ssl"/>.</summary>
    public bool StartTls { get; set; } = true;

    /// <summary>How long the connection and each answer may take (<c>smp.smtp.connectiontimeoutms</c>, <c>smp.smtp.sockettimeoutms</c>).</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>The address of the sender (<c>smp.errorhandler.sender.email</c>).</summary>
    public string? From { get; set; }

    /// <summary>The name of the sender (<c>smp.errorhandler.sender.name</c>); empty = the name of the application.</summary>
    public string? FromName { get; set; }

    /// <summary>The address of the receiver, or several with commas (<c>smp.errorhandler.receiver.email</c>).</summary>
    public string? To { get; set; }

    /// <summary>Whether e-mails are sent.</summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNullWhen(true, nameof(Host), nameof(From), nameof(To))]
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(From) && !string.IsNullOrWhiteSpace(To);

    /// <summary>Whether the values can be used.</summary>
    public bool IsValid => Port is null or (>= 1 and <= 65535) && Timeout > TimeSpan.Zero && Timeout <= TimeSpan.FromMinutes(10)
        && (string.IsNullOrWhiteSpace(From) || MimeKit.MailboxAddress.TryParse(From, out _))
        && (string.IsNullOrWhiteSpace(To) || MimeKit.InternetAddressList.TryParse(To, out _));
}

/// <summary>The Content Security Policy of the pages.</summary>
public sealed class SmpContentSecurityOptions
{
    /// <summary>Whether the pages have one (<c>csp.enabled</c>).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Whether browsers only report what it forbids (<c>csp.reporting.only</c>).</summary>
    public bool ReportOnly { get; set; }

    /// <summary>Whether browsers report to <c>/smp-cspreporting</c>, which writes the reports to the log (<c>csp.reporting.enabled</c>).</summary>
    public bool ReportingEnabled { get; set; }
}
