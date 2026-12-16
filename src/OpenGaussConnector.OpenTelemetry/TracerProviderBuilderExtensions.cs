using System;
using OpenTelemetry.Trace;
using OpenGaussConnector.Internal;

// ReSharper disable once CheckNamespace
namespace OpenGaussConnector
{
    /// <summary>
    /// Extension method for setting up OpenGauss OpenTelemetry tracing.
    /// </summary>
    public static class TracerProviderBuilderExtensions
    {
        /// <summary>
        /// Subscribes to the OpenGauss activity source to enable OpenTelemetry tracing and applies the tracing
        /// options process-wide. Without options, sensitive tags and exception details are not collected.
        /// </summary>
        public static TracerProviderBuilder AddOpenGauss(
            this TracerProviderBuilder builder,
            Action<OpenGaussTracingOptions>? options = null)
        {
            var tracingOptions = new OpenGaussTracingOptions();
            options?.Invoke(tracingOptions);
            OpenGaussActivitySource.Configure(tracingOptions);
            return builder.AddSource("OpenGauss");
        }
    }
}
