using Aspire.Hosting.ApplicationModel;
using CommunityToolkit.Aspire.Hosting.Typesense;

namespace Aspire.Hosting;

/// <summary>
/// Provides extension methods for adding Typesense resources to the application model.
/// </summary>
public static class TypesenseBuilderExtensions
{
    private const int TypesensePort = 8108;
    private const string DataDirectoryVariable = "TYPESENSE_DATA_DIR";

    // Typesense refuses to start without a data directory. /tmp exists in the image, so the
    // default is an ephemeral store; WithDataVolume/WithDataBindMount switch it to /data.
    private const string EphemeralDataDirectory = "/tmp";
    private const string PersistentDataDirectory = "/data";

    /// <summary>
    /// Adds a Typesense container resource to the application model.
    /// The default image is <inheritdoc cref="TypesenseContainerImageTags.Image"/> and the tag is <inheritdoc cref="TypesenseContainerImageTags.Tag"/>.
    /// </summary>
    /// <param name="builder">The <see cref="IDistributedApplicationBuilder"/>.</param>
    /// <param name="name">The name of the resource. This name will be used as the connection string name when referenced in a dependency.</param>
    /// <param name="apiKey">The parameter used to provide the bootstrap (admin) API key. If <see langword="null"/> a random key will be generated.</param>
    /// <param name="port">The host port to bind the underlying container to.</param>
    /// <returns>A reference to the <see cref="IResourceBuilder{T}"/>.</returns>
    /// <remarks>
    /// Without <see cref="WithDataVolume"/> or <see cref="WithDataBindMount"/> the data is kept inside the container and is lost when it is removed.
    /// <example>
    /// Add a Typesense container to the application model and reference it in a .NET project.
    /// <code lang="csharp">
    /// var builder = DistributedApplication.CreateBuilder(args);
    ///
    /// var typesense = builder.AddTypesense("typesense");
    /// var api = builder.AddProject&lt;Projects.Api&gt;("api")
    ///   .WithReference(typesense);
    ///
    /// builder.Build().Run();
    /// </code>
    /// </example>
    /// </remarks>
    [AspireExport]
    public static IResourceBuilder<TypesenseResource> AddTypesense(
        this IDistributedApplicationBuilder builder,
        [ResourceName] string name,
        IResourceBuilder<ParameterResource>? apiKey = null,
        int? port = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(name);

        var apiKeyParameter = apiKey?.Resource ?? ParameterResourceBuilderExtensions.CreateDefaultPasswordParameter(builder, $"{name}-apiKey", special: false);

        var typesense = new TypesenseResource(name, apiKeyParameter);

        return builder.AddResource(typesense)
            .WithImage(TypesenseContainerImageTags.Image, TypesenseContainerImageTags.Tag)
            .WithImageRegistry(TypesenseContainerImageTags.Registry)
            .WithHttpEndpoint(targetPort: TypesensePort, port: port, name: TypesenseResource.PrimaryEndpointName)
            .WithEnvironment(context =>
            {
                context.EnvironmentVariables["TYPESENSE_API_KEY"] = typesense.ApiKeyParameter;
                context.EnvironmentVariables[DataDirectoryVariable] = EphemeralDataDirectory;
            })
            .WithHttpHealthCheck("/health", endpointName: TypesenseResource.PrimaryEndpointName)
            .WithIconName("DatabaseSearch");
    }

    /// <summary>
    /// Configures the host port that the Typesense resource is exposed on instead of using randomly assigned port.
    /// </summary>
    /// <param name="builder">The resource builder for Typesense.</param>
    /// <param name="port">The port to bind on the host. If <see langword="null"/> is used random port will be assigned.</param>
    /// <returns>The resource builder for Typesense.</returns>
    [AspireExport]
    public static IResourceBuilder<TypesenseResource> WithHostPort(this IResourceBuilder<TypesenseResource> builder, int? port)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.WithEndpoint(TypesenseResource.PrimaryEndpointName, endpoint => endpoint.Port = port);
    }

    /// <summary>
    /// Adds a named volume for the data folder to a Typesense container resource.
    /// </summary>
    /// <param name="builder">The resource builder.</param>
    /// <param name="name">The name of the volume. Defaults to an auto-generated name based on the application and resource names.</param>
    /// <returns>The <see cref="IResourceBuilder{T}"/>.</returns>
    /// <remarks>
    /// <example>
    /// Add a Typesense container whose collections survive container restarts.
    /// <code lang="csharp">
    /// var builder = DistributedApplication.CreateBuilder(args);
    ///
    /// var typesense = builder.AddTypesense("typesense")
    ///   .WithDataVolume();
    ///
    /// builder.Build().Run();
    /// </code>
    /// </example>
    /// </remarks>
    [AspireExport]
    public static IResourceBuilder<TypesenseResource> WithDataVolume(this IResourceBuilder<TypesenseResource> builder, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder
            .WithVolume(name ?? VolumeNameGenerator.Generate(builder, "data"), PersistentDataDirectory)
            .WithEnvironment(DataDirectoryVariable, PersistentDataDirectory);
    }

    /// <summary>
    /// Adds a bind mount for the data folder to a Typesense container resource.
    /// </summary>
    /// <param name="builder">The resource builder.</param>
    /// <param name="source">The source directory on the host to mount into the container.</param>
    /// <returns>The <see cref="IResourceBuilder{T}"/>.</returns>
    /// <remarks>
    /// <example>
    /// Add a Typesense container that stores its data in a folder on the host.
    /// <code lang="csharp">
    /// var builder = DistributedApplication.CreateBuilder(args);
    ///
    /// var typesense = builder.AddTypesense("typesense")
    ///   .WithDataBindMount("./data/typesense");
    ///
    /// builder.Build().Run();
    /// </code>
    /// </example>
    /// </remarks>
    [AspireExport]
    public static IResourceBuilder<TypesenseResource> WithDataBindMount(this IResourceBuilder<TypesenseResource> builder, string source)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(source);

        return builder
            .WithBindMount(source, PersistentDataDirectory)
            .WithEnvironment(DataDirectoryVariable, PersistentDataDirectory);
    }
}
