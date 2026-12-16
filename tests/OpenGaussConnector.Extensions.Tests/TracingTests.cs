using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using OpenGaussConnector.Internal;
using OpenTelemetry;
using OpenTelemetry.Trace;
using Xunit;

namespace OpenGaussConnector.Extensions.Tests
{
    public class TracingTests : IDisposable
    {
        const string Sql = "SELECT secret_column FROM customers WHERE password = 'hunter2'";
        const string Secret = "topsecret";

        static readonly OpenGaussConnectionStringBuilder Settings = new(
            $"Host=db.internal;Port=5432;Username=alice;Password={Secret};Database=app;Persist Security Info=true");

        static readonly IPEndPoint EndPoint = new(IPAddress.Loopback, 5432);

        public void Dispose() => OpenGaussActivitySource.Configure(new OpenGaussTracingOptions());

        [Fact]
        public void Default_spans_omit_sensitive_command_and_exception_details()
        {
            var processor = new CapturingProcessor();
            using (CreateProvider(processor))
            {
                var activity = OpenGaussActivitySource.CommandStart(Settings, 7, EndPoint, Sql);
                Assert.NotNull(activity);
                OpenGaussActivitySource.SetException(activity!, new InvalidOperationException("password=hunter2"));
            }

            var span = Assert.Single(processor.Activities, a => a.DisplayName == "app");
            Assert.Equal("app", span.DisplayName);
            Assert.Equal("postgresql", span.GetTagItem("db.system"));
            Assert.Equal("app", span.GetTagItem("db.name"));
            Assert.Equal(7, span.GetTagItem("db.connection_id"));
            Assert.Equal("127.0.0.1", span.GetTagItem("net.peer.ip"));
            Assert.Equal("ERROR", span.GetTagItem("otel.status_code"));

            Assert.Null(span.GetTagItem("db.statement"));
            Assert.Null(span.GetTagItem("db.user"));
            Assert.Null(span.GetTagItem("db.connection_string"));
            Assert.Null(span.GetTagItem("otel.status_description"));

            var exception = Assert.Single(span.Events, e => e.Name == "exception");
            Assert.Equal(typeof(InvalidOperationException).FullName, exception.Tags.Single(t => t.Key == "exception.type").Value);
            Assert.DoesNotContain(exception.Tags, t => t.Key is "exception.message" or "exception.stacktrace");

            var recorded = span.TagObjects.Select(t => t.Value?.ToString())
                .Concat(span.Events.SelectMany(e => e.Tags).Select(t => t.Value?.ToString()))
                .Where(v => v is not null);
            Assert.DoesNotContain(recorded, v => v!.Contains(Secret, StringComparison.Ordinal)
                                                  || v.Contains("hunter2", StringComparison.Ordinal)
                                                  || v.Contains("secret_column", StringComparison.Ordinal));
        }

        [Fact]
        public void Sql_statement_and_connection_details_are_opt_in()
        {
            var processor = new CapturingProcessor();
            using (CreateProvider(processor, o =>
            {
                o.IncludeSqlStatement = true;
                o.IncludeConnectionDetails = true;
            }))
            {
                var activity = OpenGaussActivitySource.CommandStart(Settings, 7, EndPoint, Sql);
                Assert.NotNull(activity);
                OpenGaussActivitySource.CommandStop(activity!);
            }

            var span = Assert.Single(processor.Activities, a => a.DisplayName == "app");
            Assert.Equal(Sql, span.GetTagItem("db.statement"));
            Assert.Equal("alice", span.GetTagItem("db.user"));
            var connectionString = Assert.IsType<string>(span.GetTagItem("db.connection_string"));
            Assert.Contains("Database=app", connectionString, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Secret, connectionString, StringComparison.Ordinal);
            Assert.DoesNotContain("Password", connectionString, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("OK", span.GetTagItem("otel.status_code"));
        }

        [Fact]
        public void Exception_details_are_opt_in()
        {
            var processor = new CapturingProcessor();
            using (CreateProvider(processor, o => o.IncludeExceptionDetails = true))
            {
                var activity = OpenGaussActivitySource.CommandStart(Settings, 7, EndPoint, Sql);
                Assert.NotNull(activity);
                OpenGaussActivitySource.SetException(activity!, new InvalidOperationException("secret detail"));
            }

            var span = Assert.Single(processor.Activities, a => a.DisplayName == "app");
            Assert.Equal("ERROR", span.GetTagItem("otel.status_code"));
            Assert.Equal("secret detail", span.GetTagItem("otel.status_description"));
            var exception = Assert.Single(span.Events, e => e.Name == "exception");
            Assert.Equal("secret detail", exception.Tags.Single(t => t.Key == "exception.message").Value);
            Assert.Contains("InvalidOperationException", (string?)exception.Tags.Single(t => t.Key == "exception.stacktrace").Value);
        }

        [Fact]
        public void A_new_default_provider_resets_previously_enabled_tracing_options()
        {
            using (CreateProvider(new CapturingProcessor(), o => o.IncludeSqlStatement = true)) {}

            var processor = new CapturingProcessor();
            using (CreateProvider(processor))
            {
                var activity = OpenGaussActivitySource.CommandStart(Settings, 7, EndPoint, Sql);
                Assert.NotNull(activity);
                OpenGaussActivitySource.CommandStop(activity!);
            }

            var span = Assert.Single(processor.Activities, a => a.DisplayName == "app");
            Assert.Null(span.GetTagItem("db.statement"));
        }

        static TracerProvider CreateProvider(CapturingProcessor processor, Action<OpenGaussTracingOptions>? configure = null)
            => Sdk.CreateTracerProviderBuilder()
                .SetSampler(new AlwaysOnSampler())
                .AddOpenGauss(configure)
                .AddProcessor(processor)
                .Build();

        sealed class CapturingProcessor : BaseProcessor<Activity>
        {
            public List<Activity> Activities { get; } = new();

            public override void OnEnd(Activity data) => Activities.Add(data);
        }
    }
}
