<#
.SYNOPSIS
Runs every test that does not need a database server.

.DESCRIPTION
The suites that talk to a server (the upstream NUnit suite, the plugin tests, the NodaTime tests and the
ADO.NET specification tests) only run with OPENGAUSS_TEST_DB (or the legacy NPGSQL_TEST_DB) pointing at a
reachable instance. This script covers the rest, so a checkout can be verified without one:

- Dependency injection registration, lifetime, disposal and logging (23 tests)
- Extension registration, OpenTelemetry subscription/redaction and mapping tables (16 tests)
- Upstream fixtures that are pure in-memory: connection string builder, buffers, SQL parser, name
  translator, pgpass files and entries, the server version probe and settings, compatibility mode
  configuration/placeholder handling, and the test environment resolver (247 tests)

Each suite runs against the net8.0, net9.0 and net10.0 asset/host pairs, so one run executes 861 test cases
(72 + 48 + 741). Every packaged asset group is separately validated by eng/Verify-Packages.ps1.

.PARAMETER Configuration
Build configuration; Release by default.

.EXAMPLE
./eng/Test-Offline.ps1
#>
[CmdletBinding()]
param(
    [string] $Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

# Fixtures verified to need no server. Extend this list when a fixture stops touching the network.
$offlineFilter = @(
    'FullyQualifiedName~ConnectionStringBuilderTests',
    'FullyQualifiedName~PgPassEntryTests',
    'FullyQualifiedName~PgPassFileTests',
    'FullyQualifiedName~ReadBufferTests',
    'FullyQualifiedName~WriteBufferTests',
    'FullyQualifiedName~SnakeCaseNameTranslatorTests',
    'FullyQualifiedName~SqlQueryParserTests',
    'FullyQualifiedName~ServerVersionTests',
    'FullyQualifiedName~CompatibilityModeTests',
    'FullyQualifiedName~TestEnvironmentTests'
) -join '|'

$suites = @(
    @{ Name = 'DependencyInjection.Tests'; Project = 'tests/OpenGaussConnector.DependencyInjection.Tests/OpenGaussConnector.DependencyInjection.Tests.csproj'; Filter = $null },
    @{ Name = 'Extensions.Tests'; Project = 'tests/OpenGaussConnector.Extensions.Tests/OpenGaussConnector.Extensions.Tests.csproj'; Filter = $null },
    @{ Name = 'Tests (offline fixtures)'; Project = 'tests/OpenGaussConnector.Tests/OpenGaussConnector.Tests.csproj'; Filter = $offlineFilter }
)

$failed = @()

foreach ($suite in $suites) {
    Write-Host "==> $($suite.Name)" -ForegroundColor Cyan
    $arguments = @('test', (Join-Path $root $suite.Project), '-c', $Configuration, '--nologo',
        # CI collects these, and each suite writes its own file because the assemblies differ.
        '--logger', 'trx', '--results-directory', (Join-Path $root 'TestResults'))
    if ($suite.Filter) {
        $arguments += @('--filter', $suite.Filter)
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
