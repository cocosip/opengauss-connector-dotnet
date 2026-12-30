<#
.SYNOPSIS
    Verifies that the imported tree differs from the pinned upstream snapshot only by the
    documented renames and deviations.

.DESCRIPTION
    Every .cs file that came from upstream is compared after both sides are canonicalized:
    project/namespace names collapse to NS.* and the internal connector type collapses to
    CONNTYPE. A difference therefore means the import changed something that is not a rename.

    Files listed in $expected carry a recorded deviation (see docs/opengauss-connector-import.md,
    section "Recorded deviations from upstream") and are reported as informational.

.PARAMETER UpstreamPath
    Local checkout of the pinned upstream commit ba5e8ba.
#>
param(
    [string] $UpstreamPath
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
# Same relative location the docs use: <repo>/../../dotnet-source/openGauss-connector-adonet
if (-not $UpstreamPath) {
    $UpstreamPath = Join-Path $repo '..\..\dotnet-source\openGauss-connector-adonet'
}
$up = (Resolve-Path $UpstreamPath).Path

$projectMap = [ordered]@{
    'OpenGaussConnector.SourceGenerators'    = 'NS.SourceGenerators'
    'OpenGaussConnector.GeoJSON'             = 'NS.GeoJSON'
    'OpenGaussConnector.Json.NET'            = 'NS.Json.NET'
    'OpenGaussConnector.NetTopologySuite'    = 'NS.NetTopologySuite'
    'OpenGaussConnector.NodaTime.Tests'      = 'NS.NodaTime.Tests'
    'OpenGaussConnector.NodaTime'            = 'NS.NodaTime'
    'OpenGaussConnector.OpenTelemetry'       = 'NS.OpenTelemetry'
    'OpenGaussConnector.Specification.Tests' = 'NS.Specification.Tests'
    'OpenGaussConnector.Benchmarks'          = 'NS.Benchmarks'
    'OpenGaussConnector.TrimmingTests'       = 'NS.TrimmingTests'
    'OpenGaussConnector.PluginTests'         = 'NS.PluginTests'
    'OpenGaussConnector.Tests'               = 'NS.Tests'
    'OpenGaussConnector'                     = 'NS'
}

$upProjectMap = [ordered]@{
    'OpenGauss.SourceGenerators'    = 'NS.SourceGenerators'
    'OpenGauss.GeoJSON.NET'         = 'NS.GeoJSON'
    'OpenGauss.Json.NET'            = 'NS.Json.NET'
    'OpenGauss.NetTopologySuite'    = 'NS.NetTopologySuite'
    'OpenGauss.NodaTime.Tests'      = 'NS.NodaTime.Tests'
    'OpenGauss.NodaTime.NET'        = 'NS.NodaTime'
    'OpenGauss.OpenTelemetry.NET'   = 'NS.OpenTelemetry'
    'OpenGauss.Specification.Tests' = 'NS.Specification.Tests'
    'OpenGauss.Benchmarks'          = 'NS.Benchmarks'
    'OpenGauss.TrimmingTests'       = 'NS.TrimmingTests'
    'OpenGauss.PluginTests'         = 'NS.PluginTests'
    'OpenGauss.Tests'               = 'NS.Tests'
    'OpenGauss.NET'                 = 'NS'
}

function Normalize-Ours([string] $text) {
    foreach ($k in $projectMap.Keys) { $text = $text.Replace($k, $projectMap[$k]) }
    # The internal type was renamed because its old name equals the root namespace.
    return $text.Replace('PhysicalConnector', 'CONNTYPE')
}

function Normalize-Up([string] $text) {
    foreach ($k in $upProjectMap.Keys) { $text = $text.Replace($k, $upProjectMap[$k]) }
    $text = $text.Replace('OpenGaussConnector', 'CONNTYPE')
    # Upstream reached the namespace through the parent segment 'OpenGauss' (e.g. 'NET.Schema.X').
    return [regex]::Replace($text, '(?<![\w.])NET\.([A-Z])', 'NS.$1')
}

function Map-Path([string] $rel) {
    $r = $rel.Replace('\', '/')
    $map = [ordered]@{
        'src/OpenGauss.NET/Internal/OpenGaussConnector' = 'src/OpenGaussConnector/Internal/PhysicalConnector'
        'src/OpenGauss.NET/'                  = 'src/OpenGaussConnector/'
        'src/OpenGauss.SourceGenerators/'     = 'src/OpenGaussConnector.SourceGenerators/'
        'src/OpenGauss.GeoJSON.NET/'          = 'src/OpenGaussConnector.GeoJSON/'
        'src/OpenGauss.Json.NET/'             = 'src/OpenGaussConnector.Json.NET/'
        'src/OpenGauss.NetTopologySuite/'     = 'src/OpenGaussConnector.NetTopologySuite/'
        'src/OpenGauss.NodaTime.NET/'         = 'src/OpenGaussConnector.NodaTime/'
        'src/OpenGauss.OpenTelemetry.NET/'    = 'src/OpenGaussConnector.OpenTelemetry/'
        'src/Shared/'                         = 'src/Shared/'
        'test/OpenGauss.Tests/'               = 'tests/OpenGaussConnector.Tests/'
        'test/OpenGauss.PluginTests/'         = 'tests/OpenGaussConnector.PluginTests/'
        'test/OpenGauss.NodaTime.Tests/'      = 'tests/OpenGaussConnector.NodaTime.Tests/'
        'test/OpenGauss.Specification.Tests/' = 'tests/OpenGaussConnector.Specification.Tests/'
        'test/OpenGauss.TrimmingTests/'       = 'tests/OpenGaussConnector.TrimmingTests/'
        'test/OpenGauss.Benchmarks/'          = 'tests/OpenGaussConnector.Benchmarks/'
    }
    foreach ($k in $map.Keys) { if ($r.StartsWith($k)) { return $map[$k] + $r.Substring($k.Length) } }
    return $r
}

# Files with an explained difference. Every entry cites the record that accounts for it;
# anything not listed here is a defect.
$expected = @(
    # Import deviations D01-D15, see docs/opengauss-connector-import.md.
    'src/OpenGaussConnector/Properties/AssemblyInfo.cs'
    'src/OpenGaussConnector/OpenGaussException.cs'
    'src/OpenGaussConnector/PostgresException.cs'
    'src/OpenGaussConnector/Internal/PhysicalConnector.cs'
    'src/OpenGaussConnector/Internal/PhysicalConnector.Auth.cs'
    # D31: openGauss MD5_SHA256 and SM3 authentication message payloads.
    'src/OpenGaussConnector/BackendMessages/AuthenticationMessages.cs'
    # D32: FetchSize adds the frontend Flush message code and writer.
    'src/OpenGaussConnector/Common.cs'
    'src/OpenGaussConnector/Internal/PhysicalConnector.FrontendMessages.cs'
    'src/OpenGaussConnector.SourceGenerators/TypeHandlerSourceGenerator.cs'
    'src/OpenGaussConnector/Types/OpenGaussDbType.cs'
    'src/OpenGaussConnector/Types/OpenGaussInterval.cs'
    'src/OpenGaussConnector/Types/OpenGaussTimeSpan.cs'
    'tests/OpenGaussConnector.TrimmingTests/Program.cs'
    # M1-B: data source support adds an internal constructor and a fixed connection string.
    'src/OpenGaussConnector/OpenGaussConnection.cs'
    # M1-C..G: the snapshot's plugin handlers predate the object-level handler API, so they gained
    # ValidateObjectAndGetLength/WriteObjectWithLength; the simple handler base provides them once.
    'src/OpenGaussConnector/Internal/TypeHandling/OpenGaussSimpleTypeHandler.cs'
    'src/OpenGaussConnector.GeoJSON/Internal/GeoJSONHandler.cs'
    'src/OpenGaussConnector.NetTopologySuite/Internal/NetTopologySuiteHandler.cs'
    # D16: the test connection string comes from OPENGAUSS_TEST_DB, with NPGSQL_TEST_DB as a fallback.
    'tests/OpenGaussConnector.Tests/TestUtil.cs'
    # D17: messages and test reasons name the AppContext switches the provider actually reads.
    'src/OpenGaussConnector/Internal/TypeHandlers/DateTimeHandlers/DateTimeUtils.cs'
    'src/OpenGaussConnector/Internal/TypeHandlers/DateTimeHandlers/TimestampHandler.cs'
    'src/OpenGaussConnector/Internal/TypeHandlers/DateTimeHandlers/TimestampTzHandler.cs'
    'src/OpenGaussConnector.NodaTime/Internal/DateHandler.cs'
    'src/OpenGaussConnector.NodaTime/Internal/TimestampHandler.cs'
    'src/OpenGaussConnector.NodaTime/Internal/TimestampTzHandler.cs'
    'tests/OpenGaussConnector.NodaTime.Tests/LegacyNodaTimeTests.cs'
    'tests/OpenGaussConnector.NodaTime.Tests/NodaTimeInfinityTests.cs'
    'tests/OpenGaussConnector.Tests/Types/DateTimeInfinityTests.cs'
    'tests/OpenGaussConnector.Tests/Types/LegacyDateTimeTests.cs'
    # D02 follow-up: the plugin test dropped a `using` for the pre-import dotted namespace.
    'tests/OpenGaussConnector.PluginTests/GeoJSONTests.cs'
    # D18: openGauss server version identification (Server Version setting, SELECT version() product
    # marker, SHOW sql_compatibility probe), see docs/opengauss-connector-design.md.
    'src/OpenGaussConnector/OpenGaussConnectionStringBuilder.cs'
    'src/OpenGaussConnector/Internal/OpenGaussDatabaseInfo.cs'
    'src/OpenGaussConnector/PostgresDatabaseInfo.cs'
    # D19: logging providers can be installed after the driver has been used, which the DI bridge needs.
    'src/OpenGaussConnector/Logging/OpenGaussLogManager.cs'
    # D20: OpenTelemetry spans omit sensitive command/exception details by default and honour options.
    'src/OpenGaussConnector/OpenGaussActivitySource.cs'
    'src/OpenGaussConnector/OpenGaussTracingOptions.cs'
    'src/OpenGaussConnector.OpenTelemetry/TracerProviderBuilderExtensions.cs'
    # D21: test helpers require an explicit OPENGAUSS_TEST_DB configuration instead of built-in hosts/credentials.
    'tests/OpenGaussConnector.Benchmarks/BenchmarkEnvironment.cs'
    'tests/OpenGaussConnector.Specification.Tests/OpenGaussDbFactoryFixture.cs'
    'tests/OpenGaussConnector.Tests/TestBase.cs'
    # D22: live openGauss 7.0.0 and ADO.NET specification fixes.
    'src/OpenGaussConnector/OpenGaussCommand.cs'
    'src/OpenGaussConnector/OpenGaussDataReader.cs'
    'src/OpenGaussConnector/OpenGaussBatch.cs'
    'src/OpenGaussConnector/OpenGaussOperationInProgressException.cs'
    'src/OpenGaussConnector/TypeMapping/ConnectorTypeMapper.cs'
    'src/OpenGaussConnector/OpenGaussSchema.cs'
    'tests/OpenGaussConnector.Specification.Tests/OpenGaussDataReaderTests.cs'
    'tests/OpenGaussConnector.Tests/ConnectionTests.cs'
    'tests/OpenGaussConnector.Tests/CommandBuilderTests.cs'
    'tests/OpenGaussConnector.Tests/ExceptionTests.cs'
    'tests/OpenGaussConnector.Tests/MultipleHostsTests.cs'
    'tests/OpenGaussConnector.Tests/PoolTests.cs'
    'tests/OpenGaussConnector.Tests/ReaderTests.cs'
    'tests/OpenGaussConnector.Tests/SecurityTests.cs'
    'tests/OpenGaussConnector.Tests/Types/ArrayTests.cs'
    # T04: enable the Range TypeConverter tests that were unconditionally ignored upstream.
    'tests/OpenGaussConnector.Tests/Types/RangeTests.cs'
    # A-mode dialect: skip PostgreSQL quoted-member jsonpath syntax rejected by openGauss A mode.
    'tests/OpenGaussConnector.Tests/Types/JsonPathTests.cs'
    # D34: openGauss logical replication keepalive padding and 64-bit Begin xid.
    'src/OpenGaussConnector/Replication/ReplicationConnection.cs'
    'src/OpenGaussConnector/Replication/PgOutput/PgOutputAsyncEnumerable.cs'
    # D23: configurable CompatibilityMode and B-mode '?' placeholder routing.
    'src/OpenGaussConnector/MultiplexingConnectorPool.cs'
    'src/OpenGaussConnector/OpenGaussParameter.cs'
    'src/OpenGaussConnector/SqlQueryParser.cs'
    # D24: DataTypes restriction support and live metadata/DataAdapter test completion.
    'tests/OpenGaussConnector.Tests/DataAdapterTests.cs'
    'tests/OpenGaussConnector.Tests/SchemaTests.cs'
    # D25: trimming analysis annotations/suppressions for publishable trimmed builds.
    'src/OpenGaussConnector/Internal/TypeHandlers/ArrayHandler.cs'
    'src/OpenGaussConnector/Internal/TypeHandlers/JsonHandler.cs'
    'src/OpenGaussConnector/Internal/TypeHandlers/UnmappedEnumHandler.cs'
    'src/OpenGaussConnector/Internal/TypeHandling/NullableHandler.cs'
    'src/OpenGaussConnector/OpenGaussNestedDataReader.cs'
    'src/OpenGaussConnector/Types/OpenGaussRange.cs'
    # D26: openGauss 7.0 vector type mappings and handlers.
    'src/OpenGaussConnector/TypeMapping/BuiltInTypeHandlerResolver.cs'
    'src/OpenGaussConnector/TypeMapping/GlobalTypeMapper.cs'
    'src/OpenGaussConnector/Types/OpenGaussDbType.cs'
    # D27: Batch INSERT rewriting plus capability-based JSONB/jsonpath test gates.
    'tests/OpenGaussConnector.Tests/ConnectionStringBuilderTests.cs'
    'tests/OpenGaussConnector.Tests/Types/JsonPathTests.cs'
    'tests/OpenGaussConnector.Tests/Types/JsonTests.cs'
    # D28: T05 B-mode types, E12 large-object test, E04 generated-key test.
    'tests/OpenGaussConnector.Tests/BatchTests.cs'
    'tests/OpenGaussConnector.Tests/LargeObjectTests.cs'
    # D35: ArraySegment<char> reading and the TsQuery base hash code.
    'src/OpenGaussConnector/Internal/TypeHandlers/TextHandler.cs'
    'src/OpenGaussConnector/Types/OpenGaussTsQuery.cs'
    'tests/OpenGaussConnector.PluginTests/JsonNetTests.cs'
    # D36: openGauss Wait probes idle connections so pending LISTEN/NOTIFY frames are flushed.
    'src/OpenGaussConnector/Internal/PhysicalConnector.cs'
    # D37: restored notification tests, CSV COPY tests, replication smoke coverage and
    # explicit skips for server features openGauss 7.0.0 does not provide.
    'tests/OpenGaussConnector.Tests/CopyTests.cs'
    'tests/OpenGaussConnector.Tests/FunctionTests.cs'
    'tests/OpenGaussConnector.Tests/NotificationTests.cs'
    'tests/OpenGaussConnector.Tests/ReaderNewSchemaTests.cs'
    # D38: v0.2.0 parameter/type/metadata/savepoint contract fixes and their regressions.
    'src/OpenGaussConnector/Internal/TypeHandlers/NumericHandlers/Int32Handler.cs'
    'src/OpenGaussConnector/Internal/TypeHandlers/NumericHandlers/Int64Handler.cs'
    'src/OpenGaussConnector/Internal/TypeHandlers/NumericHandlers/NumericHandler.cs'
    'src/OpenGaussConnector/OpenGaussTransaction.cs'
    'src/OpenGaussConnector/Schema/DbColumnSchemaGenerator.cs'
    'src/OpenGaussConnector/Schema/OpenGaussDbColumn.cs'
    'tests/OpenGaussConnector.Tests/CompatibilityModeTypeTests.cs'
    'tests/OpenGaussConnector.Tests/OpenGaussParameterTests.cs'
    'tests/OpenGaussConnector.Tests/ReaderOldSchemaTests.cs'
    'tests/OpenGaussConnector.Tests/TransactionTests.cs'
    'tests/OpenGaussConnector.Tests/Types/MiscTypeTests.cs'
    'tests/OpenGaussConnector.Tests/Types/TextTests.cs'
    # D43: openGauss type-name, metadata/sequence, B-mode CommandBuilder and large-object fixes.
    'src/OpenGaussConnector/OpenGaussCommandBuilder.cs'
    'src/OpenGaussConnector/OpenGaussLargeObjectManager.cs'
    'src/OpenGaussConnector/OpenGaussLargeObjectStream.cs'
    # D41: test suites migrated from NUnit to xUnit.
    'tests/OpenGaussConnector.NodaTime.Tests/NodaTimeTests.cs'
    'tests/OpenGaussConnector.PluginTests/NetTopologySuiteTests.cs'
    'tests/OpenGaussConnector.Tests/AsyncTests.cs'
    'tests/OpenGaussConnector.Tests/AutoPrepareTests.cs'
    'tests/OpenGaussConnector.Tests/BugTests.cs'
    'tests/OpenGaussConnector.Tests/CommandTests.cs'
    'tests/OpenGaussConnector.Tests/DistributedTransactionTests.cs'
    'tests/OpenGaussConnector.Tests/MultiplexingTestBase.cs'
    'tests/OpenGaussConnector.Tests/NestedDataReaderTests.cs'
    'tests/OpenGaussConnector.Tests/OpenGaussEventSourceTests.cs'
    'tests/OpenGaussConnector.Tests/OpenGaussParameterCollectionTests.cs'
    'tests/OpenGaussConnector.Tests/PgPassEntryTests.cs'
    'tests/OpenGaussConnector.Tests/PgPassFileTests.cs'
    'tests/OpenGaussConnector.Tests/PoolManagerTests.cs'
    'tests/OpenGaussConnector.Tests/PostgresTypeTests.cs'
    'tests/OpenGaussConnector.Tests/PrepareTests.cs'
    'tests/OpenGaussConnector.Tests/ReadBufferTests.cs'
    'tests/OpenGaussConnector.Tests/SnakeCaseNameTranslatorTests.cs'
    'tests/OpenGaussConnector.Tests/SqlQueryParserTests.cs'
    'tests/OpenGaussConnector.Tests/SyncOrAsyncTestBase.cs'
    'tests/OpenGaussConnector.Tests/SystemTransactionTests.cs'
    'tests/OpenGaussConnector.Tests/TestMetrics.cs'
    'tests/OpenGaussConnector.Tests/TypeMapperTests.cs'
    'tests/OpenGaussConnector.Tests/TypesTests.cs'
    'tests/OpenGaussConnector.Tests/WriteBufferTests.cs'
    'tests/OpenGaussConnector.Tests/Properties/AssemblyInfo.cs'
    'tests/OpenGaussConnector.Tests/Replication/CommonLogicalReplicationTests.cs'
    'tests/OpenGaussConnector.Tests/Replication/CommonReplicationTests.cs'
    'tests/OpenGaussConnector.Tests/Replication/PgOutputReplicationTests.cs'
    'tests/OpenGaussConnector.Tests/Replication/PhysicalReplicationTests.cs'
    'tests/OpenGaussConnector.Tests/Replication/SafeReplicationTestBase.cs'
    'tests/OpenGaussConnector.Tests/Replication/TestDecodingReplicationTests.cs'
    'tests/OpenGaussConnector.Tests/Support/LoggingSetupFixture.cs'
    'tests/OpenGaussConnector.Tests/Support/NLogLoggingProvider.cs'
    'tests/OpenGaussConnector.Tests/Support/PgCancellationRequest.cs'
    'tests/OpenGaussConnector.Tests/Support/PgPostmasterMock.cs'
    'tests/OpenGaussConnector.Tests/Support/PgServerMock.cs'
    'tests/OpenGaussConnector.Tests/Types/BitStringTests.cs'
    'tests/OpenGaussConnector.Tests/Types/ByteaTests.cs'
    'tests/OpenGaussConnector.Tests/Types/CompositeHandlerTests.cs'
    'tests/OpenGaussConnector.Tests/Types/CompositeHandlerTests.Read.cs'
    'tests/OpenGaussConnector.Tests/Types/CompositeHandlerTests.Write.cs'
    'tests/OpenGaussConnector.Tests/Types/CompositeTests.cs'
    'tests/OpenGaussConnector.Tests/Types/DateTimeTests.cs'
    'tests/OpenGaussConnector.Tests/Types/DomainTests.cs'
    'tests/OpenGaussConnector.Tests/Types/EnumTests.cs'
    'tests/OpenGaussConnector.Tests/Types/FullTextSearchTests.cs'
    'tests/OpenGaussConnector.Tests/Types/GeometricTypeTests.cs'
    'tests/OpenGaussConnector.Tests/Types/HstoreTests.cs'
    'tests/OpenGaussConnector.Tests/Types/InternalTypeTests.cs'
    'tests/OpenGaussConnector.Tests/Types/LQueryTests.cs'
    'tests/OpenGaussConnector.Tests/Types/LTreeTests.cs'
    'tests/OpenGaussConnector.Tests/Types/LTxtQueryTests.cs'
    'tests/OpenGaussConnector.Tests/Types/MoneyTests.cs'
    'tests/OpenGaussConnector.Tests/Types/MultirangeTests.cs'
    'tests/OpenGaussConnector.Tests/Types/NetworkTypeTests.cs'
    'tests/OpenGaussConnector.Tests/Types/NumericTests.cs'
    'tests/OpenGaussConnector.Tests/Types/NumericTypeTests.cs'
    'tests/OpenGaussConnector.Tests/Types/TsQueryTests.cs'
    'tests/OpenGaussConnector.Tests/Types/TypeHandlerTestBase.cs'
)

# Upstream files with no counterpart: renamed connector files and the dropped NodaTime assembly info.
$expectedMissing = @(
    'src/OpenGauss.NodaTime.NET/Properties/AssemblyInfo.cs'
)

$files = Get-ChildItem "$up\src", "$up\test" -Recurse -Filter *.cs | Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' }
$differing = @()
$unexpectedMissing = @()
$compared = 0

foreach ($f in $files) {
    $rel = $f.FullName.Replace("$up\", '')
    $oursRel = Map-Path $rel
    $ours = Join-Path $repo $oursRel
    if (-not (Test-Path $ours)) {
        if (-not ($expectedMissing -contains ($rel.Replace('\', '/')))) { $unexpectedMissing += $rel }
        continue
    }
    $compared++
    $upText = Normalize-Up ((Get-Content $f.FullName -Raw) -replace "`r`n", "`n")
    $ourText = Normalize-Ours ((Get-Content $ours -Raw) -replace "`r`n", "`n")
    if ($upText -ne $ourText) {
        $differing += [pscustomobject]@{ Rel = $oursRel; Expected = ($expected -contains $oursRel) }
    }
}

"compared: $compared, differing: $($differing.Count), unexpected missing: $($unexpectedMissing.Count)"
foreach ($m in $unexpectedMissing) { "  MISSING $m" }
foreach ($d in $differing | Where-Object { $_.Expected }) { "  deviation: $($d.Rel)" }
$unexpected = @($differing | Where-Object { -not $_.Expected })
if ($unexpected.Count -gt 0) {
    "UNEXPECTED differences:"
    foreach ($d in $unexpected) { "  $($d.Rel)" }
    exit 1
}
"no unexpected differences"
