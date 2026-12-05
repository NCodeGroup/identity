// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;

namespace NCode.Identity.OpenId.LocalDev.Frontend;

/// <summary>
/// Provides lookup of Node installs that NVS (Node Version Switcher) lays out on disk.
/// </summary>
internal static class NvsNode
{
    /// <summary>
    /// Gets the name that NVS gives an architecture's install folder.
    /// </summary>
    /// <param name="architecture">The processor architecture.</param>
    /// <returns>
    /// The folder name, or <see langword="null"/> for an architecture that NVS lays out no folder for.
    /// </returns>
    internal static string? GetArchitectureName(Architecture architecture) =>
        architecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "arm64",
            Architecture.X86 => "x86",
            _ => null,
        };

    /// <summary>
    /// Finds the directory that holds <c>node</c> in the newest NVS install of a Node major version.
    /// </summary>
    /// <param name="layout">The NVS layout of the machine.</param>
    /// <param name="major">The Node major version to find.</param>
    /// <returns>
    /// The directory that holds <c>node</c>, such as <c>x64</c> on Windows or <c>arm64/bin</c> elsewhere, in the
    /// highest installed version of <paramref name="major"/>, or <see langword="null"/> when the layout has no binary
    /// subdirectory, the <c>node</c> folder under the NVS home does not exist, or it has no such install.
    /// </returns>
    internal static string? FindDirectory(NvsLayout layout, int major)
    {
        var binarySubdirectory = layout.BinarySubdirectory;
        if (binarySubdirectory is null)
            return null;

        var nvsNodeRoot = Path.Combine(layout.Home, "node");
        if (!Directory.Exists(nvsNodeRoot))
            return null;

        // NVS lays each install out as <root>/<version>/<arch>, with node in that directory on Windows and in its bin
        // directory elsewhere; take that directory of the highest version of the major. Versions compare numerically
        // (22.9.0 < 22.22.2), never as strings. build/frontend-install.ps1 installs the pinned pnpm into this same
        // directory, so it resolves alongside node.
        return Directory
            .EnumerateDirectories(nvsNodeRoot, $"{major}.*")
            .Select(versionDir =>
            {
                var versionName = Path.GetFileName(versionDir);

                return (
                    VersionDir: versionDir,
                    Version: Version.TryParse(versionName, out var version) ? version : null
                );
            })
            .Where(install => install.Version?.Major == major)
            .OrderByDescending(install => install.Version)
            .Select(install => Path.Combine(install.VersionDir, binarySubdirectory))
            .FirstOrDefault(Directory.Exists);
    }
}
