# CommunityToolkit.Aspire.Hosting.Typesense library

Provides extension methods and resource definitions for the Aspire AppHost to support running [Typesense](https://typesense.org) containers.

## Getting Started

### Install the package

In your AppHost project, install the package using the following command:

```dotnetcli
dotnet add package CommunityToolkit.Aspire.Hosting.Typesense
```

### Example usage

Then, in the _Program.cs_ file of `AppHost`, add a Typesense resource and consume the connection using the following methods:

```csharp
var builder = DistributedApplication.CreateBuilder(args);

var typesense = builder.AddTypesense("typesense")
                       .WithDataVolume();

var myService = builder.AddProject<Projects.MyService>()
                       .WithReference(typesense)
                       .WaitFor(typesense);

builder.Build().Run();
```

The connection string has the form `Endpoint=http://{host}:{port};ApiKey={key}`. The key is the Typesense bootstrap (admin) key. A random one is generated unless you pass your own parameter to `AddTypesense`.

Without `WithDataVolume` or `WithDataBindMount`, collections live inside the container and are lost when it is removed.

## Feedback & contributing

https://github.com/CommunityToolkit/Aspire
