using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using FreneticUtilities.FreneticDataSyntax;
using Hartsy.Extensions.APIBackends.Models;
using Hartsy.Extensions.APIBackends.Providers;
using Newtonsoft.Json.Linq;
using SwarmUI.Accounts;
using SwarmUI.Backends;
using SwarmUI.Core;
using SwarmUI.Media;
using SwarmUI.Text2Image;
using SwarmUI.Utils;
using SwarmUI.WebAPI;

namespace Hartsy.Extensions.APIBackends.Backends;

public class DynamicAPIBackend : APIAbstractBackend
{
    static DynamicAPIBackend()
    {
        ModelsAPI.ExtraModelProviders["dynamic_api_backends"] = GetApiModels;
    }

    /// <summary>Swarm resolves remote models through this provider for listing, selection and generation.</summary>
    private static Dictionary<string, JObject> GetApiModels(string subtype)
    {
        Dictionary<string, JObject> result = [];
        if (subtype == "Stable-Diffusion")
        {
            foreach (DynamicAPIBackend backend in Program.Backends.RunningBackendsOfType<DynamicAPIBackend>())
            {
                if (!backend.IsEnabled)
                {
                    continue;
                }
                foreach ((string name, JObject model) in backend.RegisteredApiModels)
                {
                    result.TryAdd(name, model);
                }
            }
        }
        return result;
    }

    public class DynamicAPISettings : AutoConfiguration
    {
        [ConfigComment("Enable Black Forest Labs (Flux) API models.")]
        public bool EnableBlackForest = false;

        [ConfigComment("Enable Ideogram API models.")]
        public bool EnableIdeogram = false;

        [ConfigComment("Enable OpenAI (GPT Image) API models.")]
        public bool EnableOpenAI = false;

        [ConfigComment("Enable Grok API models.")]
        public bool EnableGrok = false;

        [ConfigComment("Enable Google (Gemini) API models.")]
        public bool EnableGoogle = false;

        [ConfigComment("Enable Fal.ai API models (including FLUX, SD, Recraft, etc.).")]
        public bool EnableFal = false;

        [ConfigComment("Custom Base URL (optional). Overrides the default base URL for the selected provider during generation.")]
        public string CustomBaseUrl = "";
    }

    private static readonly Dictionary<string, Func<DynamicAPISettings, bool>> ProviderSettingsMap = new()
    {
        ["bfl_api"] = s => s.EnableBlackForest,
        ["ideogram_api"] = s => s.EnableIdeogram,
        ["openai_api"] = s => s.EnableOpenAI,
        ["grok_api"] = s => s.EnableGrok,
        ["google_api"] = s => s.EnableGoogle,
        ["fal_api"] = s => s.EnableFal
    };

    public DynamicAPISettings Settings => SettingsRaw as DynamicAPISettings;

    private volatile HashSet<string> SupportedFeatureSet = [];

    public override IEnumerable<string> SupportedFeatures => SupportedFeatureSet;

    /// <summary>Complete snapshot of enabled remote models, replaced on backend reload.</summary>
    private volatile Dictionary<string, JObject> RegisteredApiModels = [];

    public DynamicAPIBackend()
    {
        SettingsRaw = new DynamicAPISettings();
        Status = BackendStatus.LOADING;
    }

    private static readonly Dictionary<string, PermInfo> _providerToPermission = new()
    {
        ["bfl_api"] = APIBackendsPermissions.PermUseBlackForest,
        ["openai_api"] = APIBackendsPermissions.PermUseOpenAI,
        ["ideogram_api"] = APIBackendsPermissions.PermUseIdeogram,
        ["grok_api"] = APIBackendsPermissions.PermUseGrok,
        ["google_api"] = APIBackendsPermissions.PermUseGoogleImagen,
        ["fal_api"] = APIBackendsPermissions.PermUseFal
    };
    private static bool TryGetImageParam(T2IParamInput input, T2IRegisteredParam<Image> param, out Image image)
    {
        image = null;
        if (input is null || param is null)
        {
            return false;
        }
        return input.TryGet(param, out image) && image?.RawData is not null;
    }

    /// <summary>Resolve the provider from the registered catalog, including nested model names.</summary>
    private static string GetProviderIdFromModel(string name)
    {
        return APIProviderRegistry.Instance.ProviderIdsByFullName[name];
    }

    /// <summary>Never use the server owner's key or mutable backend load state for another user's job.</summary>
    internal override (RequestConfig Config, string Key) Authorize(T2IParamInput input)
    {
        string name = input.Get(T2IParamTypes.Model)?.Name;
        if (name is null || !RegisteredApiModels.ContainsKey(name))
        {
            throw new SwarmUserErrorException("This API model is not enabled on this backend.");
        }
        string providerId = GetProviderIdFromModel(name);
        User user = input.SourceSession?.User;
        if (user is null || providerId is null || !_providerToPermission.TryGetValue(providerId, out PermInfo permission)
            || !user.HasPermission(permission))
        {
            throw new SwarmUserErrorException("You do not have permission to use this API provider.");
        }
        string key = user.GetGenericData(providerId, "key")?.Trim();
        if (string.IsNullOrEmpty(key))
        {
            throw new SwarmUserErrorException($"API key not found for {providerId}. Set your key in the User tab.");
        }
        return (APIProviderRegistry.Instance.Providers[providerId].RequestConfig, key);
    }

    protected override string GetBaseUrl(T2IParamInput input, string defaultUrl)
    {
        string endpoint = ProviderEndpoint(input, defaultUrl);
        return ResolveEndpoint(defaultUrl, endpoint, Settings.CustomBaseUrl);
    }

    /// <summary>Keep alternate routes such as edits and video on the configured provider or proxy.</summary>
    internal static string ResolveEndpoint(string defaultUrl, string endpoint, string customBase)
    {
        if (string.IsNullOrWhiteSpace(customBase))
        {
            return endpoint;
        }
        string root = customBase.Trim().TrimEnd('/');
        if (endpoint.StartsWith(defaultUrl, StringComparison.Ordinal))
        {
            return root + endpoint[defaultUrl.Length..];
        }
        // Some provider defaults include a full route, which a custom URL may also include.
        string defaultPath = new Uri(defaultUrl).AbsolutePath.TrimEnd('/');
        if (defaultPath.Length > 0 && root.EndsWith(defaultPath, StringComparison.Ordinal))
        {
            root = root[..^defaultPath.Length];
        }
        return root + new Uri(endpoint).PathAndQuery;
    }

    private static string ProviderEndpoint(T2IParamInput input, string baseUrl)
    {
        string modelName = input.Get(T2IParamTypes.Model).Name;
        string providerId = GetProviderIdFromModel(modelName);
        ModelDefinition model = APIProviderRegistry.Instance.ModelsByFullName[modelName];
        if (providerId is "bfl_api")
        {
            return $"{baseUrl}/v1/{model.Id}";
        }
        else if (providerId is "ideogram_api")
        {
            bool hasInputImage = TryGetImageParam(input, T2IParamTypes.InitImage, out _);
            bool hasMask = TryGetImageParam(input, T2IParamTypes.MaskImage, out _);
            if (IdeogramRequestBuilder.IsV46Model(model))
            {
                // One /v2 route handles generation and editing (input image + optional mask)
                return $"https://api.ideogram.ai/v2/image/generate/{model.Id}";
            }
            if (IdeogramRequestBuilder.IsV4Model(model))
            {
                return hasInputImage ? "https://api.ideogram.ai/v2/image/remix/ideogram-4" : "https://api.ideogram.ai/v2/image/generate/ideogram-4";
            }
            if (IdeogramRequestBuilder.IsV3Model(model))
            {
                // /v1/ideogram-v3/edit was deprecated on 2026-04-29
                if (hasInputImage && hasMask) return "https://api.ideogram.ai/v2/image/inpaint/ideogram-3";
                if (hasInputImage) return "https://api.ideogram.ai/v1/ideogram-v3/remix";
                return "https://api.ideogram.ai/v1/ideogram-v3/generate";
            }
            // Legacy models: /edit needs a mask (V_2 and V_2_TURBO only per the API reference); /remix takes an image without one
            if (hasInputImage && hasMask) return "https://api.ideogram.ai/edit";
            if (hasInputImage) return "https://api.ideogram.ai/remix";
            return baseUrl;
        }
        else if (providerId is "google_api")
        {
            return model.Modality == ModelModality.Video ? GoogleRequestBuilder.InteractionsUrl : $"{baseUrl}/{model.Id}:generateContent";
        }
        else if (providerId is "fal_api")
        {
            return $"{baseUrl}/{model.EndpointOverride}";
        }
        else if (providerId is "openai_api")
        {
            bool hasOpenAIInputImage = TryGetImageParam(input, T2IParamTypes.InitImage, out _);
            return hasOpenAIInputImage ? "https://api.openai.com/v1/images/edits" : baseUrl;
        }
        else if (providerId is "grok_api")
        {
            if (model.Modality == ModelModality.Video)
            {
                if (model.ExtraFlags.Contains("grok_video_edit")) return GrokRequestBuilder.VideoEditUrl;
                if (model.ExtraFlags.Contains("grok_video_extend")) return GrokRequestBuilder.VideoExtensionUrl;
                return GrokRequestBuilder.VideoGenerationUrl;
            }
            // Generation takes no input image; source images go to the edits endpoint
            bool hasGrokInputImage = TryGetImageParam(input, T2IParamTypes.InitImage, out _);
            return hasGrokInputImage ? "https://api.x.ai/v1/images/edits" : baseUrl;
        }
        return baseUrl;
    }

    protected override HttpRequestMessage CreateHttpRequest(string baseUrl, JObject requestBody, T2IParamInput input, string apiKey)
    {
        HttpRequestMessage request = new(HttpMethod.Post, baseUrl);
        string modelName = input.Get(T2IParamTypes.Model).Name;
        string providerId = GetProviderIdFromModel(modelName);
        ModelDefinition model = APIProviderRegistry.Instance.ModelsByFullName[modelName];
        bool hasImage = TryGetImageParam(input, T2IParamTypes.InitImage, out Image inputImg);
        if (providerId == "ideogram_api" && (hasImage || IdeogramRequestBuilder.IsV46Model(model)))
        {
            MultipartFormDataContent formData = new MultipartFormDataContent();
            foreach (JProperty property in requestBody.Properties())
            {
                if (property.Value != null)
                {
                    // Booleans must be lowercase for multipart fields
                    string text = property.Value.Type == JTokenType.Boolean ? property.Value.ToString().ToLowerInvariant() : property.Value.ToString();
                    formData.Add(new StringContent(text), property.Name);
                }
            }
            if (hasImage)
            {
                // V4.5/4.6 take "images"; V3 and V4 routes take "image"; legacy /remix and /edit take "image_file"
                string requestImageType = IdeogramRequestBuilder.IsV46Model(model) ? "images" : IdeogramRequestBuilder.IsV3Model(model) || IdeogramRequestBuilder.IsV4Model(model) ? "image" : "image_file";
                ByteArrayContent imageContent = new ByteArrayContent(inputImg.RawData);
                imageContent.Headers.ContentType = new MediaTypeHeaderValue(inputImg.Type.MimeType);
                formData.Add(imageContent, requestImageType, $"input.{inputImg.Type.Extension}");
            }
            // The V4 remix route has no mask field
            if (!IdeogramRequestBuilder.IsV4Model(model) && hasImage && TryGetImageParam(input, T2IParamTypes.MaskImage, out Image maskImg))
            {
                ByteArrayContent maskContent = new ByteArrayContent(maskImg.RawData);
                maskContent.Headers.ContentType = new MediaTypeHeaderValue(maskImg.Type.MimeType);
                formData.Add(maskContent, "mask", $"mask.{maskImg.Type.Extension}");
            }
            request.Content = formData;
        }
        else
        {
            request.Content = new StringContent(requestBody.ToString(), Encoding.UTF8, "application/json");
        }
        AddAuthHeader(request, providerId, apiKey);
        return request;
    }

    private static void AddAuthHeader(HttpRequestMessage request, string providerId, string apiKey)
    {
        switch (providerId)
        {
            case "bfl_api":
                request.Headers.Add("x-key", apiKey);
                break;
            case "ideogram_api":
                request.Headers.Add("Api-Key", apiKey);
                break;
            case "google_api":
                request.Headers.Add("x-goog-api-key", apiKey);
                break;
            case "fal_api":
                request.Headers.TryAddWithoutValidation("Authorization", $"Key {apiKey}");
                break;
            default:
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                break;
        }
    }

    public override Task Init()
    {
        Status = BackendStatus.LOADING;
        Models = new ConcurrentDictionary<string, List<string>>();
        SupportedFeatureSet = [];
        RegisteredApiModels = [];
        List<string> enabledProviders = [.. ProviderSettingsMap.Where(pair => pair.Value(Settings)).Select(pair => pair.Key)];
        if (enabledProviders.Count is 0)
        {
            Logs.Warning("[DynamicAPIBackend] No API providers enabled. Please enable at least one provider and save settings.");
            Status = BackendStatus.DISABLED;
            AddLoadStatus("Please enable at least one API provider checkbox and click Save.");
            return Task.CompletedTask;
        }
        HashSet<string> features = [];
        Dictionary<string, JObject> published = [];
        APIProviderRegistry registry = APIProviderRegistry.Instance;
        foreach (string providerId in enabledProviders)
        {
            if (!registry.Providers.TryGetValue(providerId, out APIProviderMetadata provider))
            {
                Logs.Warning($"[DynamicAPIBackend] Provider '{providerId}' not found in registry, skipping.");
                continue;
            }
            features.Add(providerId);
            foreach ((string name, T2IModel model) in provider.Models)
            {
                ModelDefinition definition = registry.ModelsByFullName[name];
                features.UnionWith(ModelCapabilities.FlagsFor(definition));
                JObject metadata = model.ToNetObject();
                metadata["local"] = false;
                metadata["loaded"] = true;
                metadata["api_source"] = providerId;
                published.Add(name, metadata);
            }
        }
        if (published.Count == 0)
        {
            Status = BackendStatus.ERRORED;
            AddLoadStatus("No models available from the enabled API providers.");
            return Task.CompletedTask;
        }
        Models["Stable-Diffusion"] = [.. published.Keys];
        SupportedFeatureSet = features;
        RegisteredApiModels = published;
        Status = BackendStatus.RUNNING;
        Logs.Info($"[DynamicAPIBackend] Registered {published.Count} remote API models.");
        return Task.CompletedTask;
    }

    /// <summary>Generate with live output. For video models, wraps result as VideoFile
    /// to avoid ImageMagick conversion (Image extends ImageFile, VideoFile extends MediaFile).</summary>
    public override async Task GenerateLive(T2IParamInput user_input, string batchId, Action<object> takeOutput)
    {
        takeOutput(new JObject
        {
            ["gen_progress"] = new JObject
            {
                ["batch_index"] = batchId,
                ["step"] = 0,
                ["total_steps"] = 1
            }
        });
        Image[] results = await Generate(user_input);
        foreach (Image result in results)
        {
            takeOutput(result.Type.MetaType == MediaMetaType.Video ? new VideoFile(result.RawData, result.Type) : result);
        }
    }

    public override Task Shutdown()
    {
        Status = BackendStatus.DISABLED;
        RegisteredApiModels = [];
        SupportedFeatureSet = [];
        Models?.Clear();
        CurrentModelName = null;
        return Task.CompletedTask;
    }
}
