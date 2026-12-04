// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

namespace NCode.Identity.Secrets.KeyTypes;

/// <summary>
/// Sizes the buffer a PKCS#8 private-key export writes into.
/// </summary>
internal static class Pkcs8ExportBuffer
{
    /// <summary>
    /// The size, in bytes, a PKCS#8 export first tries before it doubles.
    /// </summary>
    internal const int InitialSize = 4096;
}
