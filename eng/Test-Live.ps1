<#
.SYNOPSIS
Runs every test suite that needs a live openGauss server.

.DESCRIPTION
The suites in this script create and drop databases, roles, tables and other objects, so point
OPENGAUSS_TEST_DB (or the legacy NPGSQL_TEST_DB) at a dedicated test instance only. The script builds
the solution once, runs the core, plugin (GeoJSON, NetTopologySuite, Json.NET), NodaTime and ADO.NET
specification suites on net8.0, net9.0 and net10.0, and writes TRX results under TestResults/Live.

The GeoJSON and NetTopologySuite cases require the PostGIS extension on the test server. A missing
connection string is reported before any build or test runs. Set OPENGAUSS_TEST_CA to the server's
CA certificate path to run the trusted-root VerifyCA/VerifyFull tests instead of skipping them.
The notification receive tests and the replication smoke tests also need enable_thread_pool=off on
port 5432; with the default thread-pool mode they are skipped. See docs/opengauss-connector-progress.md.

.PARAMETER Configuration
Build configuration; Release by default.

.EXAMPLE
$env:OPENGAUSS_TEST_DB = 'Host=127.0.0.1;Port=5432;Database=postgres;Username=tester;Password=...'
./eng/Test-Live.ps1
#>
[CmdletBinding()]
param(
    [string] $Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

$configured = [Environment]::GetEnvironmentVariable('OPENGAUSS_TEST_DB')
if ([string]::IsNullOrWhiteSpace($configured)) {
    $configured = [Environment]::GetEnvironmentVariable('NPGSQL_TEST_DB')
}
if ([string]::IsNullOrWhiteSpace($configured)) {
    throw 'No live openGauss test database is configured. Set OPENGAUSS_TEST_DB (or NPGSQL_TEST_DB) to a connection string for a dedicated test server.'
}

$suites = @(
    @{ Key = 'core'; Name = 'Core tests'; Project = 'tests/OpenGaussConnector.Tests/OpenGaussConnector.Tests.csproj' },
    @{ Key = 'plugins'; Name = 'Plugin tests (PostGIS required for GeoJSON and NetTopologySuite)'; Project = 'tests/OpenGaussConnector.PluginTests/OpenGaussConnector.PluginTests.csproj' },
    @{ Key = 'nodatime'; Name = 'NodaTime tests'; Project = 'tests/OpenGaussConnector.NodaTime.Tests/OpenGaussConnector.NodaTime.Tests.csproj' },
    @{ Key = 'spec'; Name = 'ADO.NET specification tests'; Project = 'tests/OpenGaussConnector.Specification.Tests/OpenGaussConnector.Specification.Tests.csproj' }
)
$frameworks = @('net8.0', 'net9.0', 'net10.0')

Write-Host '==> build' -ForegroundColor Cyan
& dotnet build (Join-Path $root 'OpenGaussConnector.slnx') -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) {
    throw 'dotnet build failed'
}

$results = Join-Path $root 'TestResults/Live'
$failed = @()

foreach ($suite in $suites) {
    foreach ($tfm in $frameworks) {
        Write-Host "==> $($suite.Name) ($tfm)" -ForegroundColor Cyan
        # dotnet test multi-targets in parallel, but these fixtures share deterministic database object
        # names in one schema; run each runtime separately so the live suites cannot collide.
        & dotnet test --project (Join-Path $root $suite.Project) -c $Configuration -f $tfm --no-build --nologo `
            --results-directory (Join-Path $results "$($suite.Key)-$tfm") `
            --report-xunit-trx --report-xunit-trx-filename "$($suite.Key)-$tfm.trx"
        if ($LASTEXITCODE -ne 0) {
            $failed += "$($suite.Name) ($tfm)"
        }
    }
}

Write-Host ''
if ($failed) {
    Write-Host "Live tests FAILED: $($failed -join ', ')" -ForegroundColor Red
    exit 1
}

Write-Host 'Live tests passed. Inspect TestResults/Live for the per-runtime TRX files.' -ForegroundColor Green
