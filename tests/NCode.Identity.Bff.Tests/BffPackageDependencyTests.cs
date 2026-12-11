// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using Xunit;

namespace NCode.Identity.Bff.Tests;

public class BffPackageDependencyTests : BaseTests
{
    [Fact]
    public void BffAssemblies_ReferenceNoServerPackage()
    {
        Assembly[] assemblies =
        [
            typeof(BffLibrary).Assembly,
            Assembly.Load(new AssemblyName("NCode.Identity.Bff")),
        ];

        foreach (var assembly in assemblies)
        {
            foreach (var reference in assembly.GetReferencedAssemblies())
            {
                var name = reference.Name ?? string.Empty;
                if (!name.StartsWith("NCode.Identity.OpenId.", StringComparison.Ordinal))
                    continue;

                var isAllowed =
                    name == "NCode.Identity.OpenId.Client.Abstractions"
                    || name == "NCode.Identity.OpenId.Protocol.Abstractions";

                Assert.True(isAllowed, name);
            }
        }
    }

    [Fact]
    public void BffAssembly_ReferencesOnlyAbstractionModelAndFoundationPackages()
    {
        var assembly = Assembly.Load(new AssemblyName("NCode.Identity.Bff"));

        foreach (var reference in assembly.GetReferencedAssemblies())
        {
            var name = reference.Name ?? string.Empty;
            if (
                !name.StartsWith("NCode.Identity.", StringComparison.Ordinal)
                && !IsNCodeProductPackage(name)
            )
                continue;

            // The foundation packages, the NCode.Jose product's NCode.Jose.Json, NCode.Jose.Time and NCode.Jwk among
            // them, are referenced by any package (ADR-1500).
            var isAllowed =
                name.EndsWith(".Abstractions", StringComparison.Ordinal)
                || name == "NCode.Identity.Time"
                || name == "NCode.Identity.AspNetCore"
                || name == "NCode.Jose.Json"
                || name == "NCode.Jose.Time"
                || name == "NCode.Jwk";

            Assert.True(isAllowed, name);
        }
    }

    [Fact]
    public void ProtocolAssembly_ReferencesOnlyTheRuntime()
    {
        foreach (var reference in typeof(BffUserDocumentNames).Assembly.GetReferencedAssemblies())
        {
            var name = reference.Name ?? string.Empty;
            var isRuntime =
                name == "netstandard"
                || name == "System"
                || name.StartsWith("System.", StringComparison.Ordinal);

            Assert.True(isRuntime, name);
        }
    }

    // The NCode.Jose and NCode.Secrets products' packages, which the family references as any consumer does
    // (ADR-1544, ADR-1545).
    // See NCodeGroup/Jose ADR-1538: https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md
    private static bool IsNCodeProductPackage(string name) =>
        name.StartsWith("NCode.Jose", StringComparison.Ordinal)
        || name.StartsWith("NCode.Secrets", StringComparison.Ordinal)
        || name.StartsWith("NCode.Jwk", StringComparison.Ordinal)
        || name.StartsWith("NCode.Jwt", StringComparison.Ordinal)
        || name.StartsWith("NCode.Cose", StringComparison.Ordinal)
        || name.StartsWith("NCode.Cwt", StringComparison.Ordinal);
}
