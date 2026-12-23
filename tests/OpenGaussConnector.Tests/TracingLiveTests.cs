using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector.Internal;

namespace OpenGaussConnector.Tests
{
    /// <summary>
    /// Live-server verification for command activity spans, including the default redaction contract and the
    /// opt-in SQL/connection details.
    /// </summary>

    abstract public class TracingLiveTests : MultiplexingTestBase
    , IAsyncLifetime
    {
        public TracingLiveTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }

        public void SetUp() => OpenGaussActivitySource.Configure(new OpenGaussTracingOptions());

        public void TearDown() => OpenGaussActivitySource.Configure(new OpenGaussTracingOptions());

        [SkippableFact]
        public async Task Live_command_span_redacts_sql_and_credentials_by_default()
        {
            await using var conn = await OpenConnectionAsync();
            var activities = new List<Activity>();
            using var listener = CreateListener(activities);
            const string sql = "SELECT 42, 'live-trace-secret'";

            await using var cmd = new OpenGaussCommand(sql, conn);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(42, await cmd.ExecuteScalarAsync());

            var span = WaitForActivity(activities, a => a.GetTagItem("otel.status_code") as string == "OK");
            Assert.Equal(ActivityKind.Client, span.Kind);
            Assert.Equal("postgresql", span.GetTagItem("db.system"));
            Assert.Equal(conn.Database, span.GetTagItem("db.name"));
            Assert.NotNull(span.GetTagItem("db.connection_id"));
            Assert.NotNull(span.GetTagItem("net.peer.ip"));
            Assert.Contains(span.Events, e => e.Name == "received-first-response");

            Assert.Null(span.GetTagItem("db.statement"));
            Assert.Null(span.GetTagItem("db.user"));
            Assert.Null(span.GetTagItem("db.connection_string"));
            Assert.DoesNotContain("live-trace-secret", RecordedText(span));
        }

        [SkippableFact]
        public async Task Live_command_span_includes_sql_and_connection_details_only_when_enabled()
        {
            OpenGaussActivitySource.Configure(new OpenGaussTracingOptions
            {
                IncludeSqlStatement = true,
                IncludeConnectionDetails = true
            });
            await using var conn = await OpenConnectionAsync();
            var activities = new List<Activity>();
            using var listener = CreateListener(activities);
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString);
            const string sql = "SELECT 42";

            await using var cmd = new OpenGaussCommand(sql, conn);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(42, await cmd.ExecuteScalarAsync());

            var span = WaitForActivity(activities, a => a.GetTagItem("otel.status_code") as string == "OK");
            Assert.Equal(sql, span.GetTagItem("db.statement"));
            Assert.Equal(builder.Username, span.GetTagItem("db.user"));
            var connectionString = (string?)span.GetTagItem("db.connection_string");
            Assert.NotNull(connectionString);
            Assert.Contains("Database=" + conn.Database, connectionString);
            Assert.Equal(-1, connectionString!.IndexOf("Password=", StringComparison.OrdinalIgnoreCase));
        }

        [SkippableFact]
        public async Task Live_command_span_marks_errors_and_keeps_exception_details_redacted()
        {
            await using var conn = await OpenConnectionAsync();
            var activities = new List<Activity>();
            using var listener = CreateListener(activities);
            const string sql = "SELECT * FROM table_that_does_not_exist_for_trace_test";

            await using var cmd = new OpenGaussCommand(sql, conn);
            Assert.ThrowsAsync<PostgresException>(async () => { await cmd.ExecuteScalarAsync(); }).GetAwaiter().GetResult();

            var span = WaitForActivity(activities, a => a.GetTagItem("otel.status_code") as string == "ERROR");
            Assert.Null(span.GetTagItem("db.statement"));
            Assert.Null(span.GetTagItem("otel.status_description"));
            var exception = span.Events.Single(e => e.Name == "exception");
            Assert.Contains(exception.Tags, t => t.Key == "exception.type" &&
                (string?)t.Value == typeof(PostgresException).FullName);
            Assert.DoesNotContain(exception.Tags, t => t.Key == "exception.message");
            Assert.DoesNotContain(exception.Tags, t => t.Key == "exception.stacktrace");
            Assert.DoesNotContain("table_that_does_not_exist_for_trace_test", RecordedText(span));
        }

        static ActivityListener CreateListener(List<Activity> activities)
        {
            var listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name == "OpenGauss",
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = activity =>
                {
                    lock (activities)
                        activities.Add(activity);
                }
            };
            ActivitySource.AddActivityListener(listener);
            return listener;
        }

        static Activity WaitForActivity(List<Activity> activities, Func<Activity, bool> predicate)
        {
            for (var attempt = 0; attempt < 200; attempt++)
            {
                lock (activities)
                {
                    var match = activities.FirstOrDefault(predicate);
                    if (match is not null)
                        return match;
                }

                Thread.Sleep(10);
            }

            Assert.Fail("Expected OpenGauss activity span was not recorded.");
            return null!;
        }

        static string RecordedText(Activity span)
            => string.Join("\n",
                span.TagObjects.Select(t => t.Value?.ToString())
                    .Concat(span.Events.SelectMany(e => e.Tags).Select(t => t.Value?.ToString()))
                    .Where(v => v is not null));

        public Task InitializeAsync()
        {
            SetUp();
            return Task.CompletedTask;
        }

        public Task DisposeAsync()
        {
            TearDown();
            return Task.CompletedTask;
        }
    }
    public class TracingLiveTests_Case0 : TracingLiveTests
    {
        public TracingLiveTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class TracingLiveTests_Case1 : TracingLiveTests
    {
        public TracingLiveTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
