#!/usr/bin/env pwsh
#requires -version 7

<#
.SYNOPSIS
    Checks the guards of Directory.Build.targets and build/NCode.Jose.Boundary.targets (ADR-1197, ADR-1385, ADR-1501,
    ADR-1519, ADR-1538, ADR-1544, ADR-1547) against fixture projects.

.DESCRIPTION
    Copies the repository's Directory.Build.targets and build/NCode.Jose.Boundary.targets into a temporary folder and
    writes SDK-less projects, and C# sources for them, that set the properties and items of each case and import the
    copy. A project without an SDK needs no restore, so the check runs no build of the repository: each case runs one
    guard's target on one project and asserts the exit code and, for a refusal, the ADR the target's message cites.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryTargets = Join-Path $PSScriptRoot '..' '..' 'Directory.Build.targets'
$boundaryTargets = Join-Path $PSScriptRoot '..' 'NCode.Jose.Boundary.targets'
$fixtureRoot = Join-Path ([System.IO.Path]::GetTempPath()) "identity-build-guards-$([guid]::NewGuid().ToString('N'))"
$testCount = 0
$projectCount = 0
$sourceCount = 0

# Writes a project that sets the given lines and then imports the copied targets, which sit two folders above it.
function New-GuardProject([string]$Folder, [string[]]$Lines, [string]$ProjectName, [string]$ProjectFolder = 'Guard') {
    $directory = Join-Path $fixtureRoot $Folder $ProjectFolder
    $null = [System.IO.Directory]::CreateDirectory($directory)
    if ($ProjectName -eq '') {
        $script:projectCount++
        $ProjectName = "Case$($script:projectCount)"
    }
    $path = Join-Path $directory "$ProjectName.proj"
    $body = ($Lines | ForEach-Object { "  $_`n" }) -join ''
    [System.IO.File]::WriteAllText($path, "<Project>`n$body  <Import Project=`"..\..\Directory.Build.targets`" />`n</Project>`n")
    return $path
}

# A child process, so the project's errors stay in it. A wrapped error is joined onto one line.
function Invoke-Guard([string]$Path, [string]$Target) {
    $output = & dotnet msbuild $Path "-t:$Target" -nologo -v:q 2>&1 | Out-String
    return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = ($output -replace '\r?\n\s*', ' ').Trim() }
}

function Pass([string]$Name) {
    $script:testCount++
    Write-Host "PASS: $Name"
}

function Assert-Passes([string]$Name, [string]$Target, [string]$Folder, [string[]]$Lines, [string]$ProjectName = '') {
    $path = New-GuardProject $Folder $Lines $ProjectName
    $run = Invoke-Guard $path $Target
    if ($run.ExitCode -ne 0) {
        throw "Test '$Name' expected $Target to pass, got exit code $($run.ExitCode): $($run.Output)"
    }
    Pass $Name
}

function Assert-Refuses([string]$Name, [string]$Target, [string]$Folder, [string[]]$Lines, [string]$Adr, [string]$ProjectFolder = 'Guard', [string]$ProjectName = '') {
    $path = New-GuardProject $Folder $Lines $ProjectName $ProjectFolder
    $run = Invoke-Guard $path $Target
    if ($run.ExitCode -eq 0 -or -not $run.Output.Contains($Adr, [StringComparison]::Ordinal)) {
        throw "Test '$Name' expected $Target to refuse with $Adr, got exit code $($run.ExitCode): $($run.Output)"
    }
    Pass $Name
}

# Writes a C# source file with the given text and returns the item that compiles it.
function New-GuardSource([string]$Text) {
    $directory = Join-Path $fixtureRoot 'sources'
    $null = [System.IO.Directory]::CreateDirectory($directory)
    $script:sourceCount++
    $path = Join-Path $directory "Source$($script:sourceCount).cs"
    [System.IO.File]::WriteAllText($path, $Text)
    return "<ItemGroup><Compile Include=`"$path`" /></ItemGroup>"
}

try {
    $null = [System.IO.Directory]::CreateDirectory($fixtureRoot)
    Copy-Item -LiteralPath $repositoryTargets -Destination (Join-Path $fixtureRoot 'Directory.Build.targets')
    $null = [System.IO.Directory]::CreateDirectory((Join-Path $fixtureRoot 'build'))
    Copy-Item -LiteralPath $boundaryTargets -Destination (Join-Path $fixtureRoot 'build' 'NCode.Jose.Boundary.targets')

    $openTelemetry = '<ItemGroup><ReferencePath Include="OpenTelemetry.dll" NuGetPackageId="OpenTelemetry" /></ItemGroup>'
    $target = 'RejectOpenTelemetryOutsideItsPackage'
    Assert-Refuses 'a src project that references OpenTelemetry is refused' $target 'src' @($openTelemetry) 'ADR-1197'
    Assert-Passes 'the OpenTelemetry package may reference OpenTelemetry' $target 'src' @($openTelemetry) 'NCode.Identity.AspNetCore.OpenTelemetry'
    Assert-Passes 'a tests project may reference OpenTelemetry' $target 'tests' @('<PropertyGroup><IsPackable>false</IsPackable></PropertyGroup>', $openTelemetry)
    Assert-Passes 'a src project without OpenTelemetry passes' $target 'src' @()

    $analyzer = '<ItemGroup><Analyzer Include="x.dll" NuGetPackageId="Microsoft.Extensions.Telemetry.Abstractions" /></ItemGroup>'
    $disable = '<PropertyGroup><DisableMicrosoftExtensionsLoggingSourceGenerator>true</DisableMicrosoftExtensionsLoggingSourceGenerator></PropertyGroup>'
    $target = 'RejectLoggingGeneratorReplacement'
    Assert-Refuses 'a src project with the telemetry analyzer is refused' $target 'src' @($analyzer) 'ADR-1385'
    Assert-Refuses 'a src project that disables the logging generator is refused' $target 'src' @($disable) 'ADR-1385'
    Assert-Passes 'a src project that keeps the logging generator passes' $target 'src' @()
    Assert-Passes 'a tests project may carry the telemetry analyzer' $target 'tests' @('<PropertyGroup><IsPackable>false</IsPackable></PropertyGroup>', $analyzer)

    $net10 = '<PropertyGroup><TargetFrameworkIdentifier>.NETCoreApp</TargetFrameworkIdentifier><TargetFrameworkVersion>v10.0</TargetFrameworkVersion></PropertyGroup>'
    $diAbstractions11 = '<ItemGroup><ReferencePath Include="x.dll" NuGetPackageId="Microsoft.Extensions.DependencyInjection.Abstractions" NuGetPackageVersion="11.0.0" /></ItemGroup>'
    $systemTextJson11 = '<ItemGroup><ReferencePath Include="y.dll" NuGetPackageId="System.Text.Json" NuGetPackageVersion="11.0.0" /></ItemGroup>'
    $target = 'RequireRuntimeBand'
    Assert-Refuses 'a src project on a band package of another major is refused' $target 'src' @($net10, $diAbstractions11) 'ADR-1519'
    Assert-Refuses 'a src project on System.Text.Json of another major is refused' $target 'src' @($net10, $systemTextJson11) 'ADR-1519'
    Assert-Passes 'a src project on the band passes' $target 'src' @($net10, '<ItemGroup><ReferencePath Include="x.dll" NuGetPackageId="Microsoft.Extensions.DependencyInjection.Abstractions" NuGetPackageVersion="10.0.15" /></ItemGroup>')
    Assert-Passes 'a dotnet/extensions package keeps its own minor' $target 'src' @($net10, '<ItemGroup><ReferencePath Include="x.dll" NuGetPackageId="Microsoft.Extensions.TimeProvider.Testing" NuGetPackageVersion="10.11.0" /></ItemGroup>')
    Assert-Passes 'a package outside the band may be of another major' $target 'src' @($net10, '<ItemGroup><ReferencePath Include="x.dll" NuGetPackageId="NCode.PropertyBag" NuGetPackageVersion="11.0.0" /></ItemGroup>')
    Assert-Passes 'a reference that is no package passes' $target 'src' @($net10, '<ItemGroup><ReferencePath Include="x.dll" /></ItemGroup>')
    Assert-Passes 'a project that is not .NETCoreApp passes' $target 'src' @('<PropertyGroup><TargetFrameworkIdentifier>.NETStandard</TargetFrameworkIdentifier><TargetFrameworkVersion>v2.0</TargetFrameworkVersion></PropertyGroup>', $diAbstractions11)

    $publicAnnotations = '<ItemGroup><PackageReference Include="JetBrains.Annotations" /></ItemGroup>'
    $privateAnnotations = '<ItemGroup><PackageReference Include="JetBrains.Annotations" PrivateAssets="All" /></ItemGroup>'
    $target = 'RequirePrivateJetBrainsAnnotations'
    Assert-Refuses 'a src project that references JetBrains.Annotations without PrivateAssets is refused' $target 'src' @($publicAnnotations) 'ADR-1547'
    Assert-Passes 'a src project that references JetBrains.Annotations privately passes' $target 'src' @($privateAnnotations)
    Assert-Passes 'a tests project may reference JetBrains.Annotations without PrivateAssets' $target 'tests' @('<PropertyGroup><IsPackable>false</IsPackable></PropertyGroup>', $publicAnnotations)

    $notPackable = '<PropertyGroup><IsPackable>false</IsPackable></PropertyGroup>'
    $source = '<ItemGroup><Compile Include="Guard.cs" /></ItemGroup>'
    $intermediate = '<PropertyGroup><BaseIntermediateOutputPath>obj\</BaseIntermediateOutputPath></PropertyGroup>'
    $generated = '<ItemGroup><Compile Include="obj\Generated.cs" /></ItemGroup>'
    $target = 'RequirePackingFollowsFolder'
    # Every src project of the cases below has a readme, apart from the one in its own folder that has none.
    $null = [System.IO.Directory]::CreateDirectory((Join-Path $fixtureRoot 'src' 'Guard'))
    [System.IO.File]::WriteAllText((Join-Path $fixtureRoot 'src' 'Guard' 'README.md'), "# Guard`n")
    Assert-Refuses 'a src project that does not pack is refused' $target 'src' @($notPackable, $source) 'ADR-1501'
    Assert-Refuses 'a tests project that leaves packing unset is refused' $target 'tests' @() 'ADR-1501'
    Assert-Refuses 'a src project without a README.md is refused' $target 'src' @($source) 'add README.md beside the project file (ADR-1501)' 'NoReadme'
    Assert-Refuses 'a src project without code of its own is refused' $target 'src' @() 'every package carries code of its own: add the code'
    Assert-Refuses 'a src project whose only code is generated under obj is refused' $target 'src' @($intermediate, $generated) 'every package carries code of its own: add the code'
    Assert-Passes 'a src project that leaves packing unset passes' $target 'src' @($source)
    Assert-Passes 'a src project with code beside generated code passes' $target 'src' @($intermediate, $generated, $source)
    Assert-Passes 'a tests project that does not pack passes' $target 'tests' @($notPackable)

    $settings = '<ItemGroup><ProjectReference Include="..\NCode.Identity.Settings\NCode.Identity.Settings.csproj" /></ItemGroup>'
    $aspNetCore = '<ItemGroup><PackageReference Include="Microsoft.AspNetCore.Http.Abstractions" /></ItemGroup>'
    $sharedFramework = '<ItemGroup><FrameworkReference Include="Microsoft.AspNetCore.App" /></ItemGroup>'
    $kmsSdk = '<ItemGroup><PackageReference Include="AWSSDK.KeyManagementService" /></ItemGroup>'
    $productReferences = '<ItemGroup><ProjectReference Include="..\NCode.Jose.Abstractions\NCode.Jose.Abstractions.csproj" /><ProjectReference Include="..\..\analyzers\NCode.Identity.Analyzers\NCode.Identity.Analyzers.csproj" PrivateAssets="all" /></ItemGroup>'
    $registrationContracts = '<ItemGroup><ProjectReference Include="..\NCode.Identity.Registration\NCode.Identity.Registration.csproj" /></ItemGroup>'
    $allowedPackages = '<ItemGroup><PackageReference Include="NCode.Buffers" /><PackageReference Include="NCode.Registration" /><PackageReference Include="JetBrains.Annotations" PrivateAssets="All" /><FrameworkReference Include="Microsoft.NETCore.App" IsImplicitlyDefined="true" /></ItemGroup>'
    $testReferences = '<ItemGroup><ProjectReference Include="..\..\src\NCode.Jose\NCode.Jose.csproj" /><PackageReference Include="Moq" /></ItemGroup>'
    $target = 'RequireNCodeJoseBoundary'
    Assert-Refuses 'a product package that references an NCode.Identity project is refused' $target 'src' @($settings) 'ADR-1544' 'Guard' 'NCode.Jose'
    Assert-Refuses 'a product package that references NCode.Identity.Registration is refused' $target 'src' @($registrationContracts) 'ADR-1544' 'Guard' 'NCode.Jose.Secrets.Abstractions'
    Assert-Refuses 'a product test project that references an NCode.Identity project is refused' $target 'tests' @($settings) 'ADR-1544' 'Guard' 'NCode.Jose.Tests'
    Assert-Refuses 'the product benchmark project that references an NCode.Identity project is refused' $target 'benchmarks' @($settings) 'ADR-1544' 'Guard' 'NCode.Jose.EdDsa.Benchmarks'
    Assert-Refuses 'a product package that references an ASP.NET Core package is refused' $target 'src' @($aspNetCore) 'ADR-1544' 'Guard' 'NCode.Jwt'
    Assert-Refuses 'a product package that references a shared framework is refused' $target 'src' @($sharedFramework) 'ADR-1544' 'Guard' 'NCode.Jwt'
    Assert-Refuses 'a service SDK outside its provider package is refused' $target 'src' @($kmsSdk) 'ADR-1544' 'Guard' 'NCode.Jose.Secrets'
    Assert-Passes 'a service SDK in its provider package passes' $target 'src' @($kmsSdk) 'NCode.Jose.Secrets.AwsKms'
    Assert-Passes 'a product package that references the product and allowed packages, the registration builder among them, passes' $target 'src' @($productReferences, $allowedPackages) 'NCode.Jose'
    Assert-Passes 'a product test project may reference any package' $target 'tests' @($testReferences) 'NCode.Jose.Tests'
    Assert-Passes 'a project outside the product may reference NCode.Identity projects and ASP.NET Core' $target 'src' @($settings, $sharedFramework) 'NCode.Identity.OpenId.Core'

    $identityNamespace = New-GuardSource "namespace NCode.Identity.Json;`n"
    $prefixOnly = New-GuardSource "namespace NCode.JoseExtras;`n"
    $jsonNamespace = New-GuardSource "namespace NCode.Jose.Json;`n"
    $keysNamespace = New-GuardSource "namespace NCode.Jose.Secrets.Keys;`n"
    $blockNamespace = New-GuardSource "namespace NCode.Jose.Tests.Algorithms`n{`n}`n"
    $identityRoot = '<PropertyGroup><RootNamespace>NCode.Identity.Json</RootNamespace></PropertyGroup>'
    $secretsRoot = '<PropertyGroup><RootNamespace>NCode.Jose.Secrets</RootNamespace></PropertyGroup>'
    $target = 'RequireNCodeJoseNamespaces'
    Assert-Refuses 'a product package that declares an NCode.Identity namespace is refused' $target 'src' @($identityNamespace) 'ADR-1538' 'Guard' 'NCode.Jose.Json'
    Assert-Refuses 'a namespace that only begins with the package ID''s text is refused' $target 'src' @($prefixOnly) 'ADR-1538' 'Guard' 'NCode.Jose'
    Assert-Refuses 'a product package whose root namespace is outside its package ID is refused' $target 'src' @($identityRoot, $jsonNamespace) 'ADR-1538' 'Guard' 'NCode.Jose.Json'
    Assert-Passes 'an abstractions package declares namespaces under its ID without .Abstractions' $target 'src' @($secretsRoot, $keysNamespace) 'NCode.Jose.Secrets.Abstractions'
    Assert-Passes 'a product test project declares block namespaces under its package ID' $target 'tests' @($blockNamespace) 'NCode.Jose.Tests'
    Assert-Passes 'a project outside the product keeps its NCode.Identity namespace' $target 'src' @($identityNamespace) 'NCode.Identity.Json'
}
finally {
    if (Test-Path -LiteralPath $fixtureRoot) {
        Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
    }
}

Write-Host "Build guards: $testCount tests passed."
