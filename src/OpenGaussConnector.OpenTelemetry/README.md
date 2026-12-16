`OpenGaussConnector.OpenTelemetry` enables OpenTelemetry tracing for the OpenGaussConnector ADO.NET provider. It subscribes to the `OpenGauss` activity source so database commands can be observed as spans.

You can drop the following code snippet in your application's startup, and you should start seeing tracing information on the console: 

```csharp
using var tracerProvider = Sdk.CreateTracerProviderBuilder()
    .SetResourceBuilder(ResourceBuilder.CreateDefault().AddService("opengauss-tester"))
    .SetSampler(new AlwaysOnSampler())
    // This optional activates tracing for your application, if you trace your own activities:
    .AddSource("MyApp")
    // This activates up OpenGauss's tracing:
    .AddOpenGauss()
    // This prints tracing data to the console:
    .AddConsoleExporter()
    .Build();
```

Once this is done, you should start seeing OpenGauss trace data appearing in your application's console. At this point, you can look into exporting your trace data to a more useful destination: systems such as [Zipkin](https://zipkin.io/) or [Jaeger](https://www.jaegertracing.io/) can efficiently collect and store your data, and provide user interfaces for querying and exploring it.

For more information, [visit the diagnostics documentation page](https://www.opengauss.org/doc/diagnostics.html).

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
