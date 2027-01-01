// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp).
// Copyright (C) 2014-2026 Philip Helger and contributors; .NET port Copyright 2026-2027 Jakub Vrbata.
// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL
// was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Xena.Smp;

/// <summary>Base of the exceptions the SMP turns into HTTP responses.</summary>
public abstract class SmpServerException : Exception
{
    /// <summary>Creates the exception.</summary>
    protected SmpServerException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>Something requested does not exist (HTTP 404).</summary>
public sealed class SmpNotFoundException(string message) : SmpServerException(message);

/// <summary>The request is invalid (HTTP 400).</summary>
public sealed class SmpBadRequestException(string message, Exception? inner = null) : SmpServerException(message, inner);

/// <summary>The object already exists or another conflict (HTTP 409 in some APIs, 400 in others).</summary>
public sealed class SmpConflictException(string message) : SmpServerException(message);

/// <summary>The SML refused or failed (HTTP 500 with SML details).</summary>
public sealed class SmpSmlException(string message, Exception? inner = null) : SmpServerException(message, inner);

/// <summary>An unexpected failure (HTTP 500).</summary>
public sealed class SmpInternalErrorException(string message, Exception? inner = null) : SmpServerException(message, inner);

/// <summary>A precondition of the request is not met, e.g. a disabled integration (HTTP 412).</summary>
public sealed class SmpPreconditionFailedException(string message) : SmpServerException(message);

/// <summary>The credentials are missing, invalid or not allowed to do this (HTTP 403, as phoss-SMP).</summary>
public sealed class SmpUnauthorizedException(string message) : SmpServerException(message);

/// <summary>The caller changes what was changed since it was read (HTTP 409).</summary>
public sealed class SmpOutdatedException(string message) : SmpServerException(message);

/// <summary>The client has tried too many wrong passwords (HTTP 429 with Retry-After).</summary>
public sealed class SmpTooManyAttemptsException(string message) : SmpServerException(message);

/// <summary>The SMP can not do it now, e.g. another bulk change runs (HTTP 503 with Retry-After).</summary>
public sealed class SmpServiceUnavailableException(string message) : SmpServerException(message);
