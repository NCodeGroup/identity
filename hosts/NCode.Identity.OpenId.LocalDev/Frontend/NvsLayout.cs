// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;

namespace NCode.Identity.OpenId.LocalDev.Frontend;

/// <summary>
/// Where NVS (Node Version Switcher) keeps its installs on a machine: its home, and the path under a version folder of
/// the folder that holds <c>node</c>.
/// </summary>
/// <param name="Home">The NVS home, which holds a <c>node</c> folder with one folder per installed version.</param>
/// <param name="BinarySubdirectory">
/// The path, under a version folder, of the folder that holds <c>node</c>, or <see langword="null"/> for an
/// architecture that NVS lays out no folder for.
/// </param>
internal sealed record NvsLayout(string Home, string? BinarySubdirectory)
{
    /// <summary>
    /// Gets the NVS layout on Windows, where <c>node</c> sits in the architecture's folder.
    /// </summary>
    /// <param name="nvsHome">The value of <c>NVS_HOME</c>, which is null or empty when it is not set.</param>
    /// <param name="localApplicationData">The local application data directory.</param>
    /// <param name="architecture">The processor architecture.</param>
    /// <returns>
    /// The layout whose home is <paramref name="nvsHome"/> when it is set, else <c>nvs</c> under
    /// <paramref name="localApplicationData"/>, and whose binary subdirectory is the architecture's folder name.
    /// </returns>
    internal static NvsLayout ForWindows(
        string? nvsHome,
        string localApplicationData,
        Architecture architecture
    )
    {
        var home = string.IsNullOrEmpty(nvsHome)
            ? Path.Combine(localApplicationData, "nvs")
            : nvsHome;
        var binarySubdirectory = NvsNode.GetArchitectureName(architecture);

        return new NvsLayout(home, binarySubdirectory);
    }

    /// <summary>
    /// Gets the NVS layout on Linux and macOS, where <c>node</c> sits in the <c>bin</c> folder of the architecture's
    /// folder.
    /// </summary>
    /// <param name="nvsHome">The value of <c>NVS_HOME</c>, which is null or empty when it is not set.</param>
    /// <param name="userProfile">The user profile directory.</param>
    /// <param name="architecture">The processor architecture.</param>
    /// <returns>
    /// The layout whose home is <paramref name="nvsHome"/> when it is set, else <c>.nvs</c> under
    /// <paramref name="userProfile"/>, and whose binary subdirectory is the architecture's folder name and <c>bin</c>,
    /// or <see langword="null"/> for an architecture that NVS lays out no folder for.
    /// </returns>
    internal static NvsLayout ForPosix(
        string? nvsHome,
        string userProfile,
        Architecture architecture
    )
    {
        var home = string.IsNullOrEmpty(nvsHome) ? Path.Combine(userProfile, ".nvs") : nvsHome;
        var name = NvsNode.GetArchitectureName(architecture);
        var binarySubdirectory = name is null ? null : Path.Combine(name, "bin");

        return new NvsLayout(home, binarySubdirectory);
    }
}
