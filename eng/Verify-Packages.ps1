<#
.SYNOPSIS
Packs the seven packages, inspects them, and consumes them from a throwaway project.

.DESCRIPTION
Verifies the publishable surface of this repository:

1. `dotnet pack` produces the seven packages and their symbol packages.
2. Every package carries the five target-framework assets, the license, the icon and the expected
   dependency floor (`OpenGaussConnector` uses the same version, resolved as a minimum).
3. Throwaway consumers restore from the produced folder only: a netstandard2.0 and a netstandard2.1
   library prove the standard assets resolve, and net8.0/net9.0/net10.0 console apps build and run
   against all seven packages.

When OPENGAUSS_TEST_DB is set, the consumer runs additionally open a live connection on each of
the five assets and execute scalar queries (netstandard2.0 on .NET Framework 4.8, netstandard2.1
loaded directly on net10.0, and net8.0/net9.0/net10.0 with the modern data source and DI path).

Nothing is left in the repository; the consumers live in a temporary directory.

.PARAMETER Configuration
Build configuration; Release by default.

.PARAMETER PackagesDirectory
Where packages are written and consumed from; defaults to artifacts/packages.

.PARAMETER SkipConsumers
Only pack and inspect, without building or running the consumer projects.

.EXAMPLE
./eng/Verify-Packages.ps1
#>
[CmdletBinding()]
param(
    [string] $Configuration = 'Release',
    [string] $PackagesDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'artifacts/packages'),
    [switch] $SkipConsumers
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
[xml] $buildProperties = Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw
$version = ((@($buildProperties.Project.PropertyGroup.Version) | Where-Object { $_ }) -join '').Trim()
if ([string]::IsNullOrWhiteSpace($version)) { throw 'Directory.Build.props does not define <Version>.' }
$numericVersionParts = @((($version -split '-', 2)[0]).Split('.') + '0', '0', '0', '0')
$expectedAssemblyVersion = ($numericVersionParts[0..3]) -join '.'
$targetFrameworks = @('netstandard2.0', 'netstandard2.1', 'net8.0', 'net9.0', 'net10.0')
$extensionPackages = @(
    'OpenGaussConnector.DependencyInjection',
    'OpenGaussConnector.GeoJSON',
    'OpenGaussConnector.Json.NET',
    'OpenGaussConnector.NetTopologySuite',
    'OpenGaussConnector.NodaTime',
    'OpenGaussConnector.OpenTelemetry'
)
$packages = @('OpenGaussConnector') + $extensionPackages
$failures = @()

function Fail([string] $message) { $script:failures += $message }

Write-Host '==> pack' -ForegroundColor Cyan
if (Test-Path $PackagesDirectory) { Remove-Item $PackagesDirectory -Recurse -Force }
& dotnet pack (Join-Path $root 'OpenGaussConnector.slnx') -c $Configuration -o $PackagesDirectory --nologo
if ($LASTEXITCODE -ne 0) { throw 'dotnet pack failed' }

$work = Join-Path ([System.IO.Path]::GetTempPath()) ('opengauss-connector-verify-' + [guid]::NewGuid().ToString('N'))

try {
    Write-Host '==> inspect' -ForegroundColor Cyan
    foreach ($id in $packages) {
        $nupkg = Join-Path $PackagesDirectory "$id.$version.nupkg"
        $snupkg = Join-Path $PackagesDirectory "$id.$version.snupkg"
        if (-not (Test-Path $nupkg)) { Fail "${id}: package missing"; continue }
        if (-not (Test-Path $snupkg)) { Fail "${id}: symbol package missing" }

        $extract = Join-Path $work $id
        Expand-Archive $nupkg -DestinationPath $extract
        $nuspec = [xml](Get-Content (Get-ChildItem $extract -Filter *.nuspec).FullName -Raw)
        $metadata = $nuspec.package.metadata

        if ($metadata.id -ne $id) { Fail "${id}: nuspec id is $($metadata.id)" }
        if ($metadata.version -ne $version) { Fail "${id}: nuspec version is $($metadata.version)" }
        if ($metadata.license.InnerText -ne 'MulanPSL-2.0') { Fail "${id}: license is $($metadata.license.InnerText)" }
        if (-not $metadata.authors -or $metadata.authors -match 'Microestc') { Fail "${id}: authors are $($metadata.authors)" }
        if ($metadata.icon -and -not (Test-Path (Join-Path $extract $metadata.icon))) { Fail "${id}: icon $($metadata.icon) missing from package" }
        if (-not $metadata.readme) { Fail "${id}: nuspec declares no readme" }
        elseif (-not (Test-Path (Join-Path $extract $metadata.readme))) { Fail "${id}: readme $($metadata.readme) missing from package" }

        foreach ($tfm in $targetFrameworks) {
            $assembly = Join-Path $extract "lib/$tfm/$id.dll"
            if (-not (Test-Path $assembly)) { Fail "${id}: lib/$tfm/$id.dll missing" }
            if (-not (Test-Path (Join-Path $extract "lib/$tfm/$id.xml"))) { Fail "${id}: lib/$tfm/$id.xml missing" }
        }

        foreach ($group in $metadata.dependencies.group) {
            $tfm = $group.targetFramework
            $dependency = @($group.dependency) | Where-Object { $_.id -eq 'OpenGaussConnector' }
            if ($id -eq 'OpenGaussConnector') {
                if ($dependency) { Fail "${id}: must not depend on itself ($tfm)" }
            }
            elseif (-not $dependency) {
                Fail "${id}: no OpenGaussConnector dependency for $tfm"
            }
            elseif ($dependency.version -ne $version) {
                Fail "${id}: OpenGaussConnector floor is $($dependency.version) for $tfm, expected $version"
            }
        }

        # The core package only supplements the BCL for the standard targets; the modern ones carry nothing.
        # Extensions always depend on the core package, but must never drag in BCL supplements themselves.
        $groups = @($metadata.dependencies.group)
        if ($id -eq 'OpenGaussConnector') {
            foreach ($group in $groups) {
                $isStandard = $group.targetFramework -match 'Standard'
                $groupDependencies = @($group.dependency | Where-Object { $_ })
                if ($isStandard -and -not $groupDependencies.Count) { Fail "${id}: standard group $($group.targetFramework) has no dependencies" }
                if (-not $isStandard -and $groupDependencies.Count) { Fail "${id}: modern group $($group.targetFramework) carries dependencies" }
            }
        }
        else {
            foreach ($group in $groups) {
                $supplements = @($group.dependency | Where-Object { $_ -and ($_.id -like 'System.*' -or $_.id -eq 'Microsoft.Bcl.HashCode') })
                if ($supplements.Count) { Fail "${id}: BCL supplement in $($group.targetFramework)" }
            }
        }

        if (Test-Path $snupkg) {
            $symbols = Join-Path $work "$id-symbols"
            Expand-Archive $snupkg -DestinationPath $symbols
            foreach ($tfm in $targetFrameworks) {
                if (-not (Test-Path (Join-Path $symbols "lib/$tfm/$id.pdb"))) { Fail "${id}: no symbol for $tfm" }
            }
        }

        Write-Host "  ok: $id"
    }

    if (-not $SkipConsumers) {
        Write-Host '==> consume' -ForegroundColor Cyan
        $feed = $PackagesDirectory
        # An isolated package cache proves the consumers resolve this run's packages, not a cached copy.
        # One nuget.config at the work root is inherited by every consumer project below it.
        $cache = Join-Path $work 'packages'
        @"
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="$feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
"@ | Set-Content (Join-Path $work 'nuget.config')

        function Get-AssetPath([string] $projectDirectory, [string] $packageId) {
            $assets = Get-Content (Join-Path $projectDirectory 'obj/project.assets.json') -Raw | ConvertFrom-Json
            $target = $assets.targets.PSObject.Properties | Select-Object -First 1
            $entry = $target.Value.PSObject.Properties | Where-Object { $_.Name -like "$packageId/*" } | Select-Object -First 1
            if (-not $entry) { return $null }
            $compile = $entry.Value.compile.PSObject.Properties | Select-Object -First 1
            return $compile.Name
        }

        foreach ($tfm in @('netstandard2.0', 'netstandard2.1')) {
            $project = Join-Path $work "consume-$tfm"
            New-Item -ItemType Directory -Force -Path $project | Out-Null
            @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>$tfm</TargetFramework>
    <Nullable>enable</Nullable>
    <LangVersion>latest</LangVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="OpenGaussConnector" Version="$version" />
  </ItemGroup>
</Project>
"@ | Set-Content (Join-Path $project 'consume.csproj')
            @'
using OpenGaussConnector;

namespace Consume
{
    public static class Probe
    {
        public static string Describe(string connectionString)
        {
            var builder = new OpenGaussConnectionStringBuilder(connectionString);
            using var connection = new OpenGaussConnection(builder.ConnectionString);
            return connection.State.ToString() + builder.Database;
        }
    }
}
'@ | Set-Content (Join-Path $project 'Probe.cs')

            & dotnet restore (Join-Path $project 'consume.csproj') --nologo --packages $cache
            if ($LASTEXITCODE -ne 0) { Fail "${tfm}: consumer restore failed"; continue }
            $asset = Get-AssetPath $project 'OpenGaussConnector'
            if ($asset -ne "lib/$tfm/OpenGaussConnector.dll") { Fail "${tfm}: resolved asset is $asset" ; continue }
            & dotnet build (Join-Path $project 'consume.csproj') -c $Configuration --no-restore --nologo
            if ($LASTEXITCODE -ne 0) { Fail "${tfm}: consumer build failed"; continue }
            Write-Host "  ok: $tfm ($asset)"
        }

        # The netstandard2.1 assets are neither the .NET Framework assets nor the modern assets. Load those
        # exact DLLs directly on the net10.0 host so their runtime behavior is exercised as well, and compare
        # the copied file hashes with the packaged assets to prove the modern assets were not substituted.
        $standard21Host = Join-Path $work 'run-netstandard21'
        New-Item -ItemType Directory -Force -Path $standard21Host | Out-Null
        $ns21References = ($packages | ForEach-Object {
            $dll = Join-Path $work "$_/lib/netstandard2.1/$_.dll"
            "    <Reference Include=`"$_`"><HintPath>$dll</HintPath></Reference>"
        }) -join "`n"
        @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <Nullable>enable</Nullable>
    <LangVersion>latest</LangVersion>
  </PropertyGroup>
  <ItemGroup>
$ns21References
    <PackageReference Include="Microsoft.Extensions.DependencyInjection" Version="10.0.0" />
    <PackageReference Include="OpenTelemetry" Version="1.20.1" />
    <PackageReference Include="GeoJSON.Net" Version="1.4.1" />
    <PackageReference Include="Newtonsoft.Json" Version="13.0.4" />
    <PackageReference Include="NetTopologySuite.IO.PostGIS" Version="2.1.0" />
    <PackageReference Include="NodaTime" Version="3.3.7" />
  </ItemGroup>
</Project>
"@ | Set-Content (Join-Path $standard21Host 'run-netstandard21.csproj')
        @'
using System;
using System.Data;
using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;
using OpenGaussConnector;
using OpenTelemetry;
using OpenTelemetry.Trace;

var connectionString = "Host=127.0.0.1;Port=5432;Database=probe;Username=u;Password=p";
var csb = new OpenGaussConnectionStringBuilder(connectionString);
using var connection = new OpenGaussConnection(csb.ConnectionString);
if (connection.State != ConnectionState.Closed)
    throw new Exception("connection must be closed");
if (connection.Database != "probe")
    throw new Exception("database was " + connection.Database);
if (OpenGaussFactory.Instance.GetType() != typeof(OpenGaussFactory))
    throw new Exception("factory type mismatch");
using var provider = new ServiceCollection()
    .AddOpenGaussConnection(connectionString)
    .BuildServiceProvider();
if (provider.GetRequiredService<DbConnection>() is not OpenGaussConnection)
    throw new Exception("DI did not resolve the connection alias");
OpenGaussConnection.GlobalTypeMapper
    .UseNodaTime()
    .UseGeoJson()
    .UseNetTopologySuite()
    .UseJsonNet();
using var tracerProvider = Sdk.CreateTracerProviderBuilder().AddOpenGauss().Build();
if (tracerProvider is null)
    throw new Exception("OpenTelemetry plugin did not build a provider");

var liveConnectionString = Environment.GetEnvironmentVariable("OPENGAUSS_TEST_DB");
if (!string.IsNullOrWhiteSpace(liveConnectionString))
{
    using var liveConnection = new OpenGaussConnection(liveConnectionString);
    liveConnection.Open();
    using var liveCommand = new OpenGaussCommand("SELECT 42", liveConnection);
    var liveValue = liveCommand.ExecuteScalar();
    if (Convert.ToInt32(liveValue) != 42)
        throw new Exception("netstandard2.1 live query returned " + liveValue);
    Console.WriteLine("netstandard2.1 live asset ok");
}
Console.WriteLine("netstandard2.1 asset ok");
'@ | Set-Content (Join-Path $standard21Host 'Program.cs')
        & dotnet build (Join-Path $standard21Host 'run-netstandard21.csproj') -c $Configuration --nologo
        if ($LASTEXITCODE -ne 0) { Fail 'netstandard2.1 host: build failed' }
        else {
            & dotnet (Join-Path $standard21Host "bin/$Configuration/net10.0/run-netstandard21.dll")
            if ($LASTEXITCODE -ne 0) { Fail 'netstandard2.1 host: run failed' }
            else {
                $mismatch = $packages | Where-Object {
                    $source = Join-Path $work "$_/lib/netstandard2.1/$_.dll"
                    $copied = Join-Path $standard21Host "bin/$Configuration/net10.0/$_.dll"
                    -not (Test-Path $copied) -or (Get-FileHash $copied).Hash -ne (Get-FileHash $source).Hash
                }
                if ($mismatch) {
                    Fail "netstandard2.1 host: did not run the netstandard2.1 assets: $($mismatch -join ', ')"
                }
                else {
                    Write-Host '  ok: netstandard2.1 assets on a net10.0 host'
                }
            }
        }

        foreach ($tfm in @('net8.0', 'net9.0', 'net10.0')) {
            $project = Join-Path $work "run-$tfm"
            New-Item -ItemType Directory -Force -Path $project | Out-Null
            $references = ($packages | ForEach-Object { "    <PackageReference Include=`"$_`" Version=`"$version`" />" }) -join "`n"
            @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>$tfm</TargetFramework>
    <OutputType>Exe</OutputType>
    <Nullable>enable</Nullable>
    <LangVersion>latest</LangVersion>
  </PropertyGroup>
  <ItemGroup>
$references
    <PackageReference Include="Microsoft.Extensions.DependencyInjection" Version="$(if ($tfm -eq 'net8.0') { '8.0.0' } elseif ($tfm -eq 'net9.0') { '9.0.0' } else { '10.0.0' })" />
    <PackageReference Include="OpenTelemetry" Version="1.20.1" />
  </ItemGroup>
</Project>
"@ | Set-Content (Join-Path $project 'consume.csproj')
            $program = @'
using System;
using System.Data.Common;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using OpenGaussConnector;
using OpenGaussConnector.TypeMapping;
using OpenTelemetry;
using OpenTelemetry.Trace;

var connectionString = "Host=127.0.0.1;Port=5432;Database=driver_probe;Username=probe;Password=secret";

DbProviderFactories.RegisterFactory("OpenGaussConnector", OpenGaussFactory.Instance!);
var factory = DbProviderFactories.GetFactory("OpenGaussConnector");
if (factory.GetType() != typeof(OpenGaussFactory))
    throw new Exception("DbProviderFactories did not resolve OpenGaussFactory");

var builder = new OpenGaussConnectionStringBuilder(connectionString);
if (builder.Database != "driver_probe")
    throw new Exception("connection string builder lost the database");

using var pooled = new OpenGaussConnection(builder.ConnectionString);
if (pooled.State != System.Data.ConnectionState.Closed)
    throw new Exception("a new connection must be closed");

// Data source
using var dataSource = new OpenGaussDataSourceBuilder(connectionString).Build();
using var fromDataSource = dataSource.CreateConnection();
if (fromDataSource.ConnectionString.Contains("secret"))
    throw new Exception("data source connection string must not expose the password");
using var dataSourceConnection = (OpenGaussConnection)dataSource.CreateConnection();
if (dataSourceConnection.ConnectionString.Contains("secret"))
    throw new Exception("connection string of a data source connection must not expose the password");
using (var command = new OpenGaussCommand("SELECT 1", dataSourceConnection))
    if (command.CommandText != "SELECT 1")
        throw new Exception("connection did not accept the command text");
using (var dataSourceCommand = dataSource.CreateCommand("SELECT 1"))
{
    if (dataSourceCommand is not OpenGaussCommand || dataSourceCommand.CommandText != "SELECT 1" || dataSourceCommand.Connection is not null)
        throw new Exception("data source did not create a command with a managed connection");
}
using (var dataSourceBatch = dataSource.CreateBatch())
    if (dataSourceBatch is not OpenGaussBatch openGaussBatch || openGaussBatch.BatchCommands.Count != 0 || openGaussBatch.Connection is not null)
        throw new Exception("data source did not create an empty batch with a managed connection");

// Dependency injection
using var provider = new ServiceCollection()
    .AddOpenGaussDataSource(connectionString)
    .AddOpenGaussConnection(connectionString)
    .BuildServiceProvider();
if (provider.GetRequiredService<DbDataSource>() is not OpenGaussDataSource)
    throw new Exception("DI did not resolve the data source alias");
if (provider.GetRequiredService<DbConnection>() is not OpenGaussConnection)
    throw new Exception("DI did not resolve the connection alias");

// Extensions
OpenGaussConnection.GlobalTypeMapper
    .UseNodaTime()
    .UseGeoJson()
    .UseNetTopologySuite()
    .UseJsonNet();

using var tracerProvider = Sdk.CreateTracerProviderBuilder().AddOpenGauss().Build();
if (tracerProvider is null)
    throw new Exception("OpenTelemetry plugin did not build a provider");

var targetFramework = args.Length > 0 ? args[0] : throw new Exception("expected the target framework as the first argument");
var providerAssemblies = AppDomain.CurrentDomain.GetAssemblies()
    .Where(a => a.GetName().Name!.StartsWith("OpenGaussConnector", StringComparison.Ordinal))
    .ToArray();
if (providerAssemblies.Length != 7)
    throw new Exception($"expected 7 provider assemblies, loaded {providerAssemblies.Length}");
foreach (var assembly in providerAssemblies)
{
    var name = assembly.GetName();
    if (name.Version!.ToString() != "__EXPECTED_ASSEMBLY_VERSION__")
        throw new Exception($"{name.Name} has version {name.Version}");
    if (!assembly.Location.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase))
        throw new Exception($"{name.Name} was loaded from {assembly.Location}");
}

var liveConnectionString = Environment.GetEnvironmentVariable("OPENGAUSS_TEST_DB");
if (!string.IsNullOrWhiteSpace(liveConnectionString))
{
    using var liveDataSource = new OpenGaussDataSourceBuilder(liveConnectionString).Build();
    using var liveDataSourceCommand = (OpenGaussCommand)liveDataSource.CreateCommand("SELECT 42");
    if (Convert.ToInt32(await liveDataSourceCommand.ExecuteScalarAsync()) != 42)
        throw new Exception("live data source command query failed");
    await using var liveConnection = liveDataSource.CreateConnection();
    await liveConnection.OpenAsync();
    using var liveCommand = new OpenGaussCommand("SELECT 42", (OpenGaussConnection)liveConnection);
    var liveValue = await liveCommand.ExecuteScalarAsync();
    if (Convert.ToInt32(liveValue) != 42)
        throw new Exception("live data source query returned " + liveValue);

    using var liveProvider = new ServiceCollection().AddOpenGaussDataSource(liveConnectionString).BuildServiceProvider();
    var liveDiDataSource = liveProvider.GetRequiredService<OpenGaussDataSource>();
    await using var liveDiConnection = liveDiDataSource.CreateConnection();
    await liveDiConnection.OpenAsync();
    using var liveDiCommand = new OpenGaussCommand("SELECT current_database()", (OpenGaussConnection)liveDiConnection);
    if (await liveDiCommand.ExecuteScalarAsync() is not string database || database.Length == 0)
        throw new Exception("live DI query did not return a database name");
}

Console.WriteLine($"consumer ok ({targetFramework}): " + string.Join(", ",
    new[] { "core", "data source", "di", "extensions", "tracing" }) + " · " + string.Join(", ", providerAssemblies.Select(a => a.GetName().Name)));
'@
            $program = $program.Replace('__EXPECTED_ASSEMBLY_VERSION__', $expectedAssemblyVersion)
            Set-Content (Join-Path $project 'Program.cs') $program

            & dotnet restore (Join-Path $project 'consume.csproj') --nologo --packages $cache
            if ($LASTEXITCODE -ne 0) { Fail "${tfm}: consumer restore failed"; continue }
            foreach ($id in $packages) {
                $asset = Get-AssetPath $project $id
                if ($asset -ne "lib/$tfm/$id.dll") { Fail "${tfm}: $id resolved to $asset" }
            }
            & dotnet build (Join-Path $project 'consume.csproj') -c $Configuration --no-restore --nologo
            if ($LASTEXITCODE -ne 0) { Fail "${tfm}: consumer build failed"; continue }
            & dotnet (Join-Path $project "bin/$Configuration/$tfm/consume.dll") $tfm
            if ($LASTEXITCODE -ne 0) { Fail "${tfm}: consumer run failed"; continue }
            Write-Host "  ok: $tfm"
        }

        # A class library compiled against the netstandard2.0 asset must still bind on a modern host for the
        # APIs that do not involve the DbBatch shim; batch calls from such a library are the recorded
        # limitation described in docs/opengauss-connector-progress.md.
        $library = Join-Path $work 'standard-library'
        New-Item -ItemType Directory -Force -Path $library | Out-Null
        @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.0</TargetFramework>
    <LangVersion>latest</LangVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="OpenGaussConnector" Version="$version" />
  </ItemGroup>
</Project>
"@ | Set-Content (Join-Path $library 'standard-library.csproj')
        @'
using OpenGaussConnector;

namespace StandardLibrary
{
    public static class Probe
    {
        // Called from the modern host: no DbBatch shim type appears in this signature.
        public static string Describe(string connectionString)
        {
            var builder = new OpenGaussConnectionStringBuilder(connectionString);
            using (var connection = new OpenGaussConnection(builder.ConnectionString))
                return connection.State + ":" + builder.Database;
        }

        // Compiles against the netstandard asset, where batch types come from the provider's shim.
        // Not called from a modern host: see the migration note in docs/opengauss-connector-progress.md.
        public static int CountBatchCommands(string connectionString)
        {
            using (var connection = new OpenGaussConnection(connectionString))
            using (var batch = connection.CreateBatch())
            {
                batch.BatchCommands.Add(new OpenGaussBatchCommand("SELECT 1"));
                batch.BatchCommands.Add(new OpenGaussBatchCommand("SELECT 2"));
                return batch.BatchCommands.Count;
            }
        }
    }
}
'@ | Set-Content (Join-Path $library 'Probe.cs')
        & dotnet restore (Join-Path $library 'standard-library.csproj') --nologo --packages $cache
        if ($LASTEXITCODE -ne 0) { Fail 'standard-library: restore failed' }
        else {
            $asset = Get-AssetPath $library 'OpenGaussConnector'
            if ($asset -ne 'lib/netstandard2.0/OpenGaussConnector.dll') { Fail "standard-library: resolved asset is $asset" }
            & dotnet build (Join-Path $library 'standard-library.csproj') -c $Configuration --no-restore --nologo
            if ($LASTEXITCODE -ne 0) { Fail 'standard-library: build failed' }
            else {
                $modernHost = Join-Path $work 'batch-host'
                New-Item -ItemType Directory -Force -Path $modernHost | Out-Null
                @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <LangVersion>latest</LangVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="OpenGaussConnector" Version="$version" />
    <ProjectReference Include="../standard-library/standard-library.csproj" />
  </ItemGroup>
</Project>
"@ | Set-Content (Join-Path $modernHost 'batch-host.csproj')
                @'
using System;
using System.Data.Common;
using OpenGaussConnector;
using StandardLibrary;

var connectionString = "Host=127.0.0.1;Port=5432;Database=driver_probe;Username=probe;Password=secret";

// The modern host gets the framework DbBatch, while the library was compiled against the provider asset.
if (typeof(DbBatch).Assembly.GetName().Name != "System.Data.Common")
    throw new Exception("this host does not expose the framework DbBatch");

var fromLibrary = Probe.Describe(connectionString);
if (fromLibrary != "Closed:driver_probe")
    throw new Exception("standard library returned " + fromLibrary);

using var connection = new OpenGaussConnection(connectionString);
using var batch = connection.CreateBatch();
if (batch.GetType().BaseType != typeof(DbBatch))
    throw new Exception("modern asset batch does not derive from the framework DbBatch: " + batch.GetType().BaseType);

Console.WriteLine("standard library binding ok: " + fromLibrary + " · DbBatch=" + typeof(DbBatch).Assembly.GetName().Name);
'@ | Set-Content (Join-Path $modernHost 'Program.cs')
                & dotnet restore (Join-Path $modernHost 'batch-host.csproj') --nologo --packages $cache
                if ($LASTEXITCODE -ne 0) { Fail 'batch-host: restore failed' }
                else {
                    $asset = Get-AssetPath $modernHost 'OpenGaussConnector'
                    if ($asset -ne 'lib/net10.0/OpenGaussConnector.dll') { Fail "batch-host: resolved asset is $asset" }
                    & dotnet build (Join-Path $modernHost 'batch-host.csproj') -c $Configuration --no-restore --nologo
                    if ($LASTEXITCODE -ne 0) { Fail 'batch-host: build failed' }
                    else {
                        & dotnet (Join-Path $modernHost "bin/$Configuration/net10.0/batch-host.dll")
                        if ($LASTEXITCODE -ne 0) { Fail 'batch-host: run failed' }
                        else { Write-Host '  ok: standard library on a net10.0 host' }
                    }
                }
            }
        }

        # netstandard2.0 has to serve a .NET Framework host; .NET Framework 4.8 is the measured candidate.
        $frameworkHost = Join-Path $work 'net48'
        New-Item -ItemType Directory -Force -Path $frameworkHost | Out-Null
        @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net48</TargetFramework>
    <OutputType>Exe</OutputType>
    <LangVersion>latest</LangVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="OpenGaussConnector" Version="$version" />
  </ItemGroup>
</Project>
"@ | Set-Content (Join-Path $frameworkHost 'net48.csproj')
        @'
using System;
using OpenGaussConnector;

namespace Net48Probe
{
    internal static class Program
    {
        private static void Main()
        {
            var builder = new OpenGaussConnectionStringBuilder("Host=h;Port=5432;Database=d;Username=u;Password=p");
            using (var connection = new OpenGaussConnection(builder.ConnectionString))
            {
                if (connection.State.ToString() != "Closed")
                    throw new Exception("unexpected state " + connection.State);
            }

            if (OpenGaussFactory.Instance == null)
                throw new Exception("factory instance is null");

            var liveConnectionString = Environment.GetEnvironmentVariable("OPENGAUSS_TEST_DB");
            if (!string.IsNullOrWhiteSpace(liveConnectionString))
            {
                using (var connection = new OpenGaussConnection(liveConnectionString))
                {
                    connection.Open();
                    using (var command = new OpenGaussCommand("SELECT 42", connection))
                    {
                        var value = command.ExecuteScalar();
                        if (Convert.ToInt32(value) != 42)
                            throw new Exception("net48 live query returned " + value);
                    }
                }
                Console.WriteLine("net48 live asset ok");
            }

            Console.WriteLine("net48 consumer ok: " + builder.Database);
        }
    }
}
'@ | Set-Content (Join-Path $frameworkHost 'Program.cs')
        & dotnet restore (Join-Path $frameworkHost 'net48.csproj') --nologo --packages $cache
        if ($LASTEXITCODE -ne 0) { Fail 'net48: consumer restore failed' }
        else {
            $asset = Get-AssetPath $frameworkHost 'OpenGaussConnector'
            if ($asset -ne 'lib/netstandard2.0/OpenGaussConnector.dll') { Fail "net48: resolved asset is $asset" }
            & dotnet build (Join-Path $frameworkHost 'net48.csproj') -c $Configuration --no-restore --nologo
            if ($LASTEXITCODE -ne 0) { Fail 'net48: consumer build failed' }
            elseif (Test-Path 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\clr.dll') {
                & (Join-Path $frameworkHost "bin/$Configuration/net48/net48.exe")
                if ($LASTEXITCODE -ne 0) { Fail 'net48: consumer run failed' }
                else { Write-Host '  ok: net48 (netstandard2.0 asset)' }
            }
            else { Write-Host '  skip: net48 run (no .NET Framework runtime on this machine)' }
        }
    }
}
finally {
    if (Test-Path $work) { Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue }
}

Write-Host ''
if ($failures.Count) {
    foreach ($failure in $failures) { Write-Host "  FAIL $failure" -ForegroundColor Red }
    Write-Host "Package verification FAILED ($($failures.Count) problems)." -ForegroundColor Red
    exit 1
}

Write-Host "Package verification passed: $($packages.Count) packages, $($targetFrameworks.Count) assets each." -ForegroundColor Green
