// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;
using Xena.Smp.Server.Rest;
using Xena.Smp.Server.Telemetry;

namespace Xena.Smp.Server.Administration;

/// <summary>What all calls of the API of the administration have in common: no caching, the protection against calls from other sites, errors as JSON.</summary>
public sealed partial class SmpAdminApiMiddleware(RequestDelegate next, ILogger<SmpAdminApiMiddleware> logger)
{
    /// <summary>
    /// The header that every call that changes something must have, with any value. A page of another site can not send it
    /// without asking this server first (CORS), which never allows it. The cookies are <c>SameSite=Strict</c>
    /// too, but this alone does not keep out other servers of the same domain.
    /// </summary>
    public const string RequestHeader = "X-Xena-Smp";

    // more than any call needs
    private const long MaxRequestBodySize = 1024 * 1024;

    // but the service groups of a bulk change are named one by one
    private const long MaxBulkChangeBodySize = 32 * 1024 * 1024;

    /// <summary>Answers a call.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Task.CompletedTask;
        });
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } bodySize)
        {
            bodySize.MaxRequestBodySize = context.Request.Path.Value?.Contains("/bulk-changes/", StringComparison.Ordinal) == true ? MaxBulkChangeBodySize : MaxRequestBodySize;
        }

        try
        {
            if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method) && context.Request.Headers[RequestHeader].Count == 0)
            {
                throw new SmpAdminException(StatusCodes.Status400BadRequest, "MissingRequestHeader", $"The header '{RequestHeader}' is missing");
            }

            // PostgreSQL refuses NUL, even in a search; Kestrel itself refuses it in the path
            if (context.Request.Query.Any(q => q.Value.Any(v => v?.Contains('\0', StringComparison.Ordinal) == true)))
            {
                throw new SmpAdminException(StatusCodes.Status400BadRequest, "InvalidRequest", "The address has an invalid character");
            }

            await next(context);
        }
        catch (SmpAdminException ex) when (!context.Response.HasStarted)
        {
            await WriteAsync(context, ex.Status, ex.Errors);
        }
        catch (SmpServerException ex) when (!context.Response.HasStarted)
        {
            var status = SmpPublicApiMiddleware.GetStatusCode(ex, context.Request.Method, deleteNotFoundOk: false);
            if (status == StatusCodes.Status500InternalServerError)
            {
                LogError(ex, context.Request.Method, GetLogPath(context));
            }

            await WriteAsync(context, status, [new SmpAdminError(ex.GetType().Name.Replace("Smp", string.Empty, StringComparison.Ordinal).Replace("Exception", string.Empty, StringComparison.Ordinal), ex.Message)]);
        }
        catch (BadHttpRequestException ex) when (!context.Response.HasStarted)
        {
            // the message names the parameter or the property of the JSON; a form shows it at its field
            var json = ex.InnerException as System.Text.Json.JsonException;
            await WriteAsync(
                context,
                ex.StatusCode,
                [new SmpAdminError("InvalidRequest", json?.Message ?? ex.Message) { Field = json?.Path is { } path && path.StartsWith("$.", StringComparison.Ordinal) ? path[2..] : null }]);
        }
    }

    /// <summary>Answers with a refusal: <c>{"status":…,"errors":[{"code":…,"message":…}]}</c>.</summary>
    public static Task WriteAsync(HttpContext context, int status, string code, string message) => WriteJsonAsync(context, status, [new SmpAdminError(code, message)]);

    private static Task WriteJsonAsync(HttpContext context, int status, IReadOnlyList<SmpAdminError> errors)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new { status, errors }, context.RequestAborted);
    }

    /// <summary>The path for the log; a mistyped call of the REST API below <c>/api</c> may have a migration key, which is still valid.</summary>
    private static string GetLogPath(HttpContext context) => SmpMigrationKeyRedactor.Redact(SmpPublicApiMiddleware.LogEscape(context.Request.Path.Value));

    private Task WriteAsync(HttpContext context, int status, IReadOnlyList<SmpAdminError> errors)
    {
        LogRefused(context.Request.Method, GetLogPath(context), status, string.Join(", ", errors.Select(e => e.Code)));
        return WriteJsonAsync(context, status, errors);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "[Administration] {Method} {Path} was refused with {Status}: {Codes}")]
    private partial void LogRefused(string method, string path, int status, string codes);

    [LoggerMessage(Level = LogLevel.Error, Message = "[Administration] {Method} {Path} failed")]
    private partial void LogError(Exception exception, string method, string path);
}
