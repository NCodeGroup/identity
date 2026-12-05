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
    /// Gets the NVS home on Windows.
    /// </summary>
    /// <param name="nvsHome">The value of <c>NVS_HOME</c>, which is null or empty when it is not set.</param>
    /// <param name="localApplicationData">The local application data directory.</param>
    /// <returns>
    /// <paramref name="nvsHome"/> when it is set, else <c>nvs</c> under <paramref name="localApplicationData"/>.
    /// </returns>
    internal static string GetWindowsHome(string? nvsHome, string localApplicationData)
    {
        if (!string.IsNullOrEmpty(nvsHome))
            return nvsHome;

        return Path.Combine(localApplicationData, "nvs");
    }

    /// <summary>
    /// Gets the NVS home on Linux and macOS.
    /// </summary>
    /// <param name="nvsHome">The value of <c>NVS_HOME</c>, which is null or empty when it is not set.</param>
    /// <param name="userProfile">The user profile directory.</param>
    /// <returns>
    /// <paramref name="nvsHome"/> when it is set, else <c>.nvs</c> under <paramref name="userProfile"/>.
    /// </returns>
    internal static string GetPosixHome(string? nvsHome, string userProfile)
    {
        if (!string.IsNullOrEmpty(nvsHome))
            return nvsHome;

        return Path.Combine(userProfile, ".nvs");
    }

    /// <summary>
    /// Gets the path, under an NVS version directory, of the directory that holds <c>node</c> on Windows.
    /// </summary>
    /// <param name="architecture">The processor architecture.</param>
    /// <returns>
    /// The architecture's folder name, or <see langword="null"/> for an architecture that NVS lays out no folder for.
    /// </returns>
    internal static string? GetWindowsBinarySubdirectory(Architecture architecture) =>
        GetArchitectureName(architecture);

    /// <summary>
    /// Gets the path, under an NVS version directory, of the directory that holds <c>node</c> on Linux and macOS.
    /// </summary>
    /// <param name="architecture">The processor architecture.</param>
    /// <returns>
    /// The architecture's folder name and <c>bin</c>, or <see langword="null"/> for an architecture that NVS lays out
    /// no folder for.
    /// </returns>
    internal static string? GetPosixBinarySubdirectory(Architecture architecture)
    {
        var name = GetArchitectureName(architecture);
        if (name is null)
            return null;

        return Path.Combine(name, "bin");
    }

    /// <summary>
    /// Finds the directory that holds <c>node</c> in the newest NVS install of a Node major version.
    /// </summary>
    /// <param name="nvsNodeRoot">The NVS <c>node</c> root directory, which holds one directory per version.</param>
    /// <param name="major">The Node major version to find.</param>
    /// <param name="binarySubdirectory">
    /// The path, under a version's directory, of the directory that holds <c>node</c>.
    /// </param>
    /// <returns>
    /// The directory that holds <c>node</c>, such as <c>x64</c> on Windows or <c>arm64/bin</c> elsewhere, in the
    /// highest installed version of <paramref name="major"/>, or <see langword="null"/> when the root does not exist or
    /// has no such install.
    /// </returns>
    internal static string? FindDirectory(string nvsNodeRoot, int major, string binarySubdirectory)
    {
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
