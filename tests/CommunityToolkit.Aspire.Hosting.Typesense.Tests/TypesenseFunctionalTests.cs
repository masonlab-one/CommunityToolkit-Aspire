// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aspire.Components.Common.Tests;
using Aspire.Hosting;
using Aspire.Hosting.Utils;
using CommunityToolkit.Aspire.Testing;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CommunityToolkit.Aspire.Hosting.Typesense.Tests;

[RequiresDocker]
public class TypesenseFunctionalTests(ITestOutputHelper testOutputHelper)
{
    private const string CollectionName = "books";

    [Fact]
    public async Task VerifyTypesenseResource()
    {
        using var builder = TestDistributedApplicationBuilder.Create(testOutputHelper);

        var typesense = builder.AddTypesense("typesense");

        using var app = builder.Build();

        await app.StartAsync();

        var rns = app.Services.GetRequiredService<ResourceNotificationService>();
        await rns.WaitForResourceHealthyAsync(typesense.Resource.Name);

        using var client = await CreateClientAsync(typesense.Resource);

        await CreateTestDataAsync(client);
        await AssertBookIsSearchableAsync(client);

        // A wrong key must be rejected, which shows the generated key is the one in use.
        using var badClient = new HttpClient { BaseAddress = client.BaseAddress };
        badClient.DefaultRequestHeaders.Add("X-TYPESENSE-API-KEY", "wrong-key");
        var unauthorized = await badClient.GetAsync("/collections");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithDataShouldPersistStateBetweenUsages(bool useVolume)
    {
        string? volumeName = null;
        string? bindMountPath = null;

        try
        {
            using var builder1 = TestDistributedApplicationBuilder.Create(testOutputHelper);

            var typesense1 = builder1.AddTypesense("typesense");

            var apiKey = await typesense1.Resource.ApiKeyParameter.GetValueAsync(default);

            if (useVolume)
            {
                // Use a deterministic volume name to prevent them from exhausting the machines if deletion fails
                volumeName = VolumeNameGenerator.Generate(typesense1, nameof(WithDataShouldPersistStateBetweenUsages));

                // if the volume already exists (because of a crashing previous run), delete it
                DockerUtils.AttemptDeleteDockerVolume(volumeName, throwOnFailure: true);
                typesense1.WithDataVolume(volumeName);
            }
            else
            {
                bindMountPath = Directory.CreateTempSubdirectory().FullName;
                typesense1.WithDataBindMount(bindMountPath);
            }

            using (var app = builder1.Build())
            {
                await app.StartAsync();

                var rns = app.Services.GetRequiredService<ResourceNotificationService>();
                await rns.WaitForResourceHealthyAsync(typesense1.Resource.Name);

                try
                {
                    using var client = await CreateClientAsync(typesense1.Resource);
                    await CreateTestDataAsync(client);
                }
                finally
                {
                    // Stops the container, or the Volume would still be in use
                    await app.StopAsync();
                }
            }

            using var builder2 = TestDistributedApplicationBuilder.Create(testOutputHelper);
            builder2.Configuration["Parameters:apikey"] = apiKey;
            var apiKeyParameter2 = builder2.AddParameter("apikey");
            var typesense2 = builder2.AddTypesense("typesense", apiKeyParameter2);

            if (useVolume)
            {
                typesense2.WithDataVolume(volumeName);
            }
            else
            {
                typesense2.WithDataBindMount(bindMountPath!);
            }

            using (var app = builder2.Build())
            {
                await app.StartAsync();

                var rns = app.Services.GetRequiredService<ResourceNotificationService>();
                await rns.WaitForResourceHealthyAsync(typesense2.Resource.Name);

                try
                {
                    using var client = await CreateClientAsync(typesense2.Resource);
                    await AssertBookIsSearchableAsync(client);
                }
                finally
                {
                    // Stops the container, or the Volume would still be in use
                    await app.StopAsync();
                }
            }
        }
        finally
        {
            if (volumeName is not null)
            {
                DockerUtils.AttemptDeleteDockerVolume(volumeName);
            }

            if (bindMountPath is not null)
            {
                try
                {
                    Directory.Delete(bindMountPath, recursive: true);
                }
                catch
                {
                    // Don't fail test if we can't clean the temporary folder
                }
            }
        }
    }

    [Fact]
    public async Task VerifyWaitForOnTypesenseBlocksDependentResources()
    {
        var cts = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        using var builder = TestDistributedApplicationBuilder.Create(testOutputHelper);

        var healthCheckTcs = new TaskCompletionSource<HealthCheckResult>();
        builder.Services.AddHealthChecks().AddAsyncCheck("blocking_check", () => healthCheckTcs.Task);

        var resource = builder.AddTypesense("resource")
                              .WithHealthCheck("blocking_check");

        var dependentResource = builder.AddTypesense("dependentresource")
                                       .WaitFor(resource);

        using var app = builder.Build();

        var pendingStart = app.StartAsync(cts.Token);

        var rns = app.Services.GetRequiredService<ResourceNotificationService>();

        await rns.WaitForResourceAsync(resource.Resource.Name, KnownResourceStates.Running, cts.Token);

        await rns.WaitForResourceAsync(dependentResource.Resource.Name, KnownResourceStates.Waiting, cts.Token);

        healthCheckTcs.SetResult(HealthCheckResult.Healthy());

        await rns.WaitForResourceAsync(resource.Resource.Name, re => re.Snapshot.HealthStatus == HealthStatus.Healthy, cts.Token);

        await rns.WaitForResourceAsync(dependentResource.Resource.Name, KnownResourceStates.Running, cts.Token);

        await pendingStart;

        await app.StopAsync();
    }

    private static async Task<HttpClient> CreateClientAsync(TypesenseResource resource)
    {
        var uri = await resource.UriExpression.GetValueAsync(default);
        var apiKey = await resource.ApiKeyParameter.GetValueAsync(default);

        var client = new HttpClient { BaseAddress = new Uri(uri!) };
        client.DefaultRequestHeaders.Add("X-TYPESENSE-API-KEY", apiKey);
        return client;
    }

    private static async Task CreateTestDataAsync(HttpClient client)
    {
        var schema = new
        {
            name = CollectionName,
            fields = new object[]
            {
                new { name = "title", type = "string" },
                new { name = "year", type = "int32" },
            },
        };

        var created = await client.PostAsJsonAsync("/collections", schema);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var document = await client.PostAsJsonAsync($"/collections/{CollectionName}/documents", new { id = "1", title = "The Hobbit", year = 1937 });
        document.EnsureSuccessStatusCode();
    }

    private static async Task AssertBookIsSearchableAsync(HttpClient client)
    {
        using var result = await client.GetFromJsonAsync<JsonDocument>($"/collections/{CollectionName}/documents/search?q=hobbit&query_by=title");

        Assert.NotNull(result);
        Assert.Equal(1, result.RootElement.GetProperty("found").GetInt32());
        Assert.Equal("The Hobbit", result.RootElement.GetProperty("hits")[0].GetProperty("document").GetProperty("title").GetString());
    }
}
