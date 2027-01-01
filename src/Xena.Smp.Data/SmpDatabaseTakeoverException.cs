// Xena.Smp - .NET port of phoss-SMP (https://github.com/phax/phoss-smp). Copyright 2026-2027 Jakub Vrbata.
// Licensed under the Apache License, Version 2.0 (see LICENSE).

namespace Xena.Smp.Data;

/// <summary>The database of phoss-SMP can not be taken over. Nothing was changed in it.</summary>
public sealed class SmpDatabaseTakeoverException(string message, Exception? innerException = null) : Exception(message, innerException);
