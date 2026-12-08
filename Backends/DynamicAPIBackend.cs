using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using FreneticUtilities.FreneticDataSyntax;
using FreneticUtilities.FreneticExtensions;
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

/// <summary>A dynamic backend that supports multiple API providers for image generation.</summary>
public class DynamicAPIBackend : APIAbstractBackend
{
    /// <summary>Static constructor to register our model provider with ModelsAPI</summary>
    static DynamicAPIBackend()
    {
        ModelsAPI.ExtraModelProviders["dynamic_api_backends"] = GetApiModels;
    }

    /// <summary>Static method to provide API models from all DynamicAPIBackend instances</summary>
    private static Dictionary<string, JObject> GetApiModels(string subtype)
    {
        IEnumerable<DynamicAPIBackend> apiBackends = Program.Backends.RunningBackendsOfType<DynamicAPIBackend>().Where(b => b.RemoteModels != null);
        if (subtype is "Stable-Diffusion" || string.IsNullOrEmpty(subtype))
        {
            IEnumerable<Dictionary<string, JObject>> modelSets = apiBackends.Select(b => b.RemoteModels.GetValueOrDefault("Stable-Diffusion")).Where(m => m != null);
            Dictionary<string, JObject> result = [];
            foreach (Dictionary<string, JObject> modelSet in modelSets)
            {
                foreach (KeyValuePair<string, JObject> kvp in modelSet)
                {
                    result[kvp.Key] = kvp.Value;
                }
            }
            Logs.Verbose($"[DynamicAPIBackend] Returned {result.Count} models for subtype: {subtype}");
            return result;
        }
        // TODO: Handle other subtypes if needed (e.g., "TextualInversion", "Lora", etc.)
        // For other subtypes, return an empty dictionary for now
        return [];
    }

    /// <summary>Settings for the dynamic API backend.</summary>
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

        [ConfigComment("Enable Fal.ai API models (600+ models including FLUX, SD, Recraft, etc.).")]
        public bool EnableFal = false;

        [ConfigComment("Custom Base URL (optional). Overrides the default base URL for the selected provider during generation.")]
        public string CustomBaseUrl = "";
    }

    /// <summary>Maps setting properties to provider IDs.</summary>
    private static readonly Dictionary<string, Func<DynamicAPISettings, bool>> ProviderSettingsMap = new()
    {
        ["bfl_api"] = s => s.EnableBlackForest,
        ["ideogram_api"] = s => s.EnableIdeogram,
        ["openai_api"] = s => s.EnableOpenAI,
        ["grok_api"] = s => s.EnableGrok,
        ["google_api"] = s => s.EnableGoogle,
        ["fal_api"] = s => s.EnableFal
    };

    /// <summary>Gets the list of currently enabled provider IDs based on settings.</summary>
    private List<string> GetEnabledProviderIds()
    {
        List<string> enabled = new();
        foreach (KeyValuePair<string, Func<DynamicAPISettings, bool>> kvp in ProviderSettingsMap)
        {
            string providerId = kvp.Key;
            Func<DynamicAPISettings, bool> isEnabled = kvp.Value;
            if (isEnabled(Settings))
            {
                enabled.Add(providerId);
            }
        }
        return enabled;
    }

    /// <summary>Current backend settings</summary>
    public DynamicAPISettings Settings => SettingsRaw as DynamicAPISettings;

    /// <summary>Gets the active provider metadata based on the model being used for generation.</summary>
    protected override APIProviderMetadata ActiveProvider => _currentGenerationProvider;

    /// <summary>Stores the provider being used for the current generation request.</summary>
    private APIProviderMetadata _currentGenerationProvider;

    /// <summary>Gets the custom base URL if specified</summary>
    protected override string CustomBaseUrl => Settings.CustomBaseUrl;

    /// <summary>Gets the supported features for this backend</summary>
    public override IEnumerable<string> SupportedFeatures => SupportedFeatureSet;

    /// <summary>Dictionary of remote models this backend provides, by type</summary>
    public Dictionary<string, Dictionary<string, JObject>> RemoteModels { get; set; } = new Dictionary<string, Dictionary<string, JObject>>();

    /// <summary>Collection of all registered models, keyed by model name</summary>
    private Dictionary<string, T2IModel> RegisteredApiModels { get; set; } = new Dictionary<string, T2IModel>();

    /// <summary>Constructor</summary>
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

    private bool CheckIdeogramEdit(T2IParamInput input)
    {
        return TryGetImageParam(input, SwarmUIAPIBackends.InitImageParam_Ideogram, out _);
    }

    private static bool IsIdeogramV3Model(string modelName)
    {
        if (string.IsNullOrEmpty(modelName)) return false;
        string lower = modelName.ToLowerInvariant();
        return lower.Contains("/v_3") || lower.Contains("/v3") || lower.Contains("v_3") || lower.Contains("v3");
    }

    private static bool IsIdeogramV46Model(string modelName)
    {
        if (string.IsNullOrEmpty(modelName)) return false;
        return IdeogramRequestBuilder.IsV46Id(modelName.Substring(modelName.LastIndexOf('/') + 1));
    }

    private static bool IsIdeogramV4Model(string modelName)
    {
        if (string.IsNullOrEmpty(modelName)) return false;
        string lower = modelName.ToLowerInvariant();
        return lower.Contains("/v_4") || lower.Contains("/v4") || lower.Contains("v_4") || lower.Contains("v4");
    }

    /// <summary>Determines the provider ID from a model name.</summary>
    private string GetProviderIdFromModel(string modelName)
    {
        if (modelName.StartsWith("API Models/BFL/")) return "bfl_api";
        if (modelName.StartsWith("API Models/OpenAI/")) return "openai_api";
        if (modelName.StartsWith("API Models/Ideogram/")) return "ideogram_api";
        if (modelName.StartsWith("API Models/Grok/")) return "grok_api";
        if (modelName.StartsWith("API Models/Google/")) return "google_api";
        if (modelName.StartsWith("API Models/Fal/")) return "fal_api";
        return null;
    }

    /// <summary>Sets the current provider based on the model being used.</summary>
    private void SetCurrentProviderFromModel(T2IParamInput input)
    {
        string modelName = input.Get(T2IParamTypes.Model)?.Name;
        string providerId = GetProviderIdFromModel(modelName);
        if (providerId is not null && APIProviderRegistry.Instance.Providers.TryGetValue(providerId, out APIProviderMetadata provider))
        {
            _currentGenerationProvider = provider;
        }
        else
        {
            throw new Exception($"Could not determine provider for model: {modelName}");
        }
    }

    protected override PermInfo GetRequiredPermission()
    {
        string providerId = GetProviderIdFromModel(CurrentModelName);
        if (providerId is not null && _providerToPermission.TryGetValue(providerId, out PermInfo permission))
        {
            return permission;
        }
        throw new Exception($"Unknown provider for model: {CurrentModelName}");
    }

    /// <summary>Get the base URL for the API request</summary>
    protected override string GetBaseUrl(T2IParamInput input)
    {
        SetCurrentProviderFromModel(input);
        string baseUrl = !string.IsNullOrEmpty(CustomBaseUrl) ? CustomBaseUrl : ActiveProvider.RequestConfig.BaseUrl;
        string modelName = input.Get(T2IParamTypes.Model).Name;
        string providerId = GetProviderIdFromModel(modelName);
        if (providerId is "bfl_api")
        {
            string cleanName = modelName.Replace("API Models/BFL/", "").Replace(".safetensors", "");
            return $"{baseUrl}/v1/{cleanName}";
        }
        else if (providerId is "ideogram_api")
        {
            bool hasInputImage = CheckIdeogramEdit(input);
            bool hasMask = TryGetImageParam(input, SwarmUIAPIBackends.MaskImageParam_Ideogram, out _);
            if (IsIdeogramV46Model(modelName))
            {
                // One /v2 route handles generation and editing (input image + optional mask)
                return $"https://api.ideogram.ai/v2/image/generate/{modelName.Substring(modelName.LastIndexOf('/') + 1)}";
            }
            if (IsIdeogramV4Model(modelName))
            {
                return hasInputImage ? "https://api.ideogram.ai/v2/image/remix/ideogram-4" : "https://api.ideogram.ai/v2/image/generate/ideogram-4";
            }
            if (IsIdeogramV3Model(modelName))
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
            string cleanName = modelName.Replace("API Models/Google/", "");
            if (APIProviderRegistry.TryGetModel(modelName, out ModelDefinition googleModel) && googleModel.Modality == ModelModality.Video)
            {
                return GoogleRequestBuilder.InteractionsUrl;
            }
            return $"{baseUrl}/{cleanName}:generateContent";
        }
        else if (providerId is "fal_api")
        {
            string cleanName = modelName.Replace("API Models/Fal/", "");
            foreach (ModelDefinition model in FalProvider.Instance.GetProvider().Models)
            {
                if (model.Id == cleanName)
                {
                    string path = !string.IsNullOrEmpty(model.EndpointOverride) ? model.EndpointOverride : model.Id;
                    return $"{baseUrl}/{path}";
                }
            }
            return $"{baseUrl}/{cleanName}";
        }
        else if (providerId is "openai_api")
        {
            bool hasOpenAIInputImage = input.TryGet(T2IParamTypes.InitImage, out Image openAIInitImg) && openAIInitImg?.RawData is not null;
            return hasOpenAIInputImage ? "https://api.openai.com/v1/images/edits" : baseUrl;
        }
        else if (providerId is "grok_api")
        {
            if (APIProviderRegistry.TryGetModel(modelName, out ModelDefinition grokModel) && grokModel.Modality == ModelModality.Video)
            {
                if (grokModel.ExtraFlags.Contains("grok_video_edit")) return GrokRequestBuilder.VideoEditUrl;
                if (grokModel.ExtraFlags.Contains("grok_video_extend")) return GrokRequestBuilder.VideoExtensionUrl;
                return GrokRequestBuilder.VideoGenerationUrl;
            }
            // Generation takes no input image; source images go to the edits endpoint
            bool hasGrokInputImage = input.TryGet(T2IParamTypes.InitImage, out Image grokInitImg) && grokInitImg?.RawData is not null;
            return hasGrokInputImage ? "https://api.x.ai/v1/images/edits" : baseUrl;
        }
        Logs.Verbose($"[DynamicAPIBackend] Using base URL: {baseUrl}");
        return baseUrl;
    }

    /// <summary>Create an HTTP request for the specified API</summary>
    protected override HttpRequestMessage CreateHttpRequest(string baseUrl, JObject requestBody, T2IParamInput input)
    {
        HttpRequestMessage request = new(HttpMethod.Post, baseUrl);
        string modelName = input.Get(T2IParamTypes.Model).Name;
        string providerId = GetProviderIdFromModel(modelName);
        bool ideogramV4Generate = IsIdeogramV4Model(modelName) && !CheckIdeogramEdit(input);
        if (providerId == "ideogram_api" && !ideogramV4Generate && (CheckIdeogramEdit(input) || IsIdeogramV46Model(modelName)))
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
            if (TryGetImageParam(input, SwarmUIAPIBackends.InitImageParam_Ideogram, out Image inputImg))
            {
                // V4.5/4.6 take "images"; V3 and V4 routes take "image"; legacy /remix and /edit take "image_file"
                string requestImageType = IsIdeogramV46Model(modelName) ? "images" : IsIdeogramV3Model(modelName) || IsIdeogramV4Model(modelName) ? "image" : "image_file";
                ByteArrayContent imageContent = new ByteArrayContent(inputImg.RawData);
                imageContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
                formData.Add(imageContent, requestImageType, "input.png");
            }
            // The V4 remix route has no mask field
            if (!IsIdeogramV4Model(modelName) && TryGetImageParam(input, SwarmUIAPIBackends.InitImageParam_Ideogram, out _) && TryGetImageParam(input, SwarmUIAPIBackends.MaskImageParam_Ideogram, out Image maskImg))
            {
                ByteArrayContent maskContent = new ByteArrayContent(maskImg.RawData);
                maskContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
                formData.Add(maskContent, "mask", "mask.png");
            }
            request.Content = formData;
        }
        else
        {
            request.Content = new StringContent(requestBody.ToString(), Encoding.UTF8, "application/json");
        }
        string apiKey = input.SourceSession.User.GetGenericData(providerId, "key")?.Trim();
        if (string.IsNullOrEmpty(apiKey))
        {
            throw new Exception($"API key not found for {providerId}. Please set up your API key in the User tab");
        }
        AddAuthHeader(request, providerId, apiKey);
        return request;
    }

    /// <summary>Gets the API key for the current provider from the user session.</summary>
    protected override string GetApiKey(T2IParamInput input)
    {
        string providerId = GetProviderIdFromModel(CurrentModelName);
        string apiKey = input.SourceSession.User.GetGenericData(providerId, "key")?.Trim();
        return apiKey ?? "";
    }

    /// <summary>Adds the appropriate authentication header for the provider.</summary>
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

    /// <summary>Validates API keys for all enabled providers using the local user.</summary>
    protected bool ValidateApiKeysForEnabledProviders(List<string> enabledProviders)
    {
        User user = Program.Sessions.GetUser(SessionHandler.LocalUserID);
        List<string> missingKeys = new();
        foreach (string providerId in enabledProviders)
        {
            string apiKey = user.GetGenericData(providerId, "key");
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                missingKeys.Add(providerId);
            }
        }
        if (missingKeys.Count > 0)
        {
            string missing = string.Join(", ", missingKeys);
            Logs.Warning($"[DynamicAPIBackend] Missing API keys for: {missing}. Add them in the User tab.");
            AddLoadStatus($"Missing API keys for: {missing}. Add them in the User tab.");
            return false;
        }
        return true;
    }

    /// <summary>Initializes this backend, setting up client and configuration.</summary>
    public override async Task Init()
    {
        Status = BackendStatus.LOADING;
        Models = new ConcurrentDictionary<string, List<string>>();
        SupportedFeatureSet.Clear();
        RegisteredApiModels.Clear();
        RemoteModels.Clear();
        Program.ModelRefreshEvent -= ReRegisterModelsAfterRefresh;
        List<string> enabledProviders = GetEnabledProviderIds();
        if (enabledProviders.Count is 0)
        {
            Logs.Warning("[DynamicAPIBackend] No API providers enabled. Please enable at least one provider and save settings.");
            Status = BackendStatus.DISABLED;
            AddLoadStatus("Please enable at least one API provider checkbox and click Save.");
            return;
        }
        if (!ValidateApiKeysForEnabledProviders(enabledProviders))
        {
            Status = BackendStatus.ERRORED;
            return;
        }
        try
        {
            foreach (string providerId in enabledProviders)
            {
                if (!APIProviderRegistry.Instance.Providers.TryGetValue(providerId, out APIProviderMetadata providerMeta))
                {
                    Logs.Warning($"[DynamicAPIBackend] Provider '{providerId}' not found in registry, skipping.");
                    continue;
                }
                SupportedFeatureSet.Add(providerId);
                await RegisterModelsForProvider(providerMeta);
                Logs.Verbose($"[DynamicAPIBackend] Registered models for provider: {providerId}");
            }
            UpdateRemoteModels();
            Program.ModelRefreshEvent += ReRegisterModelsAfterRefresh;
            Status = BackendStatus.RUNNING;
            Logs.Info($"[DynamicAPIBackend] Initialized with {enabledProviders.Count} provider(s): {string.Join(", ", enabledProviders)}");
        }
        catch (Exception ex)
        {
            Logs.Error($"[DynamicAPIBackend] Failed to initialize: {ex}");
            Status = BackendStatus.ERRORED;
        }
    }

    /// <summary>Registers models for a specific provider.</summary>
    private async Task RegisterModelsForProvider(APIProviderMetadata provider)
    {
        Logs.Debug($"[DynamicAPIBackend] RegisterModelsForProvider called for {provider.Name}, provider.Models.Count = {provider.Models?.Count ?? 0}");
        List<string> modelNames = new();
        foreach (KeyValuePair<string, T2IModel> kvp in provider.Models)
        {
            string name = kvp.Key;
            T2IModel model = kvp.Value;
            Logs.Debug($"[DynamicAPIBackend] Processing model: {name}");
            model.Handler = Program.MainSDModels;
            model.Metadata ??= new T2IModelHandler.ModelMetadataStore
            {
                ModelName = name,
                Title = model.Title,
                Author = provider.Name,
                Description = model.Description,
                PreviewImage = model.PreviewImage,
                StandardWidth = model.StandardWidth,
                StandardHeight = model.StandardHeight,
                License = "Commercial",
                UsageHint = $"API-based generation via {provider.Name}",
                ModelClassType = model.ModelClass?.ID,
                Tags = new string[] { "api", provider.Name.ToLowerInvariant() },
                TimeCreated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                TimeModified = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };
            modelNames.Add(name);
            if (!Program.MainSDModels.Models.ContainsKey(name))
            {
                Program.MainSDModels.Models[name] = model;
                Logs.Debug($"[DynamicAPIBackend] Added model to MainSDModels: {name}");
            }
            RegisteredApiModels[name] = model;
        }
        Logs.Debug($"[DynamicAPIBackend] Total modelNames collected: {modelNames.Count}");
        if (Models.TryGetValue("Stable-Diffusion", out List<string> existingModels))
        {
            existingModels.AddRange(modelNames);
            Logs.Debug($"[DynamicAPIBackend] Added {modelNames.Count} models to existing SD list, total now: {existingModels.Count}");
        }
        else
        {
            Models.TryAdd("Stable-Diffusion", modelNames);
            Logs.Debug($"[DynamicAPIBackend] Created new SD model list with {modelNames.Count} models");
        }
    }

    private void UpdateRemoteModels()
    {
        if (!RegisteredApiModels.Any())
        {
            Logs.Warning("[DynamicAPIBackend] No registered API models to publish");
            return;
        }
        Dictionary<string, JObject> remoteSD = RemoteModels.GetOrCreate("Stable-Diffusion", () => []);
        remoteSD.Clear();
        foreach (KeyValuePair<string, T2IModel> kvp in RegisteredApiModels)
        {
            remoteSD[kvp.Key] = CreateModelMetadata(kvp.Value, kvp.Key);
        }
        ReRegisterModelsAfterRefresh();
        Logs.Verbose($"[DynamicAPIBackend] Published {remoteSD.Count} API models to RemoteModels");
    }

    /// <summary>Re-registers API models into MainSDModels.Models after a filesystem refresh wipes them.
    /// Called by ModelRefreshEvent and during UpdateRemoteModels.</summary>
    private void ReRegisterModelsAfterRefresh()
    {
        if (Status is not BackendStatus.RUNNING && Status is not BackendStatus.LOADING)
        {
            return;
        }
        int added = 0;
        foreach (KeyValuePair<string, T2IModel> kvp in RegisteredApiModels)
        {
            if (!Program.MainSDModels.Models.ContainsKey(kvp.Key))
            {
                Program.MainSDModels.Models[kvp.Key] = kvp.Value;
                added++;
            }
        }
        if (added > 0)
        {
            Logs.Verbose($"[DynamicAPIBackend] Re-registered {added} API models into MainSDModels after refresh");
        }
    }

    private JObject CreateModelMetadata(T2IModel model, string modelName)
    {
        string providerId = GetProviderIdFromModel(modelName) ?? "unknown";
        return new JObject
        {
            ["name"] = modelName,
            ["title"] = model.Title ?? modelName,
            ["description"] = model.Description ?? $"API model",
            ["preview_image"] = model.PreviewImage ?? "",
            ["loaded"] = true,
            ["architecture"] = model.ModelClass?.ID ?? "stable-diffusion",
            ["class"] = model.ModelClass?.Name ?? providerId,
            ["compat_class"] = model.ModelClass?.CompatClass?.ID ?? "stable-diffusion",
            ["standard_width"] = model.StandardWidth > 0 ? model.StandardWidth : 1024,
            ["standard_height"] = model.StandardHeight > 0 ? model.StandardHeight : 1024,
            ["is_supported_model_format"] = true,
            ["tags"] = model.Metadata?.Tags is not null ? new JArray(model.Metadata.Tags) : new JArray("api", providerId),
            ["local"] = false,
            ["api_source"] = providerId
        };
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
        string modelName = user_input.Get(T2IParamTypes.Model)?.Name ?? "";
        bool isVideoModel = APIProviderRegistry.TryGetModel(modelName, out ModelDefinition modelDef) && modelDef.Modality == ModelModality.Video;
        foreach (Image img in results)
        {
            if (isVideoModel && img.Type.MetaType == MediaMetaType.Video)
            {
                // Wrap as VideoFile (extends MediaFile) to skip ImageMagick conversion
                VideoFile video = new(img.RawData, img.Type);
                takeOutput(video);
            }
            else
            {
                takeOutput(img);
            }
        }
    }

    /// <summary>Shutdown the backend</summary>
    public override async Task Shutdown()
    {
        Logs.Verbose($"[APIBackend] {GetType().Name} - Shutting down backend");
        Program.ModelRefreshEvent -= ReRegisterModelsAfterRefresh;
        foreach (string modelName in RegisteredApiModels.Keys)
        {
            if (Program.MainSDModels.Models.ContainsKey(modelName))
            {
                Logs.Verbose($"[APIBackend] Removing API model from global registry: {modelName}");
                Program.MainSDModels.Models.Remove(modelName, out _);
            }
        }
        RegisteredApiModels.Clear();
        RemoteModels.Clear();
        Status = BackendStatus.DISABLED;
    }
}
