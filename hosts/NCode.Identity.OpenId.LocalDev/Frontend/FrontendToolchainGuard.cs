// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text;
using NCode.Buffers;

namespace NCode.Identity.OpenId.LocalDev.Frontend;

/// <summary>
/// Fails the AppHost at startup, with one message that names the repair command, when the frontend toolchain is not
/// ready: no Node of the pinned major is available, or the installed pnpm workspace no longer matches the repository.
/// </summary>
/// <param name="repositoryRoot">The repository root, which holds <c>.node-version</c> and the <c>frontend</c>
/// workspace.</param>
internal class FrontendToolchainGuard(string repositoryRoot)
{
    /// <summary>
    /// The command that repairs a stale or missing frontend toolchain.
    /// </summary>
    internal const string RepairCommand = "./build/frontend-install.ps1";

    /// <summary>
    /// Prepends a directory to a <c>PATH</c> value unless it is already one of its entries.
    /// </summary>
    /// <param name="path">The current <c>PATH</c> value.</param>
    /// <param name="directory">The directory to prepend.</param>
    /// <returns>The <c>PATH</c> value that starts with <paramref name="directory"/>.</returns>
    internal static string PrependToPath(string path, string directory)
    {
        if (path.Split(Path.PathSeparator).Contains(directory, StringComparer.OrdinalIgnoreCase))
            return path;

        return path.Length == 0 ? directory : $"{directory}{Path.PathSeparator}{path}";
    }

    /// <summary>
    /// Formats the single message that lists every problem and names the repair command.
    /// </summary>
    /// <param name="problems">The problems to list.</param>
    /// <returns>The message.</returns>
    internal static string FormatMessage(IReadOnlyList<string> problems)
    {
        var lines = new List<string>(problems.Count + 2)
        {
            "The frontend toolchain is not ready, so the frontend resources would fail to start:",
        };
        var problemLines = problems.Select(problem => $"- {problem}");
        lines.AddRange(problemLines);
        lines.Add($"Run {RepairCommand} to repair it, then start the AppHost again.");

        return string.Join("\n", lines);
    }

    /// <summary>
    /// Gets the NVS <c>node</c> root directory, which is <c>node</c> under the NVS home: <c>NVS_HOME</c> when it is
    /// set, else <c>nvs</c> under the local application data directory on Windows, else <c>.nvs</c> under the user
    /// profile directory.
    /// </summary>
    /// <returns>The directory, or <see langword="null"/> when it does not exist.</returns>
    [ExcludeFromCodeCoverage(Justification = "Ambient environment passthrough.")]
    internal virtual string? GetNvsNodeRoot()
    {
        var nvsHome = Environment.GetEnvironmentVariable("NVS_HOME");
        if (string.IsNullOrEmpty(nvsHome))
        {
            if (OperatingSystem.IsWindows())
            {
                var localApplicationData = Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData
                );
                nvsHome = Path.Combine(localApplicationData, "nvs");
            }
            else
            {
                var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                nvsHome = Path.Combine(userProfile, ".nvs");
            }
        }

        var root = Path.Combine(nvsHome, "node");

        return Directory.Exists(root) ? root : null;
    }

    /// <summary>
    /// Gets the path, under an NVS version directory, of the directory that holds <c>node</c> for this machine.
    /// </summary>
    /// <returns>
    /// The architecture's directory name on Windows, or that name and <c>bin</c> elsewhere, or
    /// <see langword="null"/> when NVS lays out no directory for the architecture of this machine.
    /// </returns>
    [ExcludeFromCodeCoverage(Justification = "Ambient environment passthrough.")]
    internal virtual string? GetNvsBinarySubdirectory()
    {
        var architecture = RuntimeInformation.OSArchitecture;
        var name = NvsNode.GetArchitectureName(architecture);
        if (name is null)
            return null;

        return OperatingSystem.IsWindows() ? name : Path.Combine(name, "bin");
    }

    /// <summary>
    /// Gets the <c>PATH</c> value of this process.
    /// </summary>
    /// <returns>The <c>PATH</c> value, or an empty string when it is not set.</returns>
    [ExcludeFromCodeCoverage(Justification = "Ambient environment passthrough.")]
    internal virtual string GetPath() => Environment.GetEnvironmentVariable("PATH") ?? string.Empty;

    /// <summary>
    /// Sets the <c>PATH</c> value of this process, which child processes inherit.
    /// </summary>
    /// <param name="path">The new <c>PATH</c> value.</param>
    [ExcludeFromCodeCoverage(Justification = "Ambient environment passthrough.")]
    internal virtual void SetPath(string path) => Environment.SetEnvironmentVariable("PATH", path);

    /// <summary>
    /// Runs <c>node --version</c> with the <c>PATH</c> of this process.
    /// </summary>
    /// <returns>The trimmed version text, or <see langword="null"/> when <c>node</c> cannot be run.</returns>
    [ExcludeFromCodeCoverage(Justification = "Ambient environment passthrough.")]
    internal virtual string? ReadNodeVersion()
    {
        var startInfo = new ProcessStartInfo("node", "--version")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = SecureEncoding.UTF8,
        };

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
                return null;

            var output = new StringBuilder();
            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                    output.AppendLine(e.Data);
            };
            process.BeginOutputReadLine();

            var exitTimeout = TimeSpan.FromSeconds(10);
            if (!process.WaitForExit(exitTimeout))
            {
                process.Kill(entireProcessTree: true);
                return null;
            }

            // The parameterless overload waits until the redirected output has been fully read.
            process.WaitForExit();

            return process.ExitCode == 0 ? output.ToString().Trim() : null;
        }
        catch (Win32Exception)
        {
            // there is no node on PATH
            return null;
        }
    }

    /// <summary>
    /// Finds every reason why the frontend toolchain is not ready.
    /// </summary>
    /// <param name="pins">The toolchain versions that the frontend workspace pins.</param>
    /// <returns>The human-readable problems, which is empty when the toolchain is ready.</returns>
    internal IReadOnlyList<string> FindProblems(FrontendPins pins)
    {
        var problems = new List<string>();

        var nodeVersion = ReadNodeVersion();
        if (nodeVersion is null)
        {
            problems.Add(
                $"Node.js {pins.NodeMajor} (pinned in .node-version) was not found: NVS has no install of it and 'node' is not on PATH."
            );
        }
        else if (FrontendPins.ParseNodeMajor(nodeVersion) != pins.NodeMajor)
        {
            problems.Add(
                $"Node.js {pins.NodeMajor} is pinned in .node-version, but 'node' on PATH is {nodeVersion}."
            );
        }

        var frontendDirectory = Path.Combine(repositoryRoot, "frontend");
        var workspaceProblems = WorkspaceInstall.FindProblems(frontendDirectory, pins.PnpmVersion);
        problems.AddRange(workspaceProblems);

        return problems;
    }

    /// <summary>
    /// Puts the newest NVS install of the pinned Node major on the <c>PATH</c> of this process, then verifies that the
    /// toolchain is ready.
    /// </summary>
    /// <exception cref="InvalidOperationException">The toolchain is not ready.</exception>
    internal void EnsureReady()
    {
        var pins = FrontendPins.Read(repositoryRoot);

        var nvsNodeRoot = GetNvsNodeRoot();
        var binarySubdirectory = GetNvsBinarySubdirectory();
        if (nvsNodeRoot is not null && binarySubdirectory is not null)
        {
            var nodeDirectory = NvsNode.FindDirectory(nvsNodeRoot, pins.NodeMajor, binarySubdirectory);
            if (nodeDirectory is not null)
            {
                var currentPath = GetPath();
                var updatedPath = PrependToPath(currentPath, nodeDirectory);
                SetPath(updatedPath);
            }
        }

        var problems = FindProblems(pins);
        if (problems.Count > 0)
        {
            var message = FormatMessage(problems);
            throw new InvalidOperationException(message);
        }
    }
}
