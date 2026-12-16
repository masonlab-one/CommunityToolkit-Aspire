// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Net.Sockets;
using Aspire.Hosting;
using CommunityToolkit.Aspire.Testing;

namespace CommunityToolkit.Aspire.Hosting.Typesense.Tests;

public class AddTypesenseTests
{
    [Fact]
    public async Task AddTypesenseContainerWithDefaultsAddsAnnotationMetadata()
    {
        var appBuilder = DistributedApplication.CreateBuilder();

        var typesense = appBuilder.AddTypesense("typesense");

        using var app = appBuilder.Build();

        var appModel = app.Services.GetRequiredService<DistributedApplicationModel>();

        var containerResource = Assert.Single(appModel.Resources.OfType<TypesenseResource>());
        Assert.Equal("typesense", containerResource.Name);

        var primaryEndpoint = Assert.Single(containerResource.Annotations.OfType<EndpointAnnotation>());
        Assert.Equal(8108, primaryEndpoint.TargetPort);
        Assert.False(primaryEndpoint.IsExternal);
        Assert.Equal("http", primaryEndpoint.Name);
        Assert.Null(primaryEndpoint.Port);
        Assert.Equal(ProtocolType.Tcp, primaryEndpoint.Protocol);
        Assert.Equal("http", primaryEndpoint.Transport);
        Assert.Equal("http", primaryEndpoint.UriScheme);

        var containerAnnotation = Assert.Single(containerResource.Annotations.OfType<ContainerImageAnnotation>());
        Assert.Equal(TypesenseContainerImageTags.Tag, containerAnnotation.Tag);
        Assert.Equal(TypesenseContainerImageTags.Image, containerAnnotation.Image);
        Assert.Equal(TypesenseContainerImageTags.Registry, containerAnnotation.Registry);

        var config = await typesense.Resource.GetEnvironmentVariablesAsync();

        Assert.Equal(2, config.Count);
        Assert.False(string.IsNullOrEmpty(config["TYPESENSE_API_KEY"]));
        Assert.Equal("/tmp", config["TYPESENSE_DATA_DIR"]);
    }

    [Fact]
    public async Task AddTypesenseUsesProvidedApiKeyAndPort()
    {
        var appBuilder = DistributedApplication.CreateBuilder();
        appBuilder.Configuration["Parameters:apikey"] = "local-dev-key";
        var apiKey = appBuilder.AddParameter("apikey");

        var typesense = appBuilder.AddTypesense("typesense", apiKey, port: 18108);

        using var app = appBuilder.Build();

        var endpoint = Assert.Single(typesense.Resource.Annotations.OfType<EndpointAnnotation>());
        Assert.Equal(18108, endpoint.Port);

        var config = await typesense.Resource.GetEnvironmentVariablesAsync();
        Assert.Equal("local-dev-key", config["TYPESENSE_API_KEY"]);
    }

    [Fact]
    public void WithHostPortSetsEndpointPort()
    {
        var appBuilder = DistributedApplication.CreateBuilder();

        var typesense = appBuilder.AddTypesense("typesense").WithHostPort(18109);

        var endpoint = Assert.Single(typesense.Resource.Annotations.OfType<EndpointAnnotation>());
        Assert.Equal(18109, endpoint.Port);
    }

    [Fact]
    public async Task TypesenseCreatesConnectionString()
    {
        var appBuilder = DistributedApplication.CreateBuilder();
        var typesense = appBuilder
            .AddTypesense("typesense")
            .WithEndpoint("http", e => e.AllocatedEndpoint = new AllocatedEndpoint(e, "localhost", 27020));

        using var app = appBuilder.Build();

        var appModel = app.Services.GetRequiredService<DistributedApplicationModel>();

        var connectionStringResource = Assert.Single(appModel.Resources.OfType<TypesenseResource>()) as IResourceWithConnectionString;
        var connectionString = await connectionStringResource.GetConnectionStringAsync();

        Assert.Equal($"Endpoint=http://localhost:27020;ApiKey={await typesense.Resource.ApiKeyParameter.GetValueAsync(default)}", connectionString);
        Assert.Equal("Endpoint=http://{typesense.bindings.http.host}:{typesense.bindings.http.port};ApiKey={typesense-apiKey.value}", connectionStringResource.ConnectionStringExpression.ValueExpression);
    }

    [Fact]
    public async Task GeneratedApiKeyHasNoConnectionStringSeparators()
    {
        var appBuilder = DistributedApplication.CreateBuilder();

        var typesense = appBuilder.AddTypesense("typesense");

        // A ';' or '=' in the key would break parsing of the connection string.
        var apiKey = await typesense.Resource.ApiKeyParameter.GetValueAsync(default);
        Assert.Matches("^[A-Za-z0-9]+$", apiKey);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithDataMountsDataDirectoryAndPointsTypesenseAtIt(bool useVolume)
    {
        var appBuilder = DistributedApplication.CreateBuilder();

        var typesense = appBuilder.AddTypesense("typesense");

        if (useVolume)
        {
            typesense.WithDataVolume("typesense-data");
        }
        else
        {
            typesense.WithDataBindMount("typesense-data");
        }

        var mount = Assert.Single(typesense.Resource.Annotations.OfType<ContainerMountAnnotation>());
        Assert.Equal("/data", mount.Target);
        Assert.Equal(useVolume ? ContainerMountType.Volume : ContainerMountType.BindMount, mount.Type);

        var config = await typesense.Resource.GetEnvironmentVariablesAsync();
        Assert.Equal("/data", config["TYPESENSE_DATA_DIR"]);
    }

    [Fact]
    public void ResourceExposesConnectionProperties()
    {
        var appBuilder = DistributedApplication.CreateBuilder();

        var typesense = appBuilder.AddTypesense("typesense");

        var properties = ((IResourceWithConnectionString)typesense.Resource).GetConnectionProperties().Select(p => p.Key);

        Assert.Equal(["Host", "Port", "ApiKey", "Uri"], properties);
    }
}
