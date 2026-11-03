using ForgeGate.Application.Chat;
using ForgeGate.Application.Chat.Providers;
using ForgeGate.Application.Chat.Routing.Capacity;
using ForgeGate.Application.Chat.Routing.Health;
using ForgeGate.Application.Chat.Routing.Resolution;
using ForgeGate.Application.Chat.Streaming;
using ForgeGate.Application.Providers;
using ForgeGate.Domain.Providers;
using ForgeGate.Infrastructure.Providers;
using ForgeGate.Infrastructure.Providers.OpenAICompatible;
using ForgeGate.Infrastructure.Providers.XKiro;
using ForgeGate.Infrastructure.Routing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;

namespace ForgeGate.IntegrationTests;

/// <summary>
/// Mandatory production-resolver integration tests for Provider Routing &amp; Dispatch S1.
/// Uses the real Infrastructure <see cref="ProviderResolver"/>, the real production DI graph,
/// the real orchestrators and controller, and controlled fake HTTP upstream handlers.
/// Requests are authenticated through the real ForgeGateApiKey authentication path using
/// in-memory key/tenant stores so the full authorized HTTP surface is exercised.
/// </summary>
public class ProviderResolverProductionIntegrationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public ProviderResolverProductionIntegrationTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task OpenAiRoute_DispatchesToOpenAiAdapter_ExactlyOnce()
    {
        var openAiInvocations = new List<HttpRequestMessage>();
        var openAiHandler = new TestHttpMessageHandler(
            request => openAiInvocations.Add(request),
            () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"id\":\"chatcmpl-test-1\",\"object\":\"chat.completion\",\"created\":1234567890,\"model\":\"gpt-4\",\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":\"Hello from OpenAI\"},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":1,\"completion_tokens\":2,\"total_tokens\":3}}",
                    Encoding.UTF8,
                    "application/json")
            });

        var (client, apiKey) = CreateClientWithRoutesAndHandlers(
            new List<ConfiguredRoute>
            {
                new ConfiguredRoute
                {
                    RequestedModelAlias = "gpt-4",
                    ModelRoute = ModelRoute.FromIds(
                        ProviderId.From("openai"),
                        LogicalModelId.From("gpt-4"),
                        ModelRouteId.From("openai:gpt-4")),
                    Enabled = true
                }
            },
            openAiHandler,
            new FailingTestHandler(),
            new FailingTestHandler());

        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/chat/completions");
        request.Content = new StringContent(
            "{\"model\":\"gpt-4\",\"messages\":[{\"role\":\"user\",\"content\":\"Hello\"}]}",
            Encoding.UTF8,
            "application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        var response = await client.SendAsync(request);

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(response.IsSuccessStatusCode, $"Expected 200, got {response.StatusCode}: {body}");
        Assert.Single(openAiInvocations);
        var json = System.Text.Json.JsonDocument.Parse(body);
        Assert.Equal("chat.completion", json.RootElement.GetProperty("object").GetString());
        Assert.Equal("gpt-4", json.RootElement.GetProperty("model").GetString());
        Assert.True(json.RootElement.GetProperty("choices").GetArrayLength() > 0);
    }

    [Fact]
    public async Task XkikoRoute_DispatchesToXkikoAdapter_ExactlyOnce()
    {
        var xKiroInvocations = new List<HttpRequestMessage>();
        var xKiroHandler = new TestHttpMessageHandler(
            request => xKiroInvocations.Add(request),
            () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"id\":\"chatcmpl-xkiro-1\",\"object\":\"chat.completion\",\"created\":1234567890,\"model\":\"minimax-m2.7\",\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":\"Hello from xKiro\"},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":1,\"completion_tokens\":2,\"total_tokens\":3}}",
                    Encoding.UTF8,
                    "application/json")
            });

        var (client, apiKey) = CreateClientWithRoutesAndHandlers(
            new List<ConfiguredRoute>
            {
                new ConfiguredRoute
                {
                    RequestedModelAlias = "minimax-m2.7",
                    ModelRoute = ModelRoute.FromIds(
                        ProviderId.From("xkiro"),
                        LogicalModelId.From("minimax-m2.7"),
                        ModelRouteId.From("xkiro:minimax-m2.7")),
                    Enabled = true
                }
            },
            new FailingTestHandler(),
            xKiroHandler,
            new FailingTestHandler());

        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/chat/completions");
        request.Content = new StringContent(
            "{\"model\":\"minimax-m2.7\",\"messages\":[{\"role\":\"user\",\"content\":\"Hello\"}]}",
            Encoding.UTF8,
            "application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        var response = await client.SendAsync(request);

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(response.IsSuccessStatusCode, $"Expected 200, got {response.StatusCode}: {body}");
        Assert.Single(xKiroInvocations);
        var json = System.Text.Json.JsonDocument.Parse(body);
        Assert.Equal("chat.completion", json.RootElement.GetProperty("object").GetString());
    }

    [Fact]
    public async Task UnknownProviderId_Returns500ProviderConfigurationError_WithoutUpstreamInvocation()
    {
        var openAiInvocations = new List<HttpRequestMessage>();
        var openAiHandler = new TestHttpMessageHandler(
            request => openAiInvocations.Add(request),
            () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"id\":\"chatcmpl-test-1\",\"object\":\"chat.completion\",\"created\":1234567890,\"model\":\"gpt-4\",\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":\"Hello from OpenAI\"},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":1,\"completion_tokens\":2,\"total_tokens\":3}}",
                    Encoding.UTF8,
                    "application/json")
            });

        var (client, apiKey) = CreateClientWithRoutesAndHandlers(
            new List<ConfiguredRoute>
            {
                new ConfiguredRoute
                {
                    RequestedModelAlias = "mystery-model",
                    ModelRoute = ModelRoute.FromIdsWithOptions(
                        ProviderId.From("mystery"),
                        LogicalModelId.From("mystery-model"),
                        ModelRouteId.From("mystery:mystery-model"),
                        providerNativeModelId: "mystery-model",
                        enabled: true,
                        capabilities: ModelCapability.None),
                    Enabled = true
                }
            },
            openAiHandler,
            new FailingTestHandler(),
            new FailingTestHandler());

        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/chat/completions");
        request.Content = new StringContent(
            "{\"model\":\"mystery-model\",\"messages\":[{\"role\":\"user\",\"content\":\"Hello\"}]}",
            Encoding.UTF8,
            "application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        var response = await client.SendAsync(request);

        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var json = System.Text.Json.JsonDocument.Parse(body);
        var error = json.RootElement.GetProperty("error");
        Assert.Equal("api_error", error.GetProperty("type").GetString());
        Assert.Equal("provider_configuration_error", error.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("message").GetString()));
        Assert.Empty(openAiInvocations);
        Assert.DoesNotContain("[DONE]", body);
    }

    [Fact]
    public async Task XkikoStreaming_RejectedWithJson500_NoStreamingInvocation()
    {
        var streamingInvocations = new List<HttpRequestMessage>();
        var streamingHandler = new TestHttpMessageHandler(
            request => streamingInvocations.Add(request),
            () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("data: {}\n\n", Encoding.UTF8, "text/event-stream")
            });

        var (client, apiKey) = CreateClientWithRoutesAndHandlers(
            new List<ConfiguredRoute>
            {
                new ConfiguredRoute
                {
                    RequestedModelAlias = "minimax-m2.7",
                    ModelRoute = ModelRoute.FromIds(
                        ProviderId.From("xkiro"),
                        LogicalModelId.From("minimax-m2.7"),
                        ModelRouteId.From("xkiro:minimax-m2.7")),
                    Enabled = true
                }
            },
            new FailingTestHandler(),
            new FailingTestHandler(),
            streamingHandler);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/chat/completions");
        request.Content = new StringContent(
            "{\"model\":\"minimax-m2.7\",\"messages\":[{\"role\":\"user\",\"content\":\"Hello\"}],\"stream\":true}",
            Encoding.UTF8,
            "application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        var response = await client.SendAsync(request);

        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var json = System.Text.Json.JsonDocument.Parse(body);
        var error = json.RootElement.GetProperty("error");
        Assert.Equal("provider_configuration_error", error.GetProperty("code").GetString());
        Assert.Empty(streamingInvocations);
        Assert.DoesNotContain("data:", body);
        Assert.DoesNotContain("[DONE]", body);
    }

    [Fact]
    public async Task KnownProviderId_WithWhitespaceAndMixedCase_ResolvesToOpenAi()
    {
        var openAiInvocations = new List<HttpRequestMessage>();
        var openAiHandler = new TestHttpMessageHandler(
            request => openAiInvocations.Add(request),
            () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"id\":\"chatcmpl-test-1\",\"object\":\"chat.completion\",\"created\":1234567890,\"model\":\"gpt-4\",\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":\"Hello from OpenAI\"},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":1,\"completion_tokens\":2,\"total_tokens\":3}}",
                    Encoding.UTF8,
                    "application/json")
            });

        var (client, apiKey) = CreateClientWithRoutesAndHandlers(
            new List<ConfiguredRoute>
            {
                new ConfiguredRoute
                {
                    RequestedModelAlias = "gpt-4",
                    ModelRoute = ModelRoute.FromIdsWithOptions(
                        ProviderId.From(" OpenAI "),
                        LogicalModelId.From("gpt-4"),
                        ModelRouteId.From("openai:gpt-4"),
                        providerNativeModelId: "gpt-4",
                        enabled: true,
                        capabilities: ModelCapability.None,
                        qualityTier: DeclaredQualityTier.Preferred),
                    Enabled = true
                }
            },
            openAiHandler,
            new FailingTestHandler(),
            new FailingTestHandler());

        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/chat/completions");
        request.Content = new StringContent(
            "{\"model\":\"gpt-4\",\"messages\":[{\"role\":\"user\",\"content\":\"Hello\"}]}",
            Encoding.UTF8,
            "application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        var response = await client.SendAsync(request);

        var body = await response.Content.ReadAsStringAsync();

        Assert.True(response.IsSuccessStatusCode, $"Expected 200, got {response.StatusCode}: {body}");
        Assert.Single(openAiInvocations);
    }

    [Fact]
    public async Task DispatchConfigurationFailure_ProvesZeroCapacityAcquisitionAndNoFallback()
    {
        // Route 1 (selected first): unknown provider, bounded capacity.
        // Route 2 (same alias, same quality tier): a healthy-looking OpenAI route that would
        // succeed if any fallback were attempted after the terminal configuration failure.
        var unknownRoute = ModelRoute.FromIdsWithOptions(
            ProviderId.From("mystery"),
            LogicalModelId.From("mystery-model"),
            ModelRouteId.From("mystery:mystery-model"),
            providerNativeModelId: "mystery-model",
            enabled: true,
            capabilities: ModelCapability.None,
            maxConcurrentExecutions: 1);

        var observation = new DispatchObservation();

        var openAiInvocations = new List<HttpRequestMessage>();
        var openAiHandler = new TestHttpMessageHandler(
            request => openAiInvocations.Add(request),
            () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"id\":\"chatcmpl-test-1\",\"object\":\"chat.completion\",\"created\":1234567890,\"model\":\"gpt-4\",\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":\"Hello from OpenAI\"},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":1,\"completion_tokens\":2,\"total_tokens\":3}}",
                    Encoding.UTF8,
                    "application/json")
            });

        var xKiroInvocations = new List<HttpRequestMessage>();
        var xKiroHandler = new TestHttpMessageHandler(
            request => xKiroInvocations.Add(request),
            () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            });

        var streamingInvocations = new List<HttpRequestMessage>();
        var streamingHandler = new TestHttpMessageHandler(
            request => streamingInvocations.Add(request),
            () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("data: [DONE]\n\n", Encoding.UTF8, "text/event-stream")
            });

        var (client, apiKey) = CreateClientWithRoutesAndHandlers(
            new List<ConfiguredRoute>
            {
                new ConfiguredRoute
                {
                    RequestedModelAlias = "mystery-model",
                    QualityTier = DeclaredQualityTier.Preferred,
                    MaxConcurrentExecutions = 1,
                    ModelRoute = unknownRoute,
                    Enabled = true
                },
                new ConfiguredRoute
                {
                    RequestedModelAlias = "mystery-model",
                    QualityTier = DeclaredQualityTier.Preferred,
                    ModelRoute = ModelRoute.FromIdsWithOptions(
                        ProviderId.From("openai"),
                        LogicalModelId.From("mystery-model"),
                        ModelRouteId.From("openai:mystery-model"),
                        providerNativeModelId: "gpt-4",
                        enabled: true,
                        capabilities: ModelCapability.None,
                        qualityTier: DeclaredQualityTier.Preferred),
                    Enabled = true
                }
            },
            openAiHandler,
            xKiroHandler,
            streamingHandler,
            registerCapacityAndHealthSpies: true,
            observation: observation);

        var before = observation.Capacity.GetSnapshot(unknownRoute);
        Assert.True(before.IsBounded);
        Assert.Equal(1, before.MaxConcurrentExecutions.GetValueOrDefault());
        Assert.Equal(0, before.ActiveExecutions);

        // Guard against a false-positive zero: the derived production host must actually use the spy
        // as both the acquisition coordinator and the read-only state provider.
        Assert.Same(observation.Capacity, observation.Factory!.Services.GetRequiredService<IRouteCapacityCoordinator>());
        Assert.Same(observation.Capacity, observation.Factory.Services.GetRequiredService<IRouteCapacityStateProvider>());

        var canonicalRequest = new CanonicalChatRequest
        {
            RequestedModel = "mystery-model",
            Messages = new List<CanonicalChatMessage>
            {
                new() { Role = "user", Content = "Hello" }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/chat/completions");
        request.Content = new StringContent(
            "{\"model\":\"mystery-model\",\"messages\":[{\"role\":\"user\",\"content\":\"Hello\"}]}",
            Encoding.UTF8,
            "application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        // 1-5: the selected route's provider resolution fails terminally as a model-route configuration failure.
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = System.Text.Json.JsonDocument.Parse(body);
        var error = json.RootElement.GetProperty("error");
        Assert.Equal("api_error", error.GetProperty("type").GetString());
        Assert.Equal("provider_configuration_error", error.GetProperty("code").GetString());

        using var scope = observation.Factory!.Services.CreateScope();

        // Prove the same production resolver selects the unknown-provider route first (not the OpenAI fallback).
        var routeResolver = scope.ServiceProvider.GetRequiredService<IRouteResolver>();
        var routeResolution = await routeResolver.ResolveAsync(canonicalRequest, CancellationToken.None);
        Assert.True(routeResolution.IsSuccess);
        Assert.Equal(unknownRoute.ModelRouteId, routeResolution.Route!.ModelRouteId);

        // Prove the production resolver classifies the failure exactly as required.
        var providerResolver = scope.ServiceProvider.GetRequiredService<IProviderResolver>();
        Assert.IsType<ProviderResolver>(providerResolver);
        var providerResolution = providerResolver.ResolveChatCompletionProvider(unknownRoute);
        Assert.False(providerResolution.IsSuccess);
        var failure = providerResolution.FailureValue!;
        Assert.Equal(ProviderFailureCategory.ProviderConfigurationFailure, failure.Category);
        Assert.Equal(ProviderFailureRetryability.NotRetryable, failure.Retryability);
        Assert.Equal(ProviderFailureScope.ModelRoute, failure.Scope);

        // Prove the production ChatExecutionService (same DI host, same capacity spy) returns that same
        // terminal failure and still performs zero acquisition attempts through the real production path.
        var executionService = scope.ServiceProvider.GetRequiredService<ChatExecutionService>();
        var executionOutcome = await executionService.ExecuteAsync(canonicalRequest, unknownRoute, CancellationToken.None);
        Assert.False(executionOutcome.IsSuccess);
        Assert.Equal(ProviderFailureCategory.ProviderConfigurationFailure, executionOutcome.FailureValue!.Category);
        Assert.Equal(ProviderFailureRetryability.NotRetryable, executionOutcome.FailureValue.Retryability);
        Assert.Equal(ProviderFailureScope.ModelRoute, executionOutcome.FailureValue.Scope);

        // 6: exactly zero attempted acquisitions (not merely zero active reservations).
        Assert.Equal(0, observation.Capacity.AttemptCount);

        // 7: no upstream handler invoked, including the eligible fallback route.
        Assert.Empty(openAiInvocations);
        Assert.Empty(xKiroInvocations);
        Assert.Empty(streamingInvocations);

        // 8: no health feedback recorded.
        Assert.Equal(0, observation.HealthFeedback.SuccessCount);
        Assert.Equal(0, observation.HealthFeedback.FailureCount);

        var after = observation.Capacity.GetSnapshot(unknownRoute);
        Assert.True(after.IsBounded);
        Assert.Equal(0, after.ActiveExecutions);

        var healthProvider = observation.Factory.Services.GetRequiredService<IRouteHealthStateProvider>();
        Assert.Equal(RouteHealthStatus.Unknown, healthProvider.GetHealth(unknownRoute.ModelRouteId));

        // 9: no fallback route attempted; the OpenAI fallback remains untouched.
        Assert.Empty(openAiInvocations);
    }

    [Fact]
    public async Task UnknownProviderId_DoesNotFallbackToSecondEligibleProvider()
    {
        var openAiInvocations = new List<HttpRequestMessage>();
        var openAiHandler = new TestHttpMessageHandler(
            request => openAiInvocations.Add(request),
            () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"id\":\"chatcmpl-test-1\",\"object\":\"chat.completion\",\"created\":1234567890,\"model\":\"gpt-4\",\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":\"Hello from OpenAI\"},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":1,\"completion_tokens\":2,\"total_tokens\":3}}",
                    Encoding.UTF8,
                    "application/json")
            });

        var (client, apiKey) = CreateClientWithRoutesAndHandlers(
            new List<ConfiguredRoute>
            {
                new ConfiguredRoute
                {
                    RequestedModelAlias = "gpt-4",
                    ModelRoute = ModelRoute.FromIdsWithOptions(
                        ProviderId.From("mystery"),
                        LogicalModelId.From("gpt-4"),
                        ModelRouteId.From("mystery:gpt-4"),
                        providerNativeModelId: "mystery-model",
                        enabled: true,
                        capabilities: ModelCapability.None,
                        qualityTier: DeclaredQualityTier.Preferred),
                    Enabled = true
                },
                new ConfiguredRoute
                {
                    RequestedModelAlias = "gpt-4",
                    ModelRoute = ModelRoute.FromIdsWithOptions(
                        ProviderId.From("openai"),
                        LogicalModelId.From("gpt-4"),
                        ModelRouteId.From("openai:gpt-4"),
                        providerNativeModelId: "gpt-4",
                        enabled: true,
                        capabilities: ModelCapability.None,
                        qualityTier: DeclaredQualityTier.Preferred),
                    Enabled = true
                }
            },
            openAiHandler,
            new FailingTestHandler(),
            new FailingTestHandler());

        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/chat/completions");
        request.Content = new StringContent(
            "{\"model\":\"gpt-4\",\"messages\":[{\"role\":\"user\",\"content\":\"Hello\"}]}",
            Encoding.UTF8,
            "application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        var response = await client.SendAsync(request);

        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var json = System.Text.Json.JsonDocument.Parse(body);
        var error = json.RootElement.GetProperty("error");
        Assert.Equal("provider_configuration_error", error.GetProperty("code").GetString());
        Assert.Empty(openAiInvocations);
    }

    [Fact]
    public void ProductionResolver_ResolvesInRealProductionDi()
    {
        using var scope = _factory.Services.CreateScope();

        var resolver = scope.ServiceProvider.GetRequiredService<IProviderResolver>();
        Assert.IsType<ProviderResolver>(resolver);

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ChatExecutionService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ForgeGate.Application.Chat.Execution.IChatCompletionOrchestrator>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IStreamingChatCompletionOrchestrator>());

        Assert.Null(scope.ServiceProvider.GetService<ForgeGate.Application.Chat.Streaming.IStreamingChatCompletionProvider>());
        Assert.Null(scope.ServiceProvider.GetService<ForgeGate.Application.Chat.IChatCompletionProvider>());
    }

    [Fact]
    public async Task OpenAiStreamingRoute_SuccessThroughRealProductionDi_ReturnsSse()
    {
        string? upstreamRequestBody = null;
        var streamingInvocations = new List<HttpRequestMessage>();
        var streamingHandler = new TestHttpMessageHandler(
            request =>
            {
                streamingInvocations.Add(request);
                upstreamRequestBody = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult();
            },
            () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(OpenAiStreamingSseBody, Encoding.UTF8, "text/event-stream")
            });

        var openAiInvocations = new List<HttpRequestMessage>();
        var openAiHandler = new TestHttpMessageHandler(
            request => openAiInvocations.Add(request),
            () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            });

        var xKiroInvocations = new List<HttpRequestMessage>();
        var xKiroHandler = new TestHttpMessageHandler(
            request => xKiroInvocations.Add(request),
            () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            });

        var (client, apiKey) = CreateClientWithRoutesAndHandlers(
            new List<ConfiguredRoute>
            {
                new ConfiguredRoute
                {
                    RequestedModelAlias = "gpt-4",
                    QualityTier = DeclaredQualityTier.Preferred,
                    ModelRoute = ModelRoute.FromIdsWithOptions(
                        ProviderId.From("openai"),
                        LogicalModelId.From("gpt-4"),
                        ModelRouteId.From("openai:gpt-4"),
                        providerNativeModelId: "gpt-4",
                        enabled: true,
                        capabilities: ModelCapability.None,
                        qualityTier: DeclaredQualityTier.Preferred),
                    Enabled = true
                }
            },
            openAiHandler,
            xKiroHandler,
            streamingHandler);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/chat/completions");
        request.Content = new StringContent(
            "{\"model\":\"gpt-4\",\"messages\":[{\"role\":\"user\",\"content\":\"Hello\"}],\"stream\":true}",
            Encoding.UTF8,
            "application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);

        // 1-5 and 11: successful OpenAI streaming dispatch, no other handler and no fallback.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        Assert.Single(streamingInvocations);
        Assert.Empty(openAiInvocations);
        Assert.Empty(xKiroInvocations);

        // Read the complete SSE body; if the response aborts, report the observed bytes and cause.
        var body = await ReadBodyCapturingStreamingFailureAsync(response);

        // 6: the upstream request targeted the selected OpenAI route with stream enabled.
        Assert.NotNull(upstreamRequestBody);
        using (var upstreamJson = System.Text.Json.JsonDocument.Parse(upstreamRequestBody!))
        {
            Assert.Equal("gpt-4", upstreamJson.RootElement.GetProperty("Model").GetString());
            Assert.True(upstreamJson.RootElement.GetProperty("Stream").GetBoolean());
        }

        // 7-10: parse the emitted SSE sequence instead of searching the whole body.
        var events = ParseSseEvents(body);
        Assert.NotEmpty(events);

        var dataEvents = events.Where(e => e.Data.Length > 0).ToList();
        Assert.True(dataEvents.Count >= 3, $"Expected at least 3 SSE data events, got {dataEvents.Count}. Body: {body}");

        // 9: exactly one terminal [DONE], and it is the final event.
        Assert.Equal(1, dataEvents.Count(e => e.Data == "[DONE]"));
        Assert.Equal("[DONE]", dataEvents[^1].Data);

        var jsonEvents = dataEvents.Where(e => e.Data != "[DONE]").ToList();
        var contentDeltas = new List<string>();
        string? finishReason = null;
        string? selectedModel = null;

        foreach (var sseEvent in jsonEvents)
        {
            Assert.True(sseEvent.Event is null or "message", $"Unexpected SSE event name: {sseEvent.Event}");
            using var json = System.Text.Json.JsonDocument.Parse(sseEvent.Data);
            var root = json.RootElement;
            Assert.Equal("chat.completion.chunk", root.GetProperty("object").GetString());
            selectedModel = root.GetProperty("model").GetString();

            var choice = root.GetProperty("choices")[0];
            if (choice.TryGetProperty("delta", out var delta) &&
                delta.TryGetProperty("content", out var content) &&
                content.ValueKind == System.Text.Json.JsonValueKind.String)
            {
                contentDeltas.Add(content.GetString()!);
            }

            if (choice.TryGetProperty("finish_reason", out var reason) &&
                reason.ValueKind == System.Text.Json.JsonValueKind.String)
            {
                finishReason = reason.GetString();
            }
        }

        Assert.Equal("gpt-4", selectedModel);
        Assert.Equal(new[] { "Hello from OpenAI" }, contentDeltas);
        Assert.Equal("Hello from OpenAI", string.Concat(contentDeltas));

        // 8: a single terminal completion chunk with finish_reason stop.
        Assert.Equal("stop", finishReason);
        Assert.Equal(1, jsonEvents.Count(e => e.Data.Contains("\"finish_reason\":\"stop\"")));

        // 10: no configuration failure and no error envelope.
        Assert.DoesNotContain("provider_configuration_error", body);
        Assert.DoesNotContain("\"error\"", body);

        // The fake upstream fixture itself matched the adapter contract and contained one [DONE].
        Assert.Equal(1, CountOccurrences(OpenAiStreamingSseBody, "[DONE]"));
    }

    private static async Task<string> ReadBodyCapturingStreamingFailureAsync(HttpResponseMessage response)
    {
        await using var stream = await response.Content.ReadAsStreamAsync();
        using var observed = new MemoryStream();
        var buffer = new byte[4096];

        try
        {
            int read;
            while ((read = await stream.ReadAsync(buffer)) > 0)
            {
                observed.Write(buffer, 0, read);
            }
        }
        catch (Exception ex)
        {
            var partialBody = Encoding.UTF8.GetString(observed.ToArray());
            Assert.Fail(
                $"The streaming response failed before completing. Observed {observed.Length} body bytes: <<<{partialBody}>>>. " +
                $"Cause: {ex.GetType().FullName}: {ex.Message}");
        }

        return Encoding.UTF8.GetString(observed.ToArray());
    }

    private readonly record struct SseEvent(string? Event, string Data);

    private static IReadOnlyList<SseEvent> ParseSseEvents(string body)
    {
        var events = new List<SseEvent>();
        string? currentEvent = null;
        var dataLines = new List<string>();

        foreach (var rawLine in body.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');

            if (line.Length == 0)
            {
                if (dataLines.Count > 0)
                {
                    events.Add(new SseEvent(currentEvent, string.Join("\n", dataLines)));
                    dataLines.Clear();
                }

                currentEvent = null;
                continue;
            }

            if (line.StartsWith("event:", StringComparison.Ordinal))
            {
                currentEvent = line.Substring(6).Trim();
            }
            else if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                dataLines.Add(line.Substring(5).TrimStart());
            }
        }

        if (dataLines.Count > 0)
        {
            events.Add(new SseEvent(currentEvent, string.Join("\n", dataLines)));
        }

        return events;
    }

    private static int CountOccurrences(string value, string token)
    {
        int count = 0;
        int index = 0;
        while ((index = value.IndexOf(token, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += token.Length;
        }

        return count;
    }

    private const string OpenAiStreamingSseBody =
        "event: message\n" +
        "data: {\"id\":\"chatcmpl-stream-1\",\"object\":\"chat.completion.chunk\",\"created\":1234567890,\"model\":\"gpt-4\",\"choices\":[{\"index\":0,\"delta\":{\"content\":\"Hello from OpenAI\"},\"finish_reason\":null}]}\n" +
        "\n" +
        "event: message\n" +
        "data: {\"id\":\"chatcmpl-stream-1\",\"object\":\"chat.completion.chunk\",\"created\":1234567890,\"model\":\"gpt-4\",\"choices\":[{\"index\":0,\"delta\":{},\"finish_reason\":\"stop\"}]}\n" +
        "\n" +
        "data: [DONE]\n" +
        "\n";

    private (HttpClient Client, string ApiKey) CreateClientWithRoutesAndHandlers(
        IReadOnlyList<ConfiguredRoute> routes,
        HttpMessageHandler openAiHandler,
        HttpMessageHandler xKiroHandler,
        HttpMessageHandler streamingHandler,
        bool registerCapacityAndHealthSpies = false,
        DispatchObservation? observation = null)
    {
        var apiKeyStore = new InMemoryApiKeyStore();
        var tenantStore = new InMemoryTenantStore();
        var (plaintextKey, keyDigest) = ApiKeyGenerator.GenerateApiKey();
        apiKeyStore.AddKey("test-tenant-1", "test-user-1", "S1 Production Resolver Test Key", keyDigest, null, null);
        tenantStore.SetActive("test-tenant-1", true);

        if (registerCapacityAndHealthSpies && observation == null)
        {
            observation = new DispatchObservation();
        }

        var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IApiKeyStore>(apiKeyStore);
                services.AddSingleton<IForgeGateTenantStore>(tenantStore);

                if (registerCapacityAndHealthSpies)
                {
                    // Replace only the capacity coordinator and health feedback with recording decorators.
                    // The resolver, ChatExecutionService, orchestrators and typed HttpClient registrations
                    // remain the real production graph. The decorators delegate to the real implementations.
                    services.AddSingleton<IRouteCapacityCoordinator>(observation!.Capacity);
                    services.AddSingleton<IRouteCapacityStateProvider>(observation.Capacity);
                    services.AddSingleton(observation.HealthFeedback);
                    services.AddScoped<IRouteHealthFeedback>(sp => new RecordingHealthFeedback(
                        new RouteHealthFeedback(sp.GetRequiredService<IRouteHealthStateProvider>()),
                        sp.GetRequiredService<HealthFeedbackRecorder>()));
                }

                var currentConfig = services.FirstOrDefault(d => d.ServiceType == typeof(IConfigureOptions<RoutingConfiguration>));
                if (currentConfig != null)
                {
                    services.Remove(currentConfig);
                }

                services.AddOptions<RoutingConfiguration>()
                    .Configure<IConfiguration>((config, configuration) =>
                    {
                        config.Routes = routes.ToList();
                    });

                services.AddHttpClient<OpenAIChatCompletionProvider>()
                    .ConfigurePrimaryHttpMessageHandler(() => openAiHandler);
                services.AddHttpClient<XKiroChatCompletionProvider>()
                    .ConfigurePrimaryHttpMessageHandler(() => xKiroHandler);
                services.AddHttpClient<OpenAIStreamingChatCompletionProvider>()
                    .ConfigurePrimaryHttpMessageHandler(() => streamingHandler);
            });
        });

        if (observation != null)
        {
            observation.Factory = factory;
        }

        return (factory.CreateClient(), plaintextKey);
    }

    /// <summary>
    /// Minimal in-memory API key store used to satisfy the real ForgeGateApiKey
    /// authentication scheme inside the test host without touching production code.
    /// </summary>
    private sealed class InMemoryApiKeyStore : IApiKeyStore
    {
        private readonly Dictionary<string, ApiKeyAuthResult> _keys = new();

        public void AddKey(
            string tenantId,
            string createdByUserId,
            string name,
            string keyDigest,
            DateTime? expiresAt,
            DateTime? revokedAt,
            string? keyId = null)
        {
            _keys[keyDigest] = new ApiKeyAuthResult
            {
                TenantId = tenantId,
                Id = keyId ?? Guid.NewGuid().ToString(),
                CreatedByUserId = createdByUserId,
                CreatedAt = DateTime.UtcNow,
                ExpiresAt = expiresAt,
                RevokedAt = revokedAt
            };
        }

        public Task<(string plaintextKey, string keyDigest)> CreateAsync(
            string tenantId,
            string createdByUserId,
            string name,
            CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException();
        }

        public Task<ApiKeyAuthResult?> FindByDigestAsync(string keyDigest, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_keys.TryGetValue(keyDigest, out var result) ? result : null);
        }

        public Task<IReadOnlyCollection<ApiKeyMetadata>> ListByTenantAsync(
            string tenantId,
            string actorUserId,
            CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException();
        }

        public Task<bool> RevokeAsync(
            string tenantId,
            string keyId,
            string actorUserId,
            CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException();
        }

        public Task<KeyStatus> CheckStatusAsync(string keyDigest, CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException();
        }
    }

    /// <summary>
    /// Minimal in-memory tenant store used to satisfy the real ForgeGateApiKey
    /// authentication scheme inside the test host without touching production code.
    /// </summary>
    private sealed class InMemoryTenantStore : IForgeGateTenantStore
    {
        private readonly Dictionary<string, bool> _tenantActiveStatus = new();

        public void SetActive(string tenantId, bool isActive)
        {
            _tenantActiveStatus[tenantId] = isActive;
        }

        public Task<bool> IsTenantActiveAsync(string tenantId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_tenantActiveStatus.TryGetValue(tenantId, out var isActive) && isActive);
        }
    }

    /// <summary>
    /// Test-only observation bundle for the G7 dispatch-configuration-failure evidence.
    /// Holds the real in-memory capacity coordinator wrapped by a recording decorator and a
    /// thread-safe health-feedback recorder shared by every request scope in the derived host.
    /// </summary>
    private sealed class DispatchObservation
    {
        public RecordingCapacityCoordinator Capacity { get; } =
            new(new InMemoryRouteCapacityCoordinator());

        public HealthFeedbackRecorder HealthFeedback { get; } = new();

        public WebApplicationFactory<Program>? Factory { get; set; }
    }

    /// <summary>
    /// Test-only decorator that counts every attempted capacity acquisition while delegating to the
    /// real <see cref="InMemoryRouteCapacityCoordinator"/>. It also forwards read-only state queries so
    /// the route resolver and the test observe the same underlying capacity state (G7).
    /// </summary>
    private sealed class RecordingCapacityCoordinator : IRouteCapacityCoordinator, IRouteCapacityStateProvider
    {
        private readonly InMemoryRouteCapacityCoordinator _inner;
        private int _attemptCount;

        public int AttemptCount => Volatile.Read(ref _attemptCount);

        public RecordingCapacityCoordinator(InMemoryRouteCapacityCoordinator inner)
        {
            _inner = inner;
        }

        public Task<RouteCapacityAcquireResult> TryAcquireAsync(ModelRoute route, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _attemptCount);
            return _inner.TryAcquireAsync(route, cancellationToken);
        }

        public RouteCapacitySnapshot GetSnapshot(ModelRoute route) => _inner.GetSnapshot(route);
    }

    /// <summary>
    /// Thread-safe counter shared by the scoped health-feedback decorators.
    /// </summary>
    private sealed class HealthFeedbackRecorder
    {
        private int _successCount;
        private int _failureCount;

        public int SuccessCount => Volatile.Read(ref _successCount);
        public int FailureCount => Volatile.Read(ref _failureCount);

        public void RecordSuccess() => Interlocked.Increment(ref _successCount);
        public void RecordFailure() => Interlocked.Increment(ref _failureCount);
    }

    /// <summary>
    /// Test-only decorator that records health feedback invocations while delegating to the real feedback service.
    /// Used to prove that dispatch configuration failures do not degrade route health (G7/G8).
    /// </summary>
    private sealed class RecordingHealthFeedback : IRouteHealthFeedback
    {
        private readonly IRouteHealthFeedback _inner;
        private readonly HealthFeedbackRecorder _recorder;

        public RecordingHealthFeedback(IRouteHealthFeedback inner, HealthFeedbackRecorder recorder)
        {
            _inner = inner;
            _recorder = recorder;
        }

        public void RecordSuccess(ModelRoute route)
        {
            _recorder.RecordSuccess();
            _inner.RecordSuccess(route);
        }

        public void RecordFailure(ModelRoute route, ProviderFailure failure)
        {
            _recorder.RecordFailure();
            _inner.RecordFailure(route, failure);
        }
    }
}
