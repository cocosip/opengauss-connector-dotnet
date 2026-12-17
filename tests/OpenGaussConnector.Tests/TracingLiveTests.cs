using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using OpenGaussConnector.Internal;

namespace OpenGaussConnector.Tests
{
    /// <summary>
    /// Live-server verification for command activity spans, including the default redaction contract and the
    /// opt-in SQL/connection details.
    /// </summary>
    [NonParallelizable]
    class TracingLiveTests : MultiplexingTestBase
    {
        public TracingLiveTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) {}

        [SetUp]
        public void SetUp() => OpenGaussActivitySource.Configure(new OpenGaussTracingOptions());

        [TearDown]
        public void TearDown() => OpenGaussActivitySource.Configure(new OpenGaussTracingOptions());

        [Test]
        public async Task Live_command_span_redacts_sql_and_credentials_by_default()
        {
            await using var conn = await OpenConnectionAsync();
            var activities = new List<Activity>();
            using var listener = CreateListener(activities);
            const string sql = "SELECT 42, 'live-trace-secret'";

            await using var cmd = new OpenGaussCommand(sql, conn);
            Assert.That(await cmd.ExecuteScalarAsync(), Is.EqualTo(42));

            var span = WaitForActivity(activities, a => a.GetTagItem("otel.status_code") as string == "OK");
            Assert.That(span.Kind, Is.EqualTo(ActivityKind.Client));
            Assert.That(span.GetTagItem("db.system"), Is.EqualTo("postgresql"));
            Assert.That(span.GetTagItem("db.name"), Is.EqualTo(conn.Database));
            Assert.That(span.GetTagItem("db.connection_id"), Is.Not.Null);
            Assert.That(span.GetTagItem("net.peer.ip"), Is.Not.Null);
            Assert.That(span.Events.Any(e => e.Name == "received-first-response"), Is.True);

            Assert.That(span.GetTagItem("db.statement"), Is.Null);
            Assert.That(span.GetTagItem("db.user"), Is.Null);
            Assert.That(span.GetTagItem("db.connection_string"), Is.Null);
            Assert.That(RecordedText(span), Does.Not.Contain("live-trace-secret"));
        }

        [Test]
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
            Assert.That(await cmd.ExecuteScalarAsync(), Is.EqualTo(42));

            var span = WaitForActivity(activities, a => a.GetTagItem("otel.status_code") as string == "OK");
            Assert.That(span.GetTagItem("db.statement"), Is.EqualTo(sql));
            Assert.That(span.GetTagItem("db.user"), Is.EqualTo(builder.Username));
            var connectionString = (string?)span.GetTagItem("db.connection_string");
            Assert.That(connectionString, Is.Not.Null);
            Assert.That(connectionString, Does.Contain("Database=" + conn.Database));
            Assert.That(connectionString!.IndexOf("Password=", StringComparison.OrdinalIgnoreCase), Is.EqualTo(-1));
        }

        [Test]
        public async Task Live_command_span_marks_errors_and_keeps_exception_details_redacted()
        {
            await using var conn = await OpenConnectionAsync();
            var activities = new List<Activity>();
            using var listener = CreateListener(activities);
            const string sql = "SELECT * FROM table_that_does_not_exist_for_trace_test";

            await using var cmd = new OpenGaussCommand(sql, conn);
            Assert.ThrowsAsync<PostgresException>(async () => { await cmd.ExecuteScalarAsync(); });

            var span = WaitForActivity(activities, a => a.GetTagItem("otel.status_code") as string == "ERROR");
            Assert.That(span.GetTagItem("db.statement"), Is.Null);
            Assert.That(span.GetTagItem("otel.status_description"), Is.Null);
            var exception = span.Events.Single(e => e.Name == "exception");
            Assert.That(exception.Tags.Any(t => t.Key == "exception.type" &&
                (string?)t.Value == typeof(PostgresException).FullName), Is.True);
            Assert.That(exception.Tags.Any(t => t.Key == "exception.message"), Is.False);
            Assert.That(exception.Tags.Any(t => t.Key == "exception.stacktrace"), Is.False);
            Assert.That(RecordedText(span), Does.Not.Contain("table_that_does_not_exist_for_trace_test"));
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
    }
}
