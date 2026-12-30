<#
.SYNOPSIS
Runs every test that does not need a database server.

.DESCRIPTION
The suites that talk to a server (the upstream suite, the plugin tests, the NodaTime tests and the
ADO.NET specification tests) only run with OPENGAUSS_TEST_DB (or the legacy NPGSQL_TEST_DB) pointing at a
reachable instance. This script covers the rest, so a checkout can be verified without one:

- Dependency injection registration, lifetime, disposal and logging (24 tests)
- Extension registration, OpenTelemetry subscription/redaction and mapping tables (16 tests)
- Upstream fixtures that are pure in-memory: connection string builder, buffers, SQL parser, name
  translator, pgpass files and entries, the server version probe and settings, compatibility mode
  configuration/placeholder handling, parameter type mappings, and the test environment resolver (262 tests)

TRX results are written per project and target framework under artifacts/test-results. Each suite runs
against the net8.0, net9.0 and net10.0 asset/host pairs, so one run executes 906 test cases
(72 + 48 + 786). Every packaged asset group is separately validated by eng/Verify-Packages.ps1.

.PARAMETER Configuration
Build configuration; Release by default.

.PARAMETER NoBuild
Reuse the existing Release build output (restore/build first). CI builds the solution once, then tests.

.EXAMPLE
./eng/Test-Offline.ps1
#>
[CmdletBinding()]
param(
    [string] $Configuration = 'Release',
    [switch] $NoBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$resultsDirectory = Join-Path $root 'artifacts/test-results'
$null = New-Item -ItemType Directory -Path $resultsDirectory -Force

# Fixtures verified to need no server. Extend this list when a fixture stops touching the network.
$offlineClasses = @(
    'OpenGaussConnector.Tests.ConnectionStringBuilderTests',
    'OpenGaussConnector.Tests.PgPassEntryTests',
    'OpenGaussConnector.Tests.PgPassFileTests',
    'OpenGaussConnector.Tests.ReadBufferTests',
    'OpenGaussConnector.Tests.WriteBufferTests',
    'OpenGaussConnector.Tests.SnakeCaseNameTranslatorTests',
    'OpenGaussConnector.Tests.SqlQueryParserTests',
    'OpenGaussConnector.Tests.ServerVersionTests',
    'OpenGaussConnector.Tests.CompatibilityModeTests',
    'OpenGaussConnector.Tests.ParameterTypeMappingTests',
    'OpenGaussConnector.Tests.TestEnvironmentTests'
)

$suites = @(
    @{ Name = 'DependencyInjection.Tests'; Project = 'tests/OpenGaussConnector.DependencyInjection.Tests/OpenGaussConnector.DependencyInjection.Tests.csproj'; Filter = $null },
    @{ Name = 'Extensions.Tests'; Project = 'tests/OpenGaussConnector.Extensions.Tests/OpenGaussConnector.Extensions.Tests.csproj'; Filter = $null },
    @{ Name = 'Tests (offline fixtures)'; Project = 'tests/OpenGaussConnector.Tests/OpenGaussConnector.Tests.csproj'; Filter = $offlineClasses }
)

$failed = @()

foreach ($suite in $suites) {
    Write-Host "==> $($suite.Name)" -ForegroundColor Cyan
    $arguments = @('test', '--project', (Join-Path $root $suite.Project), '-c', $Configuration, '--nologo',
        # CI collects these; per-module layout keeps the target frameworks from overwriting each other.
        '--results-directory', $resultsDirectory, '--results-directory-layout', 'per-module',
        '--report-xunit-trx', '--report-xunit-trx-filename',
        ([IO.Path]::GetFileNameWithoutExtension($suite.Project) + '.trx'))
    if ($NoBuild) {
        $arguments += @('--no-build', '--no-restore')
    }
    if ($suite.Filter) {
        $arguments += @('--filter-class') + $suite.Filter
    }

    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) {
        $failed += $suite.Name
    }
}

Write-Host ''
if ($failed) {
    Write-Host "Offline tests FAILED: $($failed -join ', ')" -ForegroundColor Red
    exit 1
}

Write-Host 'Offline tests passed. Suites that need a server were skipped; set OPENGAUSS_TEST_DB to run them.' -ForegroundColor Green
