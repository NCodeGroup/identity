// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Xunit;

namespace NCode.Identity.Bff.Blazor.Client.Tests;

public class BffBlazorClientPackageDependencyTests : BaseTests
{
    // The registration builder, the foundation packages and the NCode.Jose JSON foundation are referenced by any
    // package (ADR-1500, ADR-1543).
    private static string[] AllowedReferences { get; } =
    [
        "NCode.Identity.Bff.Protocol.Abstractions",
        "NCode.Identity.Registration",
        "NCode.Identity.Time",
        "NCode.Jose.Json",
    ];

    #region Assembly Tests

    [Fact]
    public void Assembly_Always_ReferencesOnlyTheSharedBffPackageAndTheFoundation()
    {
        foreach (var reference in typeof(BffBlazorClientLibrary).Assembly.GetReferencedAssemblies())
        {
            var name = reference.Name ?? string.Empty;
            if (
                !name.StartsWith("NCode.Identity.", StringComparison.Ordinal)
                && !IsNCodeJosePackage(name)
            )
                continue;

            Assert.Contains(name, AllowedReferences);
        }
    }

    [Fact]
    public void Assembly_Always_ReferencesNoAspNetCoreServerAssembly()
    {
        foreach (var reference in typeof(BffBlazorClientLibrary).Assembly.GetReferencedAssemblies())
        {
            var name = reference.Name ?? string.Empty;
            if (!name.StartsWith("Microsoft.AspNetCore.", StringComparison.Ordinal))
                continue;

            // The browser-safe assemblies that Microsoft.AspNetCore.Components.Authorization brings.
            var isAllowed =
                name.StartsWith("Microsoft.AspNetCore.Components", StringComparison.Ordinal)
                || name.StartsWith("Microsoft.AspNetCore.Authorization", StringComparison.Ordinal)
                || name.StartsWith("Microsoft.AspNetCore.Metadata", StringComparison.Ordinal);

            Assert.True(isAllowed, name);
        }
    }

    #endregion

    // The NCode.Jose product's packages (ADR-1538), which the family references as any consumer does (ADR-1544).
    private static bool IsNCodeJosePackage(string name) =>
        name.StartsWith("NCode.Jose", StringComparison.Ordinal)
        || name.StartsWith("NCode.Jwk", StringComparison.Ordinal)
        || name.StartsWith("NCode.Jwt", StringComparison.Ordinal)
        || name.StartsWith("NCode.Cose", StringComparison.Ordinal)
        || name.StartsWith("NCode.Cwt", StringComparison.Ordinal);
}
