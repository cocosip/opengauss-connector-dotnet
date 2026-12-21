# OpenGaussConnector.OpenTelemetry

`OpenGaussConnector.OpenTelemetry` enables OpenTelemetry tracing for the OpenGaussConnector ADO.NET provider.
It subscribes to the `OpenGauss` activity source so database commands can be observed as spans.

Add the package and configure the tracer provider at application startup:

```csharp
using OpenTelemetry;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

using var tracerProvider = Sdk.CreateTracerProviderBuilder()
    .ConfigureResource(resource => resource.AddService("opengauss-tester"))
    .AddOpenGauss()
    .Build();
```

To see the spans in the console while evaluating the integration, add the `OpenTelemetry.Exporter.Console`
package and call `.AddConsoleExporter()` on the builder. Trace data can also be exported to a collector such
as Zipkin or Jaeger.

## Sensitive data

Spans never include sensitive details unless the application opts in. By default no `db.statement`
(raw SQL), `db.user`, `db.connection_string`, exception message, stack trace or error status description is
recorded. Safe attributes such as `db.system`, `db.name`, `db.connection_id`, network peer information and
the `exception.type` tag are kept.

```csharp
using var tracerProvider = Sdk.CreateTracerProviderBuilder()
    .AddOpenGauss(options =>
    {
        options.IncludeSqlStatement = true;
        options.IncludeConnectionDetails = true;
        options.IncludeExceptionDetails = true;
    })
    .Build();
```

All three options default to `false`. The connection string tag is always password-free, even when
`Persist Security Info=true` is set on the connection. Tracing options are process-wide because the driver
uses one static activity source; the most recent `AddOpenGauss` call wins.

## License

Mulan Permissive Software License v2 (Mulan PSL v2).
