using Hartsy.Extensions.APIBackends.Backends;
using Hartsy.Extensions.APIBackends.Models;
using Hartsy.Extensions.APIBackends.Providers;
using Newtonsoft.Json.Linq;
using SwarmUI.Accounts;
using SwarmUI.Core;
using SwarmUI.Backends;
using SwarmUI.Text2Image;
using SwarmUI.WebAPI;
using Xunit;

namespace Hartsy.Extensions.APIBackends.Tests;

// Swarm's account store, model registry and parameter registry are process-wide.
public sealed class TestHost : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("api-backends-");

    public TestHost()
    {
        Program.DataDir = folder.FullName;
        Program.T2IModelSets["Stable-Diffusion"] = new() { ModelType = "Stable-Diffusion" };
        T2IParamTypes.RegisterDefaults();
        Program.Backends = new();
        Program.Sessions = new();
        new SwarmUIAPIBackends().OnInit();
        Program.Sessions.ApplyDefaultPermissions();
    }

    public void Dispose()
    {
        Program.Sessions.Shutdown();
        folder.Delete(true);
    }
}

public sealed partial class BackendTests : IClassFixture<TestHost>
{
    [Fact]
    public void AllProvidersHaveBuildersAndKnownFamilies()
    {
        APIProviderRegistry registry = APIProviderRegistry.Instance;
        Assert.Equal(new[] { "bfl_api", "fal_api", "google_api", "grok_api", "ideogram_api", "openai_api" },
            registry.ProviderDefs.Keys.Order().ToArray());
        Assert.Empty(ModelCapabilities.UnknownFamilies(registry.ModelsByFullName.Values));
        foreach (ProviderDefinition provider in registry.ProviderDefs.Values)
        {
            Assert.NotNull(RequestBuilderFactory.GetBuilder(provider.Id));
            Assert.NotEmpty(provider.Models);
            foreach (ModelDefinition model in provider.Models)
            {
                Assert.Same(model, registry.ModelsByFullName[model.GetFullName(provider.ModelPrefix)]);
            }
        }
    }

    [Theory]
    [InlineData("openai_api", "https://api.openai.com/v1/images/edits", "/v1/images/generations", "/v1/images/edits")]
    [InlineData("grok_api", "https://api.x.ai/v1/videos/extensions", "", "/v1/videos/extensions")]
    [InlineData("google_api", "https://generativelanguage.googleapis.com/v1beta/interactions", "/v1beta/models", "/v1beta/interactions")]
    [InlineData("fal_api", "https://fal.run/fal-ai/flux/dev", "/", "/fal-ai/flux/dev")]
    [InlineData("bfl_api", "https://api.bfl.ai/v1/flux-dev", "", "/v1/flux-dev")]
    [InlineData("ideogram_api", "https://api.ideogram.ai/remix", "/generate", "/remix")]
    public void CustomProviderKeepsAlternateRoutesOnProxy(string id, string endpoint, string suffix, string expected)
    {
        string defaultUrl = APIProviderRegistry.Instance.ProviderDefs[id].BaseUrl;
        const string proxy = "http://localhost:7802/proxy";
        Assert.Equal(endpoint, DynamicAPIBackend.ResolveEndpoint(defaultUrl, endpoint, ""));
        Assert.Equal(proxy + expected, DynamicAPIBackend.ResolveEndpoint(defaultUrl, endpoint, proxy + suffix));
    }

    [Theory]
    [InlineData("bfl_api", "polling_url", "http://localhost:7802/result")]
    [InlineData("grok_api", "request_id", "local-job")]
    public async Task InterruptStopsJobPolling(string id, string field, string value)
    {
        RequestConfig config = APIProviderRegistry.Instance.Providers[id].RequestConfig;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => config.ProcessResponse(
            new JObject { [field] = value }, new Uri("http://localhost:7802/v1/videos/generations"),
            "test-only", new CancellationToken(true)));
    }

    [Fact]
    public void ImageRequestKeepsPromptSizeAndCount()
    {
        T2IParamInput input = new(null);
        input.Set(T2IParamTypes.Prompt, "landscape");
        ModelDefinition image = APIProviderRegistry.Instance.ModelsByFullName["API Models/OpenAI/gpt-image-2"];
        JObject body = RequestBuilderFactory.GetBuilder("openai_api").BuildRequest(input, image,
            APIProviderRegistry.Instance.ProviderDefs["openai_api"]);
        Assert.Equal("landscape", (string)body["prompt"]);
        Assert.Equal("1024x1024", (string)body["size"]);
        Assert.Equal(1, (int)body["n"]);
        Assert.Equal(ModelModality.Image, image.Modality);
    }

    [Fact]
    public void VideoWithSoundIsStillVideo()
    {
        APIProviderRegistry registry = APIProviderRegistry.Instance;
        ModelDefinition video = registry.ModelsByFullName.Values.First(m => m.Family == "video.ltx2");
        T2IParamInput input = new(null);
        input.Set(T2IParamTypes.Prompt, "waves");
        input.Set(SwarmUIAPIBackends.GenerateAudioParam_FalVideo, true);
        JObject body = RequestBuilderFactory.GetBuilder("fal_api").BuildRequest(input, video, registry.ProviderDefs["fal_api"]);
        Assert.Equal("waves", (string)body["prompt"]);
        Assert.True((bool)body["generate_audio"]);
        Assert.Null(body["sync_mode"]);
        Assert.Equal(ModelModality.Video, video.Modality);
    }

    private static DynamicAPIBackend Backend()
    {
        BackendHandler.BackendData data = Program.Backends.RawInstantiate(Program.Backends.BackendTypes["dynamic_api_backend"]);
        DynamicAPIBackend backend = (DynamicAPIBackend)data.AbstractBackend;
        backend.AbstractBackendData = data;
        return backend;
    }

    [Fact]
    public async Task RemoteModelsFollowEnabledBackendsAndSwarmMatching()
    {
        DynamicAPIBackend backend = Backend();
        backend.Settings.EnableFal = true;
        Program.Backends.AllBackends[42] = backend.AbstractBackendData;
        const string name = "API Models/Fal/Ideogram/ideogram-v3-edit";
        try
        {
            await backend.Init();
            Assert.False((bool)ModelsAPI.InternalExtraModels("Stable-Diffusion")[name]["local"]);
            Assert.False(Program.MainSDModels.Models.ContainsKey(name));
            T2IModel model = Program.MainSDModels.GetModel(name);
            Assert.Equal("fal_api", model.ModelClass.ID);
            T2IParamInput input = new(null);
            input.Set(T2IParamTypes.Model, model);
            input.RequiredFlags.Add("fal_img_safety");
            Assert.True(T2IEngine.BackendMatcherFor(input)(backend.BackendData));
            input.RequiredFlags.Add("controlnet");
            Assert.False(T2IEngine.BackendMatcherFor(input)(backend.BackendData));
            backend.IsEnabled = false;
            Assert.Null(Program.MainSDModels.GetModel(name));
            backend.IsEnabled = true;
            await backend.Shutdown();
            Assert.Null(Program.MainSDModels.GetModel(name));
            Assert.Empty(backend.SupportedFeatures);
        }
        finally
        {
            Program.Backends.AllBackends.TryRemove(42, out _);
        }
    }

    [Fact]
    public async Task EnablingProvidersDoesNotRequireTheLocalOwnersKeys()
    {
        DynamicAPIBackend backend = Backend();
        backend.Settings.EnableFal = backend.Settings.EnableOpenAI = true;
        User user = Program.Sessions.GetUser("artist");
        user.SaveGenericData("fal_api", "key", "artist-key");
        Assert.Null(Program.Sessions.GetUser(SessionHandler.LocalUserID).GetGenericData("fal_api", "key"));
        await backend.Init();
        try
        {
            Assert.Equal(SwarmUI.Backends.BackendStatus.RUNNING, backend.Status);
            Assert.Contains("fal_api", backend.SupportedFeatures);
            Assert.Contains("openai_api", backend.SupportedFeatures);
        }
        finally
        {
            await backend.Shutdown();
        }
    }

    private static T2IParamInput Request(string id, string name, string key)
    {
        User user = Program.Sessions.GetUser(id);
        user.CalculatedRole.Data.PermissionFlags = ["use_fal_api"];
        user.SaveGenericData("fal_api", "key", key);
        T2IParamInput input = new(user.GetGenericSession());
        input.Set(T2IParamTypes.Model, APIProviderRegistry.Instance.Providers["fal_api"].Models[name]);
        return input;
    }

    [Fact]
    public async Task CredentialsFollowTheRequestEvenWhenTheLoadedModelChanges()
    {
        DynamicAPIBackend backend = Backend();
        backend.Settings.EnableFal = backend.Settings.EnableOpenAI = true;
        await backend.Init();
        try
        {
            IReadOnlyDictionary<string, APIProviderMetadata> providers = APIProviderRegistry.Instance.Providers;
            await backend.LoadModel(providers["openai_api"].Models.Values.First(), new(null));
            string model = providers["fal_api"].Models.Keys.First();
            T2IParamInput alice = Request("alice", model, "first");
            T2IParamInput bob = Request("bob", model, "second");
            await Task.WhenAll(Task.Run(() => Assert.Equal("first", backend.Authorize(alice).Key)),
                Task.Run(() => Assert.Equal("second", backend.Authorize(bob).Key)));
            Assert.Same(providers["fal_api"].RequestConfig, backend.Authorize(alice).Config);
            alice.SourceSession.User.DeleteGenericData("fal_api", "key");
            Assert.Throws<SwarmUI.Utils.SwarmUserErrorException>(() => backend.Authorize(alice));
            bob.SourceSession.User.CalculatedRole.Data.PermissionFlags.Clear();
            Assert.Throws<SwarmUI.Utils.SwarmUserErrorException>(() => backend.Authorize(bob));
        }
        finally
        {
            await backend.Shutdown();
        }
    }
}
