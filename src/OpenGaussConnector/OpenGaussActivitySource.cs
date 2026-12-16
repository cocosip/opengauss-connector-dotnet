using OpenGaussConnector.Internal;
using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;

namespace OpenGaussConnector
{
    static class OpenGaussActivitySource
    {
        static readonly ActivitySource Source;
        static OpenGaussTracingOptions _options = new();

        static OpenGaussActivitySource()
        {
            var assembly = typeof(OpenGaussActivitySource).Assembly;
            var version = assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version ?? "0.0.0";
            Source = new("OpenGauss", version);
        }

        internal static bool IsEnabled => Source.HasListeners();

        /// <summary>
        /// Applies tracing options process-wide. The legacy provider exposes a single static activity source, so
        /// the most recent call wins; the OpenTelemetry extension calls this from <c>AddOpenGauss</c>.
        /// </summary>
        internal static void Configure(OpenGaussTracingOptions options)
            => _options = options ?? throw new ArgumentNullException(nameof(options));

        internal static Activity? CommandStart(PhysicalConnector connector, string sql)
            => CommandStart(connector.Settings, connector.Id, connector.ConnectedEndPoint, sql);

        internal static Activity? CommandStart(
            OpenGaussConnectionStringBuilder settings, int connectorId, EndPoint? endPoint, string sql)
        {
            var activity = Source.StartActivity(settings.Database!, ActivityKind.Client);
            if (activity is not { IsAllDataRequested: true })
                return activity;

            activity.SetTag("db.system", "postgresql");
            if (_options.IncludeConnectionDetails)
            {
                activity.SetTag("db.connection_string", settings.ToStringWithoutPassword());
                activity.SetTag("db.user", settings.Username);
            }
            activity.SetTag("db.name", settings.Database);
            if (_options.IncludeSqlStatement)
                activity.SetTag("db.statement", sql);
            activity.SetTag("db.connection_id", connectorId);

            switch (endPoint)
            {
            case IPEndPoint ipEndPoint:
                activity.SetTag("net.transport", "ip_tcp");
                activity.SetTag("net.peer.ip", ipEndPoint.Address.ToString());
                if (ipEndPoint.Port != 5432)
                    activity.SetTag("net.peer.port", ipEndPoint.Port);
                activity.SetTag("net.peer.name", settings.Host);
                break;

            case UnixDomainSocketEndPoint:
                activity.SetTag("net.transport", "unix");
                activity.SetTag("net.peer.name", settings.Host);
                break;

            case null:
                break;

            default:
                throw new ArgumentOutOfRangeException("Invalid endpoint type: " + endPoint.GetType());
            }

            return activity;
        }

        internal static void ReceivedFirstResponse(Activity activity)
        {
            var activityEvent = new ActivityEvent("received-first-response");
            activity.AddEvent(activityEvent);
        }

        internal static void CommandStop(Activity activity)
        {
            activity.SetTag("otel.status_code", "OK");
            activity.Dispose();
        }

        internal static void SetException(Activity activity, Exception ex, bool escaped = true)
        {
            var tags = new ActivityTagsCollection
            {
                { "exception.type", ex.GetType().FullName },
                { "exception.escaped", escaped }
            };
            if (_options.IncludeExceptionDetails)
            {
                tags.Add("exception.message", ex.Message);
                tags.Add("exception.stacktrace", ex.ToString());
            }
            var activityEvent = new ActivityEvent("exception", tags: tags);
            activity.AddEvent(activityEvent);
            activity.SetTag("otel.status_code", "ERROR");
            if (_options.IncludeExceptionDetails)
                activity.SetTag("otel.status_description", ex is PostgresException pgEx ? pgEx.SqlState : ex.Message);
            activity.Dispose();
        }
    }
}
