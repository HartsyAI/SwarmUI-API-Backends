using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using SwarmUI.Backends;
using SwarmUI.Text2Image;
using SwarmUI.Utils;
using Hartsy.Extensions.APIBackends.Models;

namespace Hartsy.Extensions.APIBackends.Providers;

/// <summary>Interface for building provider-specific API requests.</summary>
public interface IRequestBuilder
{
    /// <summary>Builds the JSON request body for the API call.</summary>
    JObject BuildRequest(T2IParamInput input, ModelDefinition model, ProviderDefinition provider);

    /// <summary>Processes the API response and extracts image data.</summary>
    Task<byte[][]> ProcessResponse(JObject response, ProviderDefinition provider, string apiKey = null);

    /// <summary>Gets the endpoint URL for the specific model.</summary>
    string GetEndpointUrl(ModelDefinition model, ProviderDefinition provider, T2IParamInput input);

    /// <summary>Adds authentication headers to the request.</summary>
    void AddAuthHeaders(HttpRequestMessage request, string apiKey, ProviderDefinition provider);
}

/// <summary>Factory for getting the appropriate request builder for a provider.</summary>
public static class RequestBuilderFactory
{
    private static readonly Dictionary<string, IRequestBuilder> _builders = new()
    {
        ["openai_api"] = new OpenAIRequestBuilder(),
        ["ideogram_api"] = new IdeogramRequestBuilder(),
        ["bfl_api"] = new BlackForestRequestBuilder(),
        ["grok_api"] = new GrokRequestBuilder(),
        ["google_api"] = new GoogleRequestBuilder(),
        ["fal_api"] = new FalRequestBuilder()
    };

    /// <summary>Gets the request builder for the specified provider.</summary>
    public static IRequestBuilder GetBuilder(string providerId)
    {
        if (_builders.TryGetValue(providerId, out IRequestBuilder builder))
        {
            return builder;
        }
        throw new ArgumentException($"No request builder found for provider: {providerId}");
    }

    /// <summary>Registers a custom request builder for a provider.</summary>
    public static void RegisterBuilder(string providerId, IRequestBuilder builder)
    {
        _builders[providerId] = builder;
    }
}

/// <summary>Base class with common request building functionality.</summary>
public abstract class BaseRequestBuilder : IRequestBuilder
{
    protected static readonly HttpClient HttpClient = NetworkBackendUtils.MakeHttpClient();
    public abstract JObject BuildRequest(T2IParamInput input, ModelDefinition model, ProviderDefinition provider);
    public abstract Task<byte[][]> ProcessResponse(JObject response, ProviderDefinition provider, string apiKey = null);
    public virtual string GetEndpointUrl(ModelDefinition model, ProviderDefinition provider, T2IParamInput input)
    {
        if (!string.IsNullOrEmpty(model.EndpointOverride))
        {
            return model.EndpointOverride;
        }
        return provider.BaseUrl;
    }

    public virtual void AddAuthHeaders(HttpRequestMessage request, string apiKey, ProviderDefinition provider)
    {
        if (!string.IsNullOrEmpty(provider.CustomAuthHeader))
        {
            request.Headers.TryAddWithoutValidation(provider.CustomAuthHeader, apiKey);
        }
        else
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
                provider.AuthHeaderType, apiKey);
        }
    }

    /// <summary>How many images this single API call should return.
    /// Swarm's Images param is the number of separate generation calls it will make - it already loops and
    /// issues one backend call per image - so using it here would multiply the bill by asking each of those
    /// calls for that many images again. BatchSize is the per-call count.</summary>
    protected static int GetNumImages(T2IParamInput input)
    {
        return input.TryGet(T2IParamTypes.BatchSize, out int num) && num > 0 ? num : 1;
    }

    protected static async Task<byte[]> DownloadImageFromUrl(string url)
    {
        return await HttpClient.GetByteArrayAsync(url);
    }

    /// <summary>Splits a comma-separated URL list into a JSON array, or null if empty.</summary>
    protected static JArray UrlList(T2IParamInput input, T2IRegisteredParam<string> param)
    {
        if (!input.TryGet(param, out string raw) || string.IsNullOrEmpty(raw))
        {
            return null;
        }
        JArray urls = [];
        foreach (string url in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            urls.Add(url);
        }
        return urls.Count > 0 ? urls : null;
    }

    /// <summary>Pulls every image out of a provider's result array, taking base64 where offered and
    /// downloading otherwise. Providers return one entry per image requested.</summary>
    protected static async Task<byte[][]> CollectImages(JArray entries, string base64Key, string urlKey, string providerName)
    {
        List<byte[]> results = [];
        foreach (JToken entry in entries)
        {
            string base64 = base64Key is null ? null : entry[base64Key]?.ToString();
            if (!string.IsNullOrEmpty(base64))
            {
                results.Add(DecodeBase64Image(base64));
                continue;
            }
            string url = entry[urlKey]?.ToString();
            if (!string.IsNullOrEmpty(url))
            {
                results.Add(url.StartsWith("data:") ? DecodeBase64Image(url) : await DownloadImageFromUrl(url));
            }
        }
        if (results.Count == 0)
        {
            throw new Exception($"{providerName} response carried no usable image data");
        }
        return [.. results];
    }

    protected static byte[] DecodeBase64Image(string base64Data)
    {
        if (base64Data.Contains(','))
        {
            base64Data = base64Data[(base64Data.IndexOf(',') + 1)..];
        }
        return Convert.FromBase64String(base64Data);
    }
}

#region OpenAI Request Builder

public sealed class OpenAIRequestBuilder : BaseRequestBuilder
{
    public override JObject BuildRequest(T2IParamInput input, ModelDefinition model, ProviderDefinition provider)
    {
        string modelName = model.Id;
        JObject request = new()
        {
            ["prompt"] = input.Get(T2IParamTypes.Prompt),
            ["model"] = modelName,
            ["n"] = GetNumImages(input),
            ["size"] = SizeForOpenAIModel(input)
        };
        if (input.TryGet(SwarmUIAPIBackends.QualityParam_GPTImage1, out string quality))
        {
            // xhigh and max are documented for the 2.5 models only
            request["quality"] = quality is "xhigh" or "max" && !modelName.StartsWith("gpt-image-2.5") ? "high" : quality;
        }
        if (input.TryGet(SwarmUIAPIBackends.ComplexityParam_GPTImage, out string complexity) && !string.IsNullOrEmpty(complexity) && model.ExtraFlags.Contains("openai_complexity"))
        {
            request["complexity"] = complexity;
        }
        // Image edits: the edits endpoint takes a JSON images array in place of a source file (see DynamicAPIBackend.GetBaseUrl)
        if (input.TryGet(T2IParamTypes.InitImage, out Image initImg) && initImg?.RawData is not null)
        {
            request["images"] = new JArray(new JObject { ["image_url"] = $"data:image/png;base64,{Convert.ToBase64String(initImg.RawData)}" });
        }
        if (input.TryGet(SwarmUIAPIBackends.BackgroundParam_GPTImage1, out string bg)) request["background"] = bg;
        if (input.TryGet(SwarmUIAPIBackends.ModerationParam_GPTImage1, out string mod)) request["moderation"] = mod;
        input.TryGet(SwarmUIAPIBackends.OutputFormatParam_GPTImage1, out string format);
        if (format is not null) request["output_format"] = format;
        // OpenAI only accepts output_compression for jpeg and webp output.
        if (format is "jpeg" or "webp" && input.TryGet(SwarmUIAPIBackends.OutputCompressionParam_GPTImage1, out int compression)) request["output_compression"] = compression;
        return request;
    }

    /// <summary>GPT Image 2 and the 2.5 models share one size list.</summary>
    private static string SizeForOpenAIModel(T2IParamInput input)
        => input.TryGet(SwarmUIAPIBackends.SizeParam_GPTImage2, out string size) ? size : "1024x1024";

    public override async Task<byte[][]> ProcessResponse(JObject response, ProviderDefinition provider, string apiKey = null)
    {
        JArray data = response["data"] as JArray;
        if (data is null || data.Count is 0)
        {
            throw new Exception("No image data in OpenAI response");
        }
        return await CollectImages(data, "b64_json", "url", "OpenAI");
    }
}

#endregion

#region Ideogram Request Builder

public sealed class IdeogramRequestBuilder : BaseRequestBuilder
{
    private static readonly Dictionary<string, string> LegacyAspectRatioMap = new()
    {
        ["1:1"] = "ASPECT_1_1",
        ["10:16"] = "ASPECT_10_16",
        ["16:10"] = "ASPECT_16_10",
        ["9:16"] = "ASPECT_9_16",
        ["16:9"] = "ASPECT_16_9",
        ["3:2"] = "ASPECT_3_2",
        ["2:3"] = "ASPECT_2_3",
        ["4:3"] = "ASPECT_4_3",
        ["3:4"] = "ASPECT_3_4",
        ["1:3"] = "ASPECT_1_3",
        ["3:1"] = "ASPECT_3_1"
    };

    /// <summary>Legacy model IDs that accept negative_prompt (per the Ideogram v1 API reference).</summary>
    private static readonly HashSet<string> LegacyNegativePromptModels = new() { "V_1", "V_2", "V_2_TURBO" };

    private static readonly Dictionary<string, string> V3AspectRatioMap = new()
    {
        ["1:1"] = "1x1",
        ["10:16"] = "10x16",
        ["16:10"] = "16x10",
        ["9:16"] = "9x16",
        ["16:9"] = "16x9",
        ["3:2"] = "3x2",
        ["2:3"] = "2x3",
        ["4:3"] = "4x3",
        ["3:4"] = "3x4",
        ["1:3"] = "1x3",
        ["3:1"] = "3x1",
        ["1:2"] = "1x2",
        ["2:1"] = "2x1",
        ["4:5"] = "4x5",
        ["5:4"] = "5x4"
    };

    private static string MapAspectRatioLegacy(string aspect)
    {
        if (string.IsNullOrEmpty(aspect)) return "ASPECT_1_1";
        if (aspect.StartsWith("ASPECT_")) return aspect;
        return LegacyAspectRatioMap.TryGetValue(aspect, out string mapped) ? mapped : "ASPECT_1_1";
    }

    private static string MapAspectRatioV3(string aspect)
    {
        if (string.IsNullOrEmpty(aspect)) return "1x1";
        if (aspect.Contains("x")) return aspect;
        return V3AspectRatioMap.TryGetValue(aspect, out string mapped) ? mapped : "1x1";
    }

    private static bool IsV3Model(ModelDefinition model)
    {
        string id = model.Id?.ToLowerInvariant() ?? "";
        return id.Contains("v_3") || id.Contains("v3");
    }

    private static bool IsV4Model(ModelDefinition model)
    {
        string id = model.Id?.ToLowerInvariant() ?? "";
        return id.Contains("v_4") || id.Contains("v4");
    }

    /// <summary>Ideogram 4.5 / 4.6 use the /v2 API, which is multipart with lowercase enums.</summary>
    public static bool IsV46Model(ModelDefinition model) => IsV46Id(model.Id);

    public static bool IsV46Id(string id) => id is not null && id.StartsWith("ideogram-4-", StringComparison.OrdinalIgnoreCase);

    /// <summary>Magic prompt values differ in case: v1 takes AUTO/ON/OFF, v2 takes auto/on/off.</summary>
    private static string MagicPromptV2(T2IParamInput input)
    {
        return input.TryGet(SwarmUIAPIBackends.MagicPromptParam_Ideogram, out string magic) && !string.IsNullOrEmpty(magic) ? magic.ToLowerInvariant() : "auto";
    }

    private JObject BuildV46Request(T2IParamInput input, ModelDefinition model)
    {
        bool hasInitImage = input.TryGet(T2IParamTypes.InitImage, out Image initImg) && initImg?.RawData is not null;
        bool hasMask = hasInitImage && input.TryGet(T2IParamTypes.MaskImage, out Image maskImg) && maskImg?.RawData is not null;
        bool is46 = model.Id.EndsWith("-6", StringComparison.Ordinal);
        JObject body = new()
        {
            ["prompt"] = input.Get(T2IParamTypes.Prompt),
            ["magic_prompt"] = MagicPromptV2(input)
        };
        if (input.TryGet(SwarmUIAPIBackends.QualityParam_Ideogram46, out string quality) && !string.IsNullOrEmpty(quality))
        {
            // 4.5 only offers very_low with a source image
            body["quality"] = quality == "very_low" && !is46 && !hasInitImage ? "low" : quality;
        }
        if (input.TryGet(SwarmUIAPIBackends.BackgroundParam_Ideogram46, out string background) && !string.IsNullOrEmpty(background) && background != "auto")
        {
            body["background"] = background;
        }
        // A mask always keeps the source image's size, so size must not be sent
        if (!hasMask && input.TryGet(SwarmUIAPIBackends.SizeParam_Ideogram46, out string size) && !string.IsNullOrEmpty(size))
        {
            if (size == "source" && !hasInitImage) size = "auto";
            if (size == "auto_4k" && !is46) size = "auto";
            if (size == "auto_4k" && body.Value<string>("quality") == "very_low") size = "auto_2k";
            if (size == "auto_2k" && !is46) size = "auto";
            body["size"] = size;
        }
        if (input.TryGet(T2IParamTypes.Seed, out long seed) && seed >= 0) body["seed"] = (int)(seed % int.MaxValue);
        if (input.TryGet(SwarmUIAPIBackends.CopyrightDetectionParam_IdeogramV4, out bool copy)) body["enable_copyright_detection"] = copy;
        // The input image and mask are attached as multipart files by DynamicAPIBackend
        return body;
    }

    public override JObject BuildRequest(T2IParamInput input, ModelDefinition model, ProviderDefinition provider)
    {
        if (IsV46Model(model))
        {
            return BuildV46Request(input, model);
        }
        if (IsV4Model(model))
        {
            // /v2/image/generate/ideogram-4 (JSON) and /v2/image/remix/ideogram-4 (multipart)
            JObject v4 = new()
            {
                ["prompt"] = input.Get(T2IParamTypes.Prompt)
            };
            // The remix route (input image present) has no magic_prompt or seed field
            bool v4Remix = input.TryGet(T2IParamTypes.InitImage, out Image v4Init) && v4Init?.RawData is not null;
            if (!v4Remix)
            {
                v4["magic_prompt"] = MagicPromptV2(input);
                if (input.TryGet(T2IParamTypes.Seed, out long v4seed) && v4seed >= 0) v4["seed"] = (int)(v4seed % int.MaxValue);
            }
            if (input.TryGet(SwarmUIAPIBackends.RenderingSpeedParam_IdeogramV4, out string v4speed) && !string.IsNullOrEmpty(v4speed))
            {
                v4["rendering_speed"] = v4speed.ToLowerInvariant();
            }
            if (input.TryGet(SwarmUIAPIBackends.ResolutionParam_IdeogramV4, out string v4res) && !string.IsNullOrEmpty(v4res))
            {
                v4["resolution"] = v4res;
            }
            if (input.TryGet(SwarmUIAPIBackends.CopyrightDetectionParam_IdeogramV4, out bool v4copy))
            {
                v4["enable_copyright_detection"] = v4copy;
            }
            return v4;
        }
        bool isV3 = IsV3Model(model);
        bool hasInitImage = input.TryGet(T2IParamTypes.InitImage, out Image initImg) && initImg?.RawData is not null;
        bool hasMask = input.TryGet(T2IParamTypes.MaskImage, out Image maskImg) && maskImg?.RawData is not null;
        // Mask + init image is an edit (/edit for legacy models, /v1/ideogram-v3/edit for V3)
        bool isEdit = hasInitImage && hasMask;
        JObject requestBody = new()
        {
            ["prompt"] = input.Get(T2IParamTypes.Prompt)
        };
        if (!isV3)
        {
            requestBody["model"] = model.Id;
        }
        // Magic prompt: V3 uses magic_prompt, legacy models use magic_prompt_option
        string magicKey = isV3 ? "magic_prompt" : "magic_prompt_option";
        string magic = "AUTO";
        if (input.TryGet(SwarmUIAPIBackends.MagicPromptParam_Ideogram, out string magicParam)) magic = magicParam;
        requestBody[magicKey] = magic;
        if (input.TryGet(SwarmUIAPIBackends.StyleTypeParam_Ideogram, out string style) && !string.IsNullOrEmpty(style)) requestBody["style_type"] = style;
        if (input.TryGet(T2IParamTypes.Seed, out long seed) && seed >= 0) requestBody["seed"] = (int)seed;
        // Edits do not accept aspect ratio or negative prompt
        if (!isEdit)
        {
            if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_Ideogram, out string aspect)) requestBody["aspect_ratio"] = isV3 ? MapAspectRatioV3(aspect) : MapAspectRatioLegacy(aspect);
            bool supportsNegative = isV3 || LegacyNegativePromptModels.Contains(model.Id);
            if (supportsNegative && input.TryGet(SwarmUIAPIBackends.NegativePromptParam_Ideogram, out string negPrompt) && !string.IsNullOrEmpty(negPrompt))
                requestBody["negative_prompt"] = negPrompt;
        }
        // Color palette (V2+ only, handled by feature flag); legacy /edit does not accept it
        // The /v2 inpaint route used for V3 edits has no color_palette either
        if (!isEdit && input.TryGet(SwarmUIAPIBackends.ColorPaletteParam_Ideogram, out string palette) && !string.IsNullOrEmpty(palette) && palette != "None")
            requestBody["color_palette"] = new JObject { ["name"] = palette };
        // V3-specific params
        if (isV3)
        {
            if (input.TryGet(SwarmUIAPIBackends.RenderingSpeedParam_Ideogram, out string speed)) requestBody["rendering_speed"] = isEdit ? speed.ToLowerInvariant() : speed;
            // The /v2 inpaint route used for V3 edits takes lowercase enums
            if (isEdit)
            {
                if (requestBody["magic_prompt"] is JToken mp) requestBody["magic_prompt"] = mp.ToString().ToLowerInvariant();
                if (requestBody["style_type"] is JToken st) requestBody["style_type"] = st.ToString().ToLowerInvariant();
            }
            // Image weight: V3 remix only (scale 0-1 to the API's 1-100)
            if (hasInitImage && !hasMask && input.TryGet(SwarmUIAPIBackends.ImageWeightParam_Ideogram, out double weight))
                requestBody["image_weight"] = Math.Clamp((int)Math.Round(weight * 100), 1, 100);
        }
        // Input images are attached as multipart files by DynamicAPIBackend, so they are not part of this body.
        // Legacy generate takes image_request as JSON; legacy remix takes it as a multipart field next to image_file.
        if (isV3 || isEdit)
        {
            return requestBody;
        }
        return new JObject { ["image_request"] = requestBody };
    }

    public override void AddAuthHeaders(HttpRequestMessage request, string apiKey, ProviderDefinition provider)
    {
        request.Headers.TryAddWithoutValidation("Api-Key", apiKey);
    }

    public override async Task<byte[][]> ProcessResponse(JObject response, ProviderDefinition provider, string apiKey = null)
    {
        JArray data = response["data"] as JArray;
        if (data is null || data.Count == 0)
        {
            throw new Exception("No image data in Ideogram response");
        }
        return await CollectImages(data, null, "url", "Ideogram");
    }
}

#endregion

#region Black Forest Labs Request Builder

public sealed class BlackForestRequestBuilder : BaseRequestBuilder
{
    public override JObject BuildRequest(T2IParamInput input, ModelDefinition model, ProviderDefinition provider)
    {
        if (model.Family == "video.bfl_flux3")
        {
            return BuildFlux3DirectRequest(input);
        }
        string modelId = model.Id;
        bool isFlux3 = modelId is "flux-3.1-image" or "flux-3-image" or "flux-3-image-klein";
        bool usesAspectRatio = isFlux3 || modelId is "flux-pro-1.1-ultra" or "flux-kontext-pro" or "flux-kontext-max";
        JObject request = new()
        {
            ["prompt"] = input.Get(T2IParamTypes.Prompt)
        };
        // Size: aspect_ratio for ultra/kontext, width+height for others
        if (usesAspectRatio)
        {
            if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_BlackForest, out string aspectRatio) && aspectRatio != "Custom"
                && (!isFlux3 || Flux3AspectRatios.Contains(aspectRatio)))
                request["aspect_ratio"] = aspectRatio;
        }
        else
        {
            if (input.TryGet(SwarmUIAPIBackends.WidthParam_BlackForest, out int width)) request["width"] = width;
            if (input.TryGet(SwarmUIAPIBackends.HeightParam_BlackForest, out int height)) request["height"] = height;
        }
        if (isFlux3)
        {
            BuildFlux3ImageRequest(input, request, modelId);
            return request;
        }
        // Common params
        if (input.TryGet(SwarmUIAPIBackends.SafetyTolerance_BlackForest, out int safety)) request["safety_tolerance"] = safety;
        if (input.TryGet(SwarmUIAPIBackends.SeedParam_BlackForest, out long seed) && seed >= 0) request["seed"] = seed;
        if (input.TryGet(SwarmUIAPIBackends.OutputFormatParam_BlackForest, out string format)) request["output_format"] = format;
        // Guidance and steps: flux-dev and flux-2-flex both expose them
        if (modelId is "flux-dev")
        {
            if (input.TryGet(SwarmUIAPIBackends.GuidanceParam_BlackForest, out double guidance)) request["guidance"] = guidance;
            if (input.TryGet(SwarmUIAPIBackends.StepsParam_BlackForest, out int steps)) request["steps"] = steps;
        }
        else if (modelId is "flux-2-flex")
        {
            if (input.TryGet(SwarmUIAPIBackends.GuidanceParam_Flux2Flex, out double flexGuidance)) request["guidance"] = Math.Clamp(flexGuidance, 1.5, 10);
            if (input.TryGet(SwarmUIAPIBackends.StepsParam_BlackForest, out int flexSteps)) request["steps"] = Math.Clamp(flexSteps, 1, 50);
        }
        // Prompt upsampling: FLUX.1 and FLUX.2 [flex] take prompt_upsampling; FLUX.2 [pro] and [max] take disable_pup;
        // klein has no upsampling.
        if (!modelId.StartsWith("flux-2-"))
        {
            if (input.TryGet(SwarmUIAPIBackends.PromptUpsampling_BlackForest, out bool upsample)) request["prompt_upsampling"] = upsample;
        }
        else if (input.TryGet(SwarmUIAPIBackends.PromptUpsamplingParam_Flux2, out bool flux2Upsample))
        {
            if (modelId is "flux-2-flex") request["prompt_upsampling"] = flux2Upsample;
            else if (!flux2Upsample) request["disable_pup"] = true;
        }
        // Raw mode: ultra only
        if (modelId == "flux-pro-1.1-ultra")
        {
            if (input.TryGet(SwarmUIAPIBackends.RawModeParam_BlackForest, out bool raw)) request["raw"] = raw;
        }
        // Image input: use core Swarm InitImage, sent as input_image (Kontext, FLUX.2) or image_prompt (FLUX 1.1, Dev)
        if (input.TryGet(T2IParamTypes.InitImage, out Image initImg) && initImg?.RawData is not null)
        {
            string base64Image = Convert.ToBase64String(initImg.RawData);
            if (modelId is "flux-kontext-pro" or "flux-kontext-max" or "flux-2-pro" or "flux-2-max" or "flux-2-flex" or "flux-2-klein-9b" or "flux-2-klein-4b")
            {
                request["input_image"] = base64Image;
                // Extra references: FLUX.2 takes input_image_2 onward (klein up to 4, others up to 8); Kontext up to input_image_4.
                int maxInputImages = modelId.StartsWith("flux-2-klein-") || modelId.StartsWith("flux-kontext-") ? 4 : 8;
                if (UrlList(input, SwarmUIAPIBackends.RefImageUrlsParam) is JArray extras)
                {
                    for (int i = 0; i < extras.Count && i + 2 <= maxInputImages; i++)
                    {
                        request[$"input_image_{i + 2}"] = extras[i];
                    }
                }
            }
            else
            {
                request["image_prompt"] = base64Image;
            }
        }
        // Image prompt strength: ultra only (controls blend between prompt and image)
        if (modelId == "flux-pro-1.1-ultra")
        {
            if (input.TryGet(SwarmUIAPIBackends.ImagePromptStrengthParam_BlackForest, out double strength)) request["image_prompt_strength"] = strength;
        }
        return request;
    }

    /// <summary>Aspect ratios the FLUX 3 image endpoints accept; anything else is left to the model's 'auto'.</summary>
    private static readonly HashSet<string> Flux3AspectRatios =
        ["21:9", "2:1", "16:9", "3:2", "7:5", "4:3", "5:4", "1:1", "4:5", "3:4", "5:7", "2:3", "9:16", "1:2"];

    /// <summary>FLUX 3 / 3.1 / 3 Klein image models: one endpoint for generation and editing. Reference images go in the
    /// 'images' array (up to 10); output_format is jpeg or png only; safety_tolerance is 0-4 on the non-Klein models.</summary>
    private static void BuildFlux3ImageRequest(T2IParamInput input, JObject request, string modelId)
    {
        if (input.TryGet(SwarmUIAPIBackends.OutputFormatParam_BlackForest, out string format) && format is "jpeg" or "png") request["output_format"] = format;
        if (modelId == "flux-3-image-klein")
        {
            if (input.TryGet(SwarmUIAPIBackends.SeedParam_BlackForest, out long seed) && seed >= 0) request["seed"] = seed;
        }
        else if (input.TryGet(SwarmUIAPIBackends.SafetyTolerance_BlackForest, out int safety))
        {
            request["safety_tolerance"] = Math.Clamp(safety, 0, 4);
        }
        if (input.TryGet(T2IParamTypes.InitImage, out Image initImg) && initImg?.RawData is not null)
        {
            JArray images = new(Convert.ToBase64String(initImg.RawData));
            if (UrlList(input, SwarmUIAPIBackends.RefImageUrlsParam) is JArray extras)
            {
                foreach (JToken extra in extras)
                {
                    if (images.Count >= 10) break;
                    images.Add(extra);
                }
            }
            request["images"] = images;
        }
    }

    /// <summary>FLUX 3 on BFL's own API is a discriminated union on 'mode'. Supplying an Init Image switches
    /// from text-to-video to image-continuation, where the image becomes the first keyframe.
    /// There is no seed field in this schema.</summary>
    private static JObject BuildFlux3DirectRequest(T2IParamInput input)
    {
        JObject request = new()
        {
            ["prompt"] = input.Get(T2IParamTypes.Prompt),
            ["version"] = "latest"
        };
        bool hasImage = input.TryGet(T2IParamTypes.InitImage, out Image initImg) && initImg?.RawData is not null;
        if (hasImage)
        {
            // A single opening frame is sent as one base64 string; the array form is only for timestamped [seconds, image] pairs.
            request["mode"] = "i2v";
            request["keyframes"] = Convert.ToBase64String(initImg.RawData);
        }
        else
        {
            request["mode"] = "t2v";
        }
        if (input.TryGet(SwarmUIAPIBackends.DurationParam_Flux3, out string duration))
        {
            // 'auto' stays a string; a concrete length is an integer in this schema.
            request["duration"] = int.TryParse(duration, out int seconds) ? seconds : duration;
        }
        if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_Flux3, out string aspect)) request["aspect_ratio"] = aspect;
        if (input.TryGet(SwarmUIAPIBackends.ResolutionParam_Flux3Bfl, out string resolution)) request["resolution"] = resolution;
        if (input.TryGet(SwarmUIAPIBackends.GenerateAudioParam_FalVideo, out bool audio)) request["generate_audio"] = audio;
        if (input.TryGet(SwarmUIAPIBackends.SafetyToleranceParam_Flux3, out int safety)) request["safety_tolerance"] = safety;
        return request;
    }

    public override string GetEndpointUrl(ModelDefinition model, ProviderDefinition provider, T2IParamInput input)
    {
        return $"{provider.BaseUrl}/v1/{model.Id}";
    }

    public override void AddAuthHeaders(HttpRequestMessage request, string apiKey, ProviderDefinition provider)
    {
        request.Headers.TryAddWithoutValidation("x-key", apiKey);
    }

    public override async Task<byte[][]> ProcessResponse(JObject response, ProviderDefinition provider, string apiKey = null)
    {
        if (string.IsNullOrEmpty(apiKey))
        {
            throw new Exception("Black Forest Labs polling needs an API key.");
        }
        string pollingUrl = response["polling_url"]?.ToString();
        if (string.IsNullOrEmpty(pollingUrl))
        {
            throw new Exception($"Black Forest Labs response missing polling_url. Response: {response}");
        }
        return [await PollForResult(pollingUrl, apiKey)];
    }

    private async Task<byte[]> PollForResult(string pollingUrl, string apiKey)
    {
        // Video jobs run for minutes, so the budget is 450 polls at 2 seconds each.
        int maxAttempts = 450;
        int delayMs = 2000;
        for (int i = 0; i < maxAttempts; i++)
        {
            await Task.Delay(delayMs);
            using HttpRequestMessage pollRequest = new(HttpMethod.Get, pollingUrl);
            pollRequest.Headers.TryAddWithoutValidation("x-key", apiKey);
            pollRequest.Headers.TryAddWithoutValidation("accept", "application/json");
            HttpResponseMessage pollResponse = await HttpClient.SendAsync(pollRequest);
            string content = await pollResponse.Content.ReadAsStringAsync();
            JObject result = JObject.Parse(content);
            string status = result["status"]?.ToString();
            Logs.Verbose($"[BFL] Polling status: {status}");
            if (status is "Ready")
            {
                // The finished image or video URL is result.sample.
                string sampleUrl = result["result"]?["sample"]?.ToString();
                if (string.IsNullOrEmpty(sampleUrl))
                {
                    throw new Exception($"BFL result ready but carried no sample URL. Result: {result["result"]}");
                }
                return await DownloadImageFromUrl(sampleUrl);
            }
            if (status is "Error" or "Failed" or "Request Moderated" or "Content Moderated")
            {
                throw new Exception($"BFL generation failed with status '{status}': {result}");
            }
        }
        throw new Exception($"BFL polling timed out after {maxAttempts * delayMs / 1000} seconds");
    }
}

#endregion

#region Grok Request Builder

public sealed class GrokRequestBuilder : BaseRequestBuilder
{
    /// <summary>Video jobs are asynchronous: start at /v1/videos/generations, then poll /v1/videos/{request_id}.</summary>
    public const string VideoGenerationUrl = "https://api.x.ai/v1/videos/generations";
    private const string VideoPollUrl = "https://api.x.ai/v1/videos/";

    public const string VideoEditUrl = "https://api.x.ai/v1/videos/edits";
    public const string VideoExtensionUrl = "https://api.x.ai/v1/videos/extensions";

    /// <summary>Edit and extension are separate endpoints that both run on the original grok-imagine-video model.</summary>
    private static JObject BuildVideoRequest(T2IParamInput input, ModelDefinition model)
    {
        bool edit = model.ExtraFlags.Contains("grok_video_edit");
        bool extend = model.ExtraFlags.Contains("grok_video_extend");
        JObject request = new()
        {
            ["model"] = edit || extend ? "grok-imagine-video" : model.Id,
            ["prompt"] = input.Get(T2IParamTypes.Prompt)
        };
        if (edit || extend)
        {
            if (!input.TryGet(SwarmUIAPIBackends.VideoUrlParam_FalUtility, out string videoUrl) || string.IsNullOrWhiteSpace(videoUrl))
            {
                throw new Exception("Grok video edit and extension need an Input Video URL (.mp4, public URL).");
            }
            request["video"] = new JObject { ["url"] = videoUrl.Trim() };
            if (extend && input.TryGet(SwarmUIAPIBackends.ExtendDurationParam_GrokVideo, out string extra) && int.TryParse(extra, out int more))
            {
                request["duration"] = Math.Clamp(more, 2, 10);
            }
            return request;
        }
        bool hasImage = input.TryGet(T2IParamTypes.InitImage, out Image initImg) && initImg?.RawData is not null;
        if (hasImage)
        {
            // Image-to-video: the image becomes the first frame and fixes the aspect ratio
            request["image"] = new JObject { ["url"] = $"data:image/png;base64,{Convert.ToBase64String(initImg.RawData)}" };
        }
        else if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_GrokVideo, out string aspect) && !string.IsNullOrEmpty(aspect))
        {
            request["aspect_ratio"] = aspect;
        }
        if (input.TryGet(SwarmUIAPIBackends.DurationParam_GrokVideo, out string duration) && int.TryParse(duration, out int seconds))
        {
            request["duration"] = Math.Clamp(seconds, 1, 15);
        }
        if (input.TryGet(SwarmUIAPIBackends.ResolutionParam_GrokVideo, out string resolution) && !string.IsNullOrEmpty(resolution))
        {
            // The original grok-imagine-video model tops out at 720p
            request["resolution"] = resolution == "1080p" && model.ExtraFlags.Contains("grok_video_720") ? "720p" : resolution;
        }
        if (input.TryGet(SwarmUIAPIBackends.GenerateAudioParam_GrokVideo, out bool audio) && !audio)
        {
            request["generate_audio"] = false;
        }
        if (UrlList(input, SwarmUIAPIBackends.RefImageUrlsParam) is JArray refs)
        {
            request["reference_images"] = new JArray(refs.Select(url => new JObject { ["url"] = url }));
        }
        if (UrlList(input, SwarmUIAPIBackends.VoicesParam_GrokVideo) is JArray voices)
        {
            request["reference_audios"] = new JArray(voices.Take(3).Select(voice => new JObject { ["voice_id"] = voice }));
        }
        if (input.TryGet(SwarmUIAPIBackends.LastFrameParam_GrokVideo, out string lastFrame) && !string.IsNullOrWhiteSpace(lastFrame))
        {
            request["last_frame"] = new JObject { ["url"] = lastFrame.Trim() };
        }
        return request;
    }

    private async Task<byte[]> PollVideo(string requestId, string apiKey)
    {
        // Videos take minutes: 5-second polls for up to 20 minutes
        const int maxAttempts = 240;
        const int delayMs = 5000;
        for (int i = 0; i < maxAttempts; i++)
        {
            await Task.Delay(delayMs);
            using HttpRequestMessage poll = new(HttpMethod.Get, VideoPollUrl + Uri.EscapeDataString(requestId));
            poll.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);
            HttpResponseMessage pollResponse = await HttpClient.SendAsync(poll);
            string content = await pollResponse.Content.ReadAsStringAsync();
            if (!pollResponse.IsSuccessStatusCode)
            {
                throw new Exception($"Grok video poll failed ({(int)pollResponse.StatusCode}): {content}");
            }
            JObject result = JObject.Parse(content);
            string status = result["status"]?.ToString();
            Logs.Verbose($"[Grok] Video poll status: {status}");
            if (status is "done")
            {
                string url = result["video"]?["url"]?.ToString();
                if (string.IsNullOrEmpty(url))
                {
                    throw new Exception($"Grok video finished without a URL (it may have been blocked by moderation). Result: {result}");
                }
                return await DownloadImageFromUrl(url);
            }
            if (status is "failed" or "expired")
            {
                throw new Exception($"Grok video generation {status}: {result}");
            }
        }
        throw new Exception($"Grok video generation timed out after {maxAttempts * delayMs / 1000} seconds");
    }

    public override JObject BuildRequest(T2IParamInput input, ModelDefinition model, ProviderDefinition provider)
    {
        if (model.Modality == ModelModality.Video)
        {
            return BuildVideoRequest(input, model);
        }
        JObject request = new()
        {
            ["prompt"] = input.Get(T2IParamTypes.Prompt),
            ["model"] = model.Id,
            ["n"] = GetNumImages(input),
            ["response_format"] = "b64_json"
        };
        if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_Grok, out string aspect) && !string.IsNullOrEmpty(aspect))
            request["aspect_ratio"] = aspect;
        if (input.TryGet(SwarmUIAPIBackends.ResolutionParam_Grok, out string resolution) && !string.IsNullOrEmpty(resolution))
            request["resolution"] = resolution;
        // Image editing: the edits endpoint takes the source image as an object (see DynamicAPIBackend.GetBaseUrl)
        if (input.TryGet(T2IParamTypes.InitImage, out Image initImg) && initImg?.RawData is not null)
        {
            string base64Image = Convert.ToBase64String(initImg.RawData);
            request["image"] = new JObject { ["url"] = $"data:image/png;base64,{base64Image}" };
        }
        return request;
    }

    public override async Task<byte[][]> ProcessResponse(JObject response, ProviderDefinition provider, string apiKey = null)
    {
        string requestId = response["request_id"]?.ToString();
        if (!string.IsNullOrEmpty(requestId))
        {
            if (string.IsNullOrEmpty(apiKey))
            {
                throw new Exception("Grok video polling needs an API key.");
            }
            return [await PollVideo(requestId, apiKey)];
        }
        JArray data = response["data"] as JArray;
        if (data is null || data.Count is 0)
        {
            throw new Exception("No image data in Grok response");
        }
        return await CollectImages(data, "b64_json", "url", "Grok");
    }
}

#endregion

#region Google Request Builder

public sealed class GoogleRequestBuilder : BaseRequestBuilder
{
    /// <summary>Checks if a model is a Gemini 3 series image model that supports the imageSize parameter.</summary>
    private static bool IsGemini3Model(string modelId)
    {
        return modelId is "gemini-3.1-flash-image" or "gemini-3.1-flash-lite-image" or "gemini-nano-banana-2.1" or "gemini-3-pro-image" or "gemini-nano-banana-3";
    }

    /// <summary>Models documented to accept the extra-wide 1:4, 4:1, 1:8 and 8:1 aspect ratios.</summary>
    private static bool SupportsExtremeAspects(string modelId)
    {
        return modelId is "gemini-nano-banana-3" or "gemini-nano-banana-2.1" or "gemini-3.1-flash-image";
    }

    public const string InteractionsUrl = "https://generativelanguage.googleapis.com/v1beta/interactions";

    /// <summary>Gemini Omni video goes through the Interactions API: input items, a response_format block, and the finished video
    /// returned inline as base64 in the model_output step.</summary>
    private static JObject BuildOmniVideoRequest(T2IParamInput input, ModelDefinition model)
    {
        JArray items = [];
        if (input.TryGet(T2IParamTypes.InitImage, out Image startImage) && startImage?.RawData is not null)
        {
            items.Add(new JObject { ["type"] = "image", ["data"] = Convert.ToBase64String(startImage.RawData), ["mime_type"] = "image/png" });
        }
        items.Add(new JObject { ["type"] = "text", ["text"] = input.Get(T2IParamTypes.Prompt) });
        JObject format = new() { ["type"] = "video" };
        if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_Omni, out string aspect) && !string.IsNullOrEmpty(aspect)) format["aspect_ratio"] = aspect;
        if (input.TryGet(SwarmUIAPIBackends.ResolutionParam_Omni, out string resolution) && !string.IsNullOrEmpty(resolution)) format["resolution"] = resolution;
        if (input.TryGet(SwarmUIAPIBackends.DurationParam_Omni, out string duration) && int.TryParse(duration, out int seconds))
        {
            format["duration"] = $"{Math.Clamp(seconds, 3, 15)}s";
        }
        return new JObject { ["model"] = model.Id, ["input"] = items, ["response_format"] = format };
    }

    public override JObject BuildRequest(T2IParamInput input, ModelDefinition model, ProviderDefinition provider)
    {
        if (model.Modality == ModelModality.Video)
        {
            return BuildOmniVideoRequest(input, model);
        }
        JArray parts = new() { new JObject { ["text"] = input.Get(T2IParamTypes.Prompt) } };
        // Image editing: send init image as inline data in contents
        if (input.TryGet(T2IParamTypes.InitImage, out Image initImg) && initImg?.RawData is not null)
        {
            string base64Image = Convert.ToBase64String(initImg.RawData);
            parts.Insert(0, new JObject
            {
                ["inlineData"] = new JObject
                {
                    ["mimeType"] = "image/png",
                    ["data"] = base64Image
                }
            });
        }
        JObject genConfig = new()
        {
            ["responseModalities"] = new JArray { "TEXT", "IMAGE" }
        };
        // Build imageConfig with aspectRatio and optional imageSize
        JObject imageConfig = new();
        bool hasImageConfig = false;
        if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_Google, out string geminiAspect) && !string.IsNullOrEmpty(geminiAspect)
            && (SupportsExtremeAspects(model.Id) || geminiAspect is not ("1:4" or "4:1" or "1:8" or "8:1")))
        {
            imageConfig["aspectRatio"] = geminiAspect;
            hasImageConfig = true;
        }
        // imageSize: only sent to Gemini 3 series image models
        if (IsGemini3Model(model.Id) && input.TryGet(SwarmUIAPIBackends.ImageSizeParam_GoogleGemini3, out string imageSize) && !string.IsNullOrEmpty(imageSize))
        {
            // 8K is a Nano Banana 3 tier; everything else tops out at 4K
            imageConfig["imageSize"] = imageSize == "8K" && model.Id != "gemini-nano-banana-3" ? "4K" : imageSize;
            hasImageConfig = true;
        }
        if (model.ExtraFlags.Contains("google_nb3_params") && input.TryGet(SwarmUIAPIBackends.BackgroundParam_Google, out string background) && background is "opaque" or "transparent")
        {
            imageConfig["background"] = background;
            hasImageConfig = true;
        }
        if (hasImageConfig)
        {
            genConfig["imageConfig"] = imageConfig;
        }
        return new JObject
        {
            ["contents"] = new JArray { new JObject { ["parts"] = parts } },
            ["generationConfig"] = genConfig
        };
    }

    public override string GetEndpointUrl(ModelDefinition model, ProviderDefinition provider, T2IParamInput input)
    {
        return model.Modality == ModelModality.Video ? InteractionsUrl : $"{provider.BaseUrl}/{model.Id}:generateContent";
    }

    public override async Task<byte[][]> ProcessResponse(JObject response, ProviderDefinition provider, string apiKey = null)
    {
        if (response["steps"] is JArray steps)
        {
            foreach (JToken step in steps)
            {
                if (step["type"]?.ToString() != "model_output" || step["content"] is not JArray content) continue;
                foreach (JToken item in content)
                {
                    string data = item["data"]?.ToString();
                    if (item["type"]?.ToString() == "video" && !string.IsNullOrEmpty(data))
                    {
                        return [DecodeBase64Image(data)];
                    }
                }
            }
            throw new Exception($"Gemini Omni returned no video (status: {response["status"]}). It may have been blocked by safety filters.");
        }
        JArray candidates = response["candidates"] as JArray;
        if (candidates is not null && candidates.Count > 0)
        {
            List<byte[]> parsed = [];
            foreach (JToken candidate in candidates)
            {
                if (candidate["content"]?["parts"] is not JArray parts)
                {
                    continue;
                }
                foreach (JToken part in parts)
                {
                    string base64 = part["inlineData"]?["data"]?.ToString();
                    if (!string.IsNullOrEmpty(base64))
                    {
                        parsed.Add(DecodeBase64Image(base64));
                    }
                }
            }
            if (parsed.Count > 0)
            {
                return [.. parsed];
            }
        }
        throw new Exception("Google response missing image data");
    }
}

#endregion

#region Fal.ai Request Builder

public sealed class FalRequestBuilder : BaseRequestBuilder
{
    /// <summary>Fills in the params for one model family. Families are declared on the model, never inferred from its name.</summary>
    private delegate void FamilyBuilder(T2IParamInput input, JObject request, ModelDefinition model);

    private static readonly Dictionary<string, FamilyBuilder> Families = new()
    {
        ["image.standard"] = (i, r, m) => BuildStandardImageParams(i, r),
        ["image.flux2"] = (i, r, m) => BuildFlux2ImageParams(i, r),
        ["image.flux2_edit"] = (i, r, m) => BuildFlux2EditParams(i, r, sampling: false, batch: false, expansion: false),
        ["image.flux2_edit_flex"] = (i, r, m) => BuildFlux2EditParams(i, r, sampling: true, batch: false, expansion: false),
        ["image.flux2_edit_dev"] = (i, r, m) => BuildFlux2EditParams(i, r, sampling: true, batch: true, expansion: true),
        ["image.qwen2"] = (i, r, m) => BuildQwen2ImageParams(i, r),
        ["image.zimage"] = (i, r, m) => BuildZImageParams(i, r),
        ["image.nanobanana2"] = (i, r, m) => BuildNanoBanana2Params(i, r),
        ["image.aspect"] = (i, r, m) => BuildAspectRatioImageParams(i, r, m.Id),
        ["image.aspect_res"] = (i, r, m) => BuildAspectRatioImageParams(i, r, m.Id),
        // Edit endpoints whose schema differs from image.standard: a required mask_url, or 'instruction' in place of 'prompt'.
        ["image.mask_edit"] = (i, r, m) => BuildMaskEditImageParams(i, r, m),
        ["image.bria_edit"] = (i, r, m) => BuildBriaEditParams(i, r, m),
        ["image.recraft"] = (i, r, m) => BuildRecraftImageParams(i, r),
        ["image.recraft4"] = (i, r, m) => BuildRecraft4ImageParams(i, r),
        ["image.nanobanana21"] = (i, r, m) => BuildNanoBanana21Params(i, r),
        ["image.flux3"] = (i, r, m) => BuildFlux3FalImageParams(i, r),
        ["image.bria"] = (i, r, m) => BuildBriaImageParams(i, r),
        ["video.kling"] = (i, r, m) => BuildKlingVideoParams(i, r),
        ["video.kling_start_image"] = (i, r, m) => BuildKlingStartImageParams(i, r),
        ["video.kling4"] = (i, r, m) => BuildKling4VideoParams(i, r, aspect: true),
        ["video.kling4_i2v"] = (i, r, m) => BuildKling4VideoParams(i, r, aspect: false),
        ["video.veo"] = (i, r, m) => BuildVeoVideoParams(i, r),
        ["video.veo_ref"] = (i, r, m) => BuildVeoRefVideoParams(i, r, m),
        ["video.luma"] = (i, r, m) => BuildLumaVideoParams(i, r),
        ["video.minimax"] = (i, r, m) => BuildMiniMaxVideoParams(i, r),
        ["video.hunyuan"] = (i, r, m) => BuildHunyuanVideoParams(i, r),
        ["video.grok"] = (i, r, m) => BuildGrokVideoParams(i, r),
        ["video.wan3"] = (i, r, m) => BuildWan3VideoParams(i, r, endImage: false),
        ["video.wan3_i2v"] = (i, r, m) => BuildWan3VideoParams(i, r, endImage: true),
        ["video.vidu4"] = (i, r, m) => BuildVidu4VideoParams(i, r),
        ["video.pixverse6"] = (i, r, m) => BuildPixVerse6VideoParams(i, r, m, aspect: true),
        ["video.pixverse6_i2v"] = (i, r, m) => BuildPixVerse6VideoParams(i, r, m, aspect: false),
        ["video.ltx25_pro"] = (i, r, m) => BuildLtx25VideoParams(i, r, fast: false, aspect: true, endImage: false),
        ["video.ltx25_pro_i2v"] = (i, r, m) => BuildLtx25VideoParams(i, r, fast: false, aspect: false, endImage: true),
        ["video.ltx25_fast"] = (i, r, m) => BuildLtx25VideoParams(i, r, fast: true, aspect: true, endImage: false),
        ["video.ltx25_fast_i2v"] = (i, r, m) => BuildLtx25VideoParams(i, r, fast: true, aspect: false, endImage: true),
        ["video.luma32"] = (i, r, m) => BuildLuma32VideoParams(i, r, endImage: false),
        ["video.luma32_i2v"] = (i, r, m) => BuildLuma32VideoParams(i, r, endImage: true),
        ["video.kandinsky6"] = (i, r, m) => BuildKandinsky6VideoParams(i, r, aspect: true),
        ["video.kandinsky6_i2v"] = (i, r, m) => BuildKandinsky6VideoParams(i, r, aspect: false),
        ["video.h3max"] = (i, r, m) => BuildH3MaxVideoParams(i, r, aspect: true, endImage: false),
        ["video.h3max_i2v"] = (i, r, m) => BuildH3MaxVideoParams(i, r, aspect: false, endImage: true),
        ["video.omni"] = (i, r, m) => BuildOmniVideoParams(i, r, endImage: false),
        ["video.omni_i2v"] = (i, r, m) => BuildOmniVideoParams(i, r, endImage: true),
        ["video.wan3_ref"] = (i, r, m) => BuildWan3RefVideoParams(i, r),
        ["video.h3max_ref"] = (i, r, m) => BuildH3MaxRefVideoParams(i, r),
        ["video.kling4_ref"] = (i, r, m) => BuildKling4RefVideoParams(i, r),
        ["video.vidu4_ref"] = (i, r, m) => BuildVidu4RefVideoParams(i, r),
        ["video.omni_ref"] = (i, r, m) => BuildOmniRefVideoParams(i, r),
        ["image.flux2_fast"] = (i, r, m) => BuildFlux2FastImageParams(i, r),
        ["image.flux2_fast_edit"] = (i, r, m) => BuildFlux2EditParams(i, r, sampling: false, batch: true, expansion: true),
        ["image.krea3"] = (i, r, m) => BuildKrea3ImageParams(i, r),
        ["image.mai"] = (i, r, m) => BuildMaiImageParams(i, r, edit: false),
        ["image.mai_edit"] = (i, r, m) => BuildMaiImageParams(i, r, edit: true),
        ["image.muse"] = (i, r, m) => BuildMuseImageParams(i, r),
        ["image.uni1"] = (i, r, m) => BuildUni1ImageParams(i, r, edit: false),
        ["image.uni1_edit"] = (i, r, m) => BuildUni1ImageParams(i, r, edit: true),
        ["image.h3img"] = (i, r, m) => BuildH3ImageParams(i, r, edit: false),
        ["image.h3img_edit"] = (i, r, m) => BuildH3ImageParams(i, r, edit: true),
        ["image.fibo2"] = (i, r, m) => BuildFibo2ImageParams(i, r, edit: false),
        ["image.fibo2_edit"] = (i, r, m) => BuildFibo2ImageParams(i, r, edit: true),
        ["video.grok_edit"] = (i, r, m) => BuildGrokVideoEditParams(i, r, m),
        ["video.seedance1"] = (i, r, m) => BuildSeedance1VideoParams(i, r),
        ["video.seedance2"] = (i, r, m) =>
        {
            BuildSeedance2VideoParams(i, r);
            if (m.ExtraFlags.Contains("fal_seedance_ref_params"))
            {
                AddReferenceUrls(i, r, "image_urls", "video_urls", "audio_urls");
            }
        },
        ["video.wan22"] = (i, r, m) => BuildWan22VideoParams(i, r),
        ["video.pixverse"] = (i, r, m) => BuildPixVerseVideoParams(i, r),
        ["video.ltx2"] = (i, r, m) => BuildLtx2VideoParams(i, r),
        ["video.ltx13b"] = (i, r, m) => BuildLtx13bVideoParams(i, r),
        ["video.vidu"] = (i, r, m) => BuildViduVideoParams(i, r),
        ["video.pika"] = (i, r, m) => BuildPikaVideoParams(i, r),
        ["video.kandinsky"] = (i, r, m) => BuildKandinskyVideoParams(i, r),
        ["video.cogvideox"] = (i, r, m) => BuildCogVideoXParams(i, r),
        ["video.wan25"] = (i, r, m) => BuildWan25VideoParams(i, r),
        ["video.wan26"] = (i, r, m) => BuildWan26VideoParams(i, r),
        ["video.wan27"] = (i, r, m) => BuildWan27VideoParams(i, r, aspect: true, endImage: false),
        ["video.wan27_i2v"] = (i, r, m) => BuildWan27VideoParams(i, r, aspect: false, endImage: true),
        ["video.wan27_ref"] = (i, r, m) => BuildWan27RefVideoParams(i, r),
        ["video.flux3"] = (i, r, m) => BuildFlux3VideoParams(i, r),
        ["video.h3"] = (i, r, m) => BuildH3VideoParams(i, r, aspect: SwarmUIAPIBackends.AspectRatioParam_H3, endImage: false, refs: false),
        ["video.h3_i2v"] = (i, r, m) => BuildH3VideoParams(i, r, aspect: null, endImage: true, refs: false),
        ["video.h3_ref"] = (i, r, m) => BuildH3VideoParams(i, r, aspect: SwarmUIAPIBackends.AspectRatioParam_H3Ref, endImage: false, refs: true),
        ["video.kling_turbo"] = (i, r, m) => BuildKlingTurboVideoParams(i, r),
        ["video.seedance25"] = (i, r, m) => BuildSeedance25VideoParams(i, r, m, endImage: false),
        ["video.seedance25_i2v"] = (i, r, m) => BuildSeedance25VideoParams(i, r, m, endImage: true),
        ["utility.image"] = (i, r, m) => BuildUtilityImageParams(i, r),
        ["utility.video"] = (i, r, m) => BuildUtilityVideoParams(i, r)
    };

    public override JObject BuildRequest(T2IParamInput input, ModelDefinition model, ProviderDefinition provider)
    {
        if (!Families.TryGetValue(model.Family, out FamilyBuilder buildFamily))
        {
            throw new Exception($"Fal model '{model.Id}' declares unknown param family '{model.Family}'");
        }
        JObject request = [];
        if (model.Modality != ModelModality.Utility)
        {
            request["prompt"] = input.Get(T2IParamTypes.Prompt);
        }
        AttachInputMedia(input, request, model);
        buildFamily(input, request, model);
        // Videos are polled rather than returned inline, so sync_mode only applies to image/utility results.
        if (model.Modality != ModelModality.Video)
        {
            request["sync_mode"] = true;
        }
        return request;
    }

    /// <summary>Attaches the user's init/reference image, in whichever shape the family expects.</summary>
    private static void AttachInputMedia(T2IParamInput input, JObject request, ModelDefinition model)
    {
        if (!model.SupportsInitImage || model.Family == "utility.video")
        {
            return;
        }
        if (!input.TryGet(T2IParamTypes.InitImage, out Image img) || img?.RawData is null)
        {
            return;
        }
        string dataUrl = $"data:image/png;base64,{Convert.ToBase64String(img.RawData)}";
        request["image_url"] = dataUrl;
        if (model.Modality == ModelModality.Image)
        {
            request["image_urls"] = new JArray(dataUrl);
        }
    }

    /// <summary>Standard Fal image params: image_size, guidance, steps, seed, safety_checker, output_format, negative_prompt.</summary>
    private static void BuildStandardImageParams(T2IParamInput input, JObject request)
    {
        if (input.TryGet(SwarmUIAPIBackends.ImageSizeParam_Fal, out string imageSize)) request["image_size"] = imageSize;
        else request["image_size"] = "landscape_4_3";
        request["num_images"] = GetNumImages(input);
        if (input.TryGet(SwarmUIAPIBackends.SeedParam_Fal, out long seed) && seed >= 0) request["seed"] = seed;
        if (input.TryGet(SwarmUIAPIBackends.GuidanceScaleParam_Fal, out double guidance)) request["guidance_scale"] = guidance;
        if (input.TryGet(SwarmUIAPIBackends.NumInferenceStepsParam_Fal, out int steps)) request["num_inference_steps"] = steps;
        if (input.TryGet(SwarmUIAPIBackends.OutputFormatParam_Fal, out string format)) request["output_format"] = format;
        if (input.TryGet(SwarmUIAPIBackends.SafetyCheckerParam_Fal, out bool safety)) request["enable_safety_checker"] = safety;
        // Negative prompt: SD, HiDream, Qwen, Sana, Lumina, Kolors, Playground
        if (input.TryGet(SwarmUIAPIBackends.NegativePromptParam_FalImage, out string negPrompt) && !string.IsNullOrEmpty(negPrompt))
            request["negative_prompt"] = negPrompt;
    }

    /// <summary>FLUX.2 image models: image_size, seed, output_format, safety. No batch, steps, guidance
    /// or negative prompt - the endpoint declares none of them.</summary>
    private static void BuildFlux2ImageParams(T2IParamInput input, JObject request)
    {
        request["image_size"] = input.TryGet(SwarmUIAPIBackends.ImageSizeParam_Fal, out string size) ? size : "landscape_4_3";
        if (input.TryGet(SwarmUIAPIBackends.SeedParam_Fal, out long seed) && seed >= 0) request["seed"] = seed;
        if (input.TryGet(SwarmUIAPIBackends.OutputFormatParam_Fal, out string format)) request["output_format"] = format;
        if (input.TryGet(SwarmUIAPIBackends.SafetyCheckerParam_Fal, out bool safe)) request["enable_safety_checker"] = safe;
        if (input.TryGet(SwarmUIAPIBackends.SafetyToleranceParam_Flux2, out int tolerance)) request["safety_tolerance"] = tolerance;
    }

    /// <summary>FLUX.2 editing. All variants take image_urls plus an auto-capable image_size, seed and safety;
    /// flex and dev additionally take steps and guidance, and dev alone takes a batch count.</summary>
    private static void BuildFlux2EditParams(T2IParamInput input, JObject request, bool sampling, bool batch, bool expansion)
    {
        Put(input, request, "image_size", SwarmUIAPIBackends.ImageSizeParam_Flux2Edit);
        if (input.TryGet(SwarmUIAPIBackends.SeedParam_Fal, out long seed) && seed >= 0) request["seed"] = seed;
        if (input.TryGet(SwarmUIAPIBackends.OutputFormatParam_Fal, out string format)) request["output_format"] = format;
        if (input.TryGet(SwarmUIAPIBackends.SafetyCheckerParam_Fal, out bool safe)) request["enable_safety_checker"] = safe;
        if (input.TryGet(SwarmUIAPIBackends.SafetyToleranceParam_Flux2, out int tolerance)) request["safety_tolerance"] = tolerance;
        if (sampling)
        {
            if (input.TryGet(SwarmUIAPIBackends.GuidanceScaleParam_Fal, out double guidance)) request["guidance_scale"] = guidance;
            if (input.TryGet(SwarmUIAPIBackends.NumInferenceStepsParam_Fal, out int steps)) request["num_inference_steps"] = steps;
        }
        if (batch)
        {
            // dev caps at 4 input images and accepts a batch count; the others return exactly one.
            request["num_images"] = Math.Min(GetNumImages(input), 4);
        }
        if (expansion && input.TryGet(SwarmUIAPIBackends.PromptExpansionParam_Wan, out bool expand)) request["enable_prompt_expansion"] = expand;
        // These endpoints require image_urls; image_url is not part of their schema.
        request.Remove("image_url");
    }

    /// <summary>Qwen Image 2.0: image_size, batch, seed, negative prompt, prompt expansion. No steps or guidance.</summary>
    private static void BuildQwen2ImageParams(T2IParamInput input, JObject request)
    {
        request["image_size"] = input.TryGet(SwarmUIAPIBackends.ImageSizeParam_Fal, out string size) ? size : "square_hd";
        request["num_images"] = GetNumImages(input);
        if (input.TryGet(SwarmUIAPIBackends.SeedParam_Fal, out long seed) && seed >= 0) request["seed"] = seed;
        if (input.TryGet(SwarmUIAPIBackends.OutputFormatParam_Fal, out string format)) request["output_format"] = format;
        if (input.TryGet(SwarmUIAPIBackends.SafetyCheckerParam_Fal, out bool safe)) request["enable_safety_checker"] = safe;
        if (input.TryGet(SwarmUIAPIBackends.NegativePromptParam_FalImage, out string neg) && !string.IsNullOrEmpty(neg)) request["negative_prompt"] = neg;
        if (input.TryGet(SwarmUIAPIBackends.PromptExpansionParam_Wan, out bool expand)) request["enable_prompt_expansion"] = expand;
    }

    /// <summary>Z-Image Turbo: image_size, batch, steps, seed. No guidance or negative prompt.</summary>
    private static void BuildZImageParams(T2IParamInput input, JObject request)
    {
        request["image_size"] = input.TryGet(SwarmUIAPIBackends.ImageSizeParam_Fal, out string size) ? size : "landscape_4_3";
        request["num_images"] = GetNumImages(input);
        if (input.TryGet(SwarmUIAPIBackends.NumInferenceStepsParam_Fal, out int steps)) request["num_inference_steps"] = steps;
        if (input.TryGet(SwarmUIAPIBackends.SeedParam_Fal, out long seed) && seed >= 0) request["seed"] = seed;
        if (input.TryGet(SwarmUIAPIBackends.OutputFormatParam_Fal, out string format)) request["output_format"] = format;
        if (input.TryGet(SwarmUIAPIBackends.SafetyCheckerParam_Fal, out bool safe)) request["enable_safety_checker"] = safe;
        if (input.TryGet(SwarmUIAPIBackends.PromptExpansionParam_Wan, out bool expand)) request["enable_prompt_expansion"] = expand;
    }

    /// <summary>Nano Banana 2: extended aspect list, 0.5K-4K resolution, plus reasoning and web-search controls.</summary>
    private static void BuildNanoBanana2Params(T2IParamInput input, JObject request)
    {
        Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_NB2);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_NB2);
        Put(input, request, "thinking_level", SwarmUIAPIBackends.ThinkingLevelParam_NB2);
        Put(input, request, "system_prompt", SwarmUIAPIBackends.SystemPromptParam_NB2);
        request["num_images"] = GetNumImages(input);
        if (input.TryGet(SwarmUIAPIBackends.SeedParam_Fal, out long seed) && seed >= 0) request["seed"] = seed;
        if (input.TryGet(SwarmUIAPIBackends.OutputFormatParam_FalAspect, out string format)) request["output_format"] = format;
        if (input.TryGet(SwarmUIAPIBackends.SafetyToleranceParam_NB2, out int tolerance)) request["safety_tolerance"] = tolerance;
        if (input.TryGet(SwarmUIAPIBackends.WebSearchParam_NB2, out bool search)) request["enable_web_search"] = search;
    }

    /// <summary>Aspect ratio models: FLUX Ultra, Kling Image, Nano Banana. Use aspect_ratio + resolution instead of image_size.</summary>
    private static void BuildAspectRatioImageParams(T2IParamInput input, JObject request, string modelId)
    {
        if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_FalImage, out string aspectRatio) && aspectRatio != "auto")
            request["aspect_ratio"] = aspectRatio;
        // Resolution: Kling Image (1K/2K), Nano Banana (1K/2K/4K)
        if (input.TryGet(SwarmUIAPIBackends.ResolutionParam_FalImage, out string resolution))
            request["resolution"] = resolution;
        request["num_images"] = GetNumImages(input);
        // Seed: supported by FLUX Ultra, Nano Banana (NOT Kling Image)
        if (!modelId.StartsWith("Kling/"))
        {
            if (input.TryGet(SwarmUIAPIBackends.SeedParam_Fal, out long seed) && seed >= 0) request["seed"] = seed;
        }
        // Output format: all aspect ratio models support it
        if (input.TryGet(SwarmUIAPIBackends.OutputFormatParam_FalAspect, out string format)) request["output_format"] = format;
    }

    /// <summary>Converts the Mask Image param to a data URL, or null when none is set.</summary>
    private static string MaskDataUrl(T2IParamInput input)
        => input.TryGet(T2IParamTypes.MaskImage, out Image mask) && mask?.RawData is not null
            ? $"data:image/png;base64,{Convert.ToBase64String(mask.RawData)}" : null;

    /// <summary>Ideogram V3 Edit on fal: the standard image params plus a mask_url, which the endpoint requires.</summary>
    private static void BuildMaskEditImageParams(T2IParamInput input, JObject request, ModelDefinition model)
    {
        BuildStandardImageParams(input, request);
        request["mask_url"] = MaskDataUrl(input) ?? throw new Exception($"{model.Title} requires a Mask Image to mark the area to edit.");
    }

    /// <summary>Bria FIBO Edit: takes 'instruction' instead of 'prompt', plus an optional mask_url and steps_num.</summary>
    private static void BuildBriaEditParams(T2IParamInput input, JObject request, ModelDefinition model)
    {
        if (request.Remove("prompt", out JToken prompt)) request["instruction"] = prompt;
        if (MaskDataUrl(input) is string mask) request["mask_url"] = mask;
        if (input.TryGet(SwarmUIAPIBackends.NumInferenceStepsParam_Fal, out int steps)) request["steps_num"] = steps;
    }

    /// <summary>Recraft V4.1: image_size only. The V3 style presets are not part of its schema.</summary>
    private static void BuildRecraft4ImageParams(T2IParamInput input, JObject request)
    {
        request["image_size"] = input.TryGet(SwarmUIAPIBackends.ImageSizeParam_Fal, out string size) ? size : "square_hd";
    }

    /// <summary>Nano Banana 2.1: the Nano Banana 2 controls, except that 2.1 has no 0.5K resolution.</summary>
    private static void BuildNanoBanana21Params(T2IParamInput input, JObject request)
    {
        BuildNanoBanana2Params(input, request);
        if (request["resolution"]?.ToString() == "0.5K")
        {
            request.Remove("resolution");
        }
    }

    /// <summary>FLUX 3 / 3.1 on fal: aspect_ratio, a lowercase 1k/2k/4k resolution, and jpeg or png output.
    /// Edit endpoints take the init image as image_urls, which AttachInputMedia already sets.</summary>
    private static void BuildFlux3FalImageParams(T2IParamInput input, JObject request)
    {
        // The generic aspect list also offers 9:21, which FLUX 3 does not accept.
        if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_FalImage, out string aspect) && aspect != "9:21") request["aspect_ratio"] = aspect;
        if (input.TryGet(SwarmUIAPIBackends.ResolutionParam_FalImage, out string resolution)) request["resolution"] = resolution.ToLowerInvariant();
        if (input.TryGet(SwarmUIAPIBackends.OutputFormatParam_FalAspect, out string format) && format is "jpeg" or "png") request["output_format"] = format;
        request.Remove("image_url");
    }

    /// <summary>Kling 4.0: integer duration (3-30), aspect_ratio on text-to-video, and start_image_url on image-to-video.
    /// No audio, negative prompt or seed in its schema.</summary>
    private static void BuildKling4VideoParams(T2IParamInput input, JObject request, bool aspect)
    {
        PutInt(input, request, "duration", SwarmUIAPIBackends.DurationParam_Kling);
        if (aspect)
        {
            Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Kling);
        }
        else if (request.Remove("image_url", out JToken start))
        {
            request["start_image_url"] = start;
        }
    }

    /// <summary>Recraft V3: image_size + style, NO steps/guidance/seed.</summary>
    private static void BuildRecraftImageParams(T2IParamInput input, JObject request)
    {
        if (input.TryGet(SwarmUIAPIBackends.ImageSizeParam_Fal, out string imageSize)) request["image_size"] = imageSize;
        else request["image_size"] = "square_hd";
        if (input.TryGet(SwarmUIAPIBackends.StyleParam_Recraft, out string style) && !string.IsNullOrEmpty(style))
            request["style"] = style;
    }

    /// <summary>Bria FIBO: aspect_ratio + steps_num + guidance_scale + negative_prompt + seed. Uses non-standard param name 'steps_num'.</summary>
    private static void BuildBriaImageParams(T2IParamInput input, JObject request)
    {
        if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_FalImage, out string aspectRatio) && aspectRatio != "auto")
            request["aspect_ratio"] = aspectRatio;
        if (input.TryGet(SwarmUIAPIBackends.SeedParam_Fal, out long seed) && seed >= 0) request["seed"] = seed;
        if (input.TryGet(SwarmUIAPIBackends.GuidanceScaleParam_Fal, out double guidance)) request["guidance_scale"] = guidance;
        // Bria uses 'steps_num' instead of standard 'num_inference_steps'
        if (input.TryGet(SwarmUIAPIBackends.NumInferenceStepsParam_Fal, out int steps)) request["steps_num"] = steps;
        if (input.TryGet(SwarmUIAPIBackends.NegativePromptParam_FalImage, out string negPrompt) && !string.IsNullOrEmpty(negPrompt))
            request["negative_prompt"] = negPrompt;
    }

    /// <summary>Kling: duration (string: 3-15), aspect_ratio (16:9,9:16,1:1), generate_audio, negative_prompt. NO: seed, resolution</summary>
    private static void BuildKlingVideoParams(T2IParamInput input, JObject request)
    {
        if (input.TryGet(SwarmUIAPIBackends.DurationParam_Kling, out string duration))
        {
            request["duration"] = duration;
        }
        if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_Kling, out string aspectRatio))
        {
            request["aspect_ratio"] = aspectRatio;
        }
        if (input.TryGet(SwarmUIAPIBackends.GenerateAudioParam_Kling, out bool genAudio))
        {
            request["generate_audio"] = genAudio;
        }
        if (input.TryGet(SwarmUIAPIBackends.NegativePromptParam_Kling, out string negPrompt) && !string.IsNullOrEmpty(negPrompt))
        {
            request["negative_prompt"] = negPrompt;
        }
    }

    /// <summary>Kling V3 image-to-video: the first frame goes in start_image_url, and there is no aspect_ratio (it follows the image).</summary>
    private static void BuildKlingStartImageParams(T2IParamInput input, JObject request)
    {
        BuildKlingVideoParams(input, request);
        request.Remove("aspect_ratio");
        if (request.Remove("image_url", out JToken start)) request["start_image_url"] = start;
    }

    /// <summary>Veo 3.1 reference-to-video: requires image_urls. The schema has no negative_prompt or seed.</summary>
    private static void BuildVeoRefVideoParams(T2IParamInput input, JObject request, ModelDefinition model)
    {
        Put(input, request, "duration", SwarmUIAPIBackends.DurationParam_Veo);
        Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Veo);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_Veo);
        if (input.TryGet(SwarmUIAPIBackends.GenerateAudioParam_Veo, out bool genAudio)) request["generate_audio"] = genAudio;
        AddReferenceUrls(input, request, "image_urls", null, null);
        if (!request.ContainsKey("image_urls"))
        {
            throw new Exception($"{model.Title} requires at least one Reference Image URL.");
        }
    }

    /// <summary>Veo 3: duration (string: 4s,6s,8s), aspect_ratio (16:9,9:16), resolution (720p,1080p), generate_audio, negative_prompt, seed</summary>
    private static void BuildVeoVideoParams(T2IParamInput input, JObject request)
    {
        if (input.TryGet(SwarmUIAPIBackends.DurationParam_Veo, out string duration))
        {
            request["duration"] = duration;
        }
        if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_Veo, out string aspectRatio))
        {
            request["aspect_ratio"] = aspectRatio;
        }
        if (input.TryGet(SwarmUIAPIBackends.ResolutionParam_Veo, out string resolution))
        {
            request["resolution"] = resolution;
        }
        if (input.TryGet(SwarmUIAPIBackends.GenerateAudioParam_Veo, out bool genAudio))
        {
            request["generate_audio"] = genAudio;
        }
        if (input.TryGet(SwarmUIAPIBackends.NegativePromptParam_Veo, out string negPrompt) && !string.IsNullOrEmpty(negPrompt))
        {
            request["negative_prompt"] = negPrompt;
        }
        if (input.TryGet(SwarmUIAPIBackends.SeedParam_Fal, out long seed) && seed >= 0)
        {
            request["seed"] = seed;
        }
    }

    /// <summary>Luma Ray 2: duration (string: 5s,9s), aspect_ratio (many), resolution (540p,720p,1080p). NO: generate_audio, negative_prompt, seed</summary>
    private static void BuildLumaVideoParams(T2IParamInput input, JObject request)
    {
        if (input.TryGet(SwarmUIAPIBackends.DurationParam_Luma, out string duration))
        {
            request["duration"] = duration;
        }
        if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_Luma, out string aspectRatio))
        {
            request["aspect_ratio"] = aspectRatio;
        }
        if (input.TryGet(SwarmUIAPIBackends.ResolutionParam_Luma, out string resolution))
        {
            request["resolution"] = resolution;
        }
    }

    /// <summary>MiniMax Hailuo: duration (string: 6,10). NO: aspect_ratio, resolution, generate_audio, negative_prompt, seed</summary>
    private static void BuildMiniMaxVideoParams(T2IParamInput input, JObject request)
    {
        if (input.TryGet(SwarmUIAPIBackends.DurationParam_MiniMax, out string duration))
        {
            request["duration"] = duration;
        }
    }

    /// <summary>Hunyuan Video: aspect_ratio (16:9,9:16), resolution (480p,580p,720p), seed. NO: duration, generate_audio, negative_prompt</summary>
    private static void BuildHunyuanVideoParams(T2IParamInput input, JObject request)
    {
        if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_Hunyuan, out string aspectRatio))
        {
            request["aspect_ratio"] = aspectRatio;
        }
        if (input.TryGet(SwarmUIAPIBackends.ResolutionParam_Hunyuan, out string resolution))
        {
            request["resolution"] = resolution;
        }
        if (input.TryGet(SwarmUIAPIBackends.SeedParam_Fal, out long seed) && seed >= 0)
        {
            request["seed"] = seed;
        }
    }

    /// <summary>Fields common to Wan 2.5+: optional audio drive and prompt expansion.</summary>
    private static void AddWanShared(T2IParamInput input, JObject request)
    {
        Put(input, request, "audio_url", SwarmUIAPIBackends.AudioUrlParam_Wan);
        if (input.TryGet(SwarmUIAPIBackends.PromptExpansionParam_Wan, out bool expand)) request["enable_prompt_expansion"] = expand;
    }

    /// <summary>Wan 2.5 preview: aspect (16:9/9:16/1:1), resolution (480p-1080p), duration (5 or 10), audio_url, negative, seed.</summary>
    private static void BuildWan25VideoParams(T2IParamInput input, JObject request)
    {
        PutInt(input, request, "duration", SwarmUIAPIBackends.DurationParam_Wan25);
        Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Wan25);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_Wan25);
        AddWanShared(input, request);
        AddSeedAndNegative(input, request, negative: true);
    }

    /// <summary>Wan 2.6 i2v: resolution (720p/1080p), duration (5/10/15), audio_url, multi_shots, negative, seed. No aspect.</summary>
    private static void BuildWan26VideoParams(T2IParamInput input, JObject request)
    {
        PutInt(input, request, "duration", SwarmUIAPIBackends.DurationParam_Wan26);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_Wan2x);
        AddWanShared(input, request);
        if (input.TryGet(SwarmUIAPIBackends.MultiShotsParam_Wan, out bool multi)) request["multi_shots"] = multi;
        AddSeedAndNegative(input, request, negative: true);
    }

    /// <summary>Wan 2.7 t2v/i2v: duration (2-15), resolution (720p/1080p), audio_url, negative, seed.
    /// t2v takes an aspect ratio; i2v derives it from the input image and instead accepts a last frame.</summary>
    private static void BuildWan27VideoParams(T2IParamInput input, JObject request, bool aspect, bool endImage)
    {
        PutInt(input, request, "duration", SwarmUIAPIBackends.DurationParam_Wan27);
        if (aspect) Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Wan27);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_Wan2x);
        if (endImage) Put(input, request, "end_image_url", SwarmUIAPIBackends.EndImageUrlParam);
        AddWanShared(input, request);
        AddSeedAndNegative(input, request, negative: true);
    }

    /// <summary>Wan 2.7 reference-to-video: reference_image_urls / reference_video_urls arrays, aspect, resolution,
    /// duration (2-10), multi_shots, negative, seed. No audio drive.</summary>
    private static void BuildWan27RefVideoParams(T2IParamInput input, JObject request)
    {
        PutInt(input, request, "duration", SwarmUIAPIBackends.DurationParam_Wan27Ref);
        Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Wan27);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_Wan2x);
        AddReferenceUrls(input, request, "reference_image_urls", "reference_video_urls", null);
        if (input.TryGet(SwarmUIAPIBackends.MultiShotsParam_Wan, out bool multi)) request["multi_shots"] = multi;
        AddSeedAndNegative(input, request, negative: true);
    }

    /// <summary>Seedance 2.5: duration (auto or 4-30, as a string), aspect_ratio, resolution (480p/720p),
    /// generate_audio. Takes no seed input - seed is only returned in the response.</summary>
    private static void BuildSeedance25VideoParams(T2IParamInput input, JObject request, ModelDefinition model, bool endImage)
    {
        Put(input, request, "duration", SwarmUIAPIBackends.DurationParam_Seedance25);
        Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Seedance2);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_Seedance2);
        if (input.TryGet(SwarmUIAPIBackends.GenerateAudioParam_Seedance2, out bool audio)) request["generate_audio"] = audio;
        if (endImage) Put(input, request, "end_image_url", SwarmUIAPIBackends.EndImageUrlParam);
        if (model.ExtraFlags.Contains("fal_seedance_ref_params"))
        {
            AddReferenceUrls(input, request, "image_urls", "video_urls", "audio_urls");
        }
    }

    /// <summary>FLUX 3 on fal: duration (auto or 5-20), aspect_ratio, resolution (720p/1080p), generate_audio,
    /// safety_tolerance. Takes no seed and no negative prompt - sending either would be silently ignored.</summary>
    private static void BuildFlux3VideoParams(T2IParamInput input, JObject request)
    {
        Put(input, request, "duration", SwarmUIAPIBackends.DurationParam_Flux3);
        Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Flux3);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_Flux3);
        if (input.TryGet(SwarmUIAPIBackends.GenerateAudioParam_FalVideo, out bool audio)) request["generate_audio"] = audio;
        if (input.TryGet(SwarmUIAPIBackends.SafetyToleranceParam_Flux3, out int safety)) request["safety_tolerance"] = safety;
    }

    /// <summary>MiniMax H3: integer duration, resolution on its own 768P/2K/4K scale, prompt expansion.
    /// Takes no seed. Aspect ratio applies to t2v and ref2v only - i2v follows the input image.</summary>
    private static void BuildH3VideoParams(T2IParamInput input, JObject request, T2IRegisteredParam<string> aspect, bool endImage, bool refs)
    {
        PutInt(input, request, "duration", SwarmUIAPIBackends.DurationParam_H3);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_H3);
        if (aspect is not null) Put(input, request, "aspect_ratio", aspect);
        if (input.TryGet(SwarmUIAPIBackends.PromptExpansionParam_Wan, out bool expand)) request["enable_prompt_expansion"] = expand;
        if (endImage) Put(input, request, "end_image_url", SwarmUIAPIBackends.EndImageUrlParam);
        if (refs) AddReferenceUrls(input, request, "reference_image_urls", "reference_video_urls", "reference_audio_urls");
    }

    /// <summary>Wan 3.0 and Wan 3.0 Prime: duration (integer, omitted for smart duration), aspect_ratio (incl. adaptive),
    /// resolution, audio (the field is named audio, not generate_audio), enable_prompt_expansion, seed.
    /// Image-to-video takes start_image_url rather than image_url.</summary>
    private static void BuildWan3VideoParams(T2IParamInput input, JObject request, bool endImage)
    {
        if (input.TryGet(SwarmUIAPIBackends.DurationParam_Wan3, out string duration) && int.TryParse(duration, out int seconds)) request["duration"] = seconds;
        Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Wan3);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_Wan3);
        if (input.TryGet(SwarmUIAPIBackends.GenerateAudioParam_FalVideo, out bool audio)) request["audio"] = audio;
        if (input.TryGet(SwarmUIAPIBackends.PromptExpansionParam_Wan, out bool expand)) request["enable_prompt_expansion"] = expand;
        if (request.Remove("image_url", out JToken start)) request["start_image_url"] = start;
        if (endImage) Put(input, request, "end_image_url", SwarmUIAPIBackends.EndImageUrlParam);
        AddSeedAndNegative(input, request, negative: false);
    }

    /// <summary>Vidu Q4 image-to-video: integer duration 3-16, resolution up to 4K, seed. No aspect ratio or audio switch.</summary>
    private static void BuildVidu4VideoParams(T2IParamInput input, JObject request)
    {
        PutInt(input, request, "duration", SwarmUIAPIBackends.DurationParam_Vidu4);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_Vidu4);
        AddSeedAndNegative(input, request, negative: false);
    }

    /// <summary>PixVerse C1 and V6 Max: integer duration 1-15, resolution, generate_audio_switch, seed.
    /// Aspect ratio is text-to-video only. Only V6 Max takes a negative prompt.</summary>
    private static void BuildPixVerse6VideoParams(T2IParamInput input, JObject request, ModelDefinition model, bool aspect)
    {
        PutInt(input, request, "duration", SwarmUIAPIBackends.DurationParam_PixVerse6);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_PixVerse6);
        if (aspect) Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_PixVerse6);
        if (input.TryGet(SwarmUIAPIBackends.GenerateAudioParam_FalVideo, out bool audio)) request["generate_audio_switch"] = audio;
        AddSeedAndNegative(input, request, negative: model.ExtraFlags.Contains("fal_video_negative"));
    }

    /// <summary>LTX 2.5 Pro and Fast: duration is an integer enum or auto (omitted), resolution, fps, generate_audio.
    /// Aspect ratio is text-to-video only. No seed or negative prompt.</summary>
    private static void BuildLtx25VideoParams(T2IParamInput input, JObject request, bool fast, bool aspect, bool endImage)
    {
        PutInt(input, request, "duration", fast ? SwarmUIAPIBackends.DurationParam_Ltx25Fast : SwarmUIAPIBackends.DurationParam_Ltx25Pro);
        Put(input, request, "resolution", fast ? SwarmUIAPIBackends.ResolutionParam_Ltx25Fast : SwarmUIAPIBackends.ResolutionParam_Ltx25Pro);
        if (aspect) Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Ltx25);
        PutInt(input, request, "fps", SwarmUIAPIBackends.FpsParam_Ltx25);
        if (input.TryGet(SwarmUIAPIBackends.GenerateAudioParam_FalVideo, out bool audio)) request["generate_audio"] = audio;
        if (endImage) Put(input, request, "end_image_url", SwarmUIAPIBackends.EndImageUrlParam);
    }

    /// <summary>Luma Ray 3.2: duration "5s"/"10s", resolution, aspect_ratio (both modes), loop, hdr. No seed or audio.</summary>
    private static void BuildLuma32VideoParams(T2IParamInput input, JObject request, bool endImage)
    {
        Put(input, request, "duration", SwarmUIAPIBackends.DurationParam_Luma32);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_Luma32);
        Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Luma32);
        if (input.TryGet(SwarmUIAPIBackends.LoopParam_Luma32, out bool loop) && loop) request["loop"] = true;
        if (input.TryGet(SwarmUIAPIBackends.HdrParam_Luma32, out bool hdr) && hdr) request["hdr"] = true;
        if (endImage) Put(input, request, "end_image_url", SwarmUIAPIBackends.EndImageUrlParam);
    }

    /// <summary>Kandinsky 6 Pro: aspect_ratio (text-to-video only), generate_audio, enable_prompt_expansion, negative, seed.
    /// Steps and guidance keep their server defaults.</summary>
    private static void BuildKandinsky6VideoParams(T2IParamInput input, JObject request, bool aspect)
    {
        if (aspect) Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Kandinsky6);
        if (input.TryGet(SwarmUIAPIBackends.GenerateAudioParam_FalVideo, out bool audio)) request["generate_audio"] = audio;
        if (input.TryGet(SwarmUIAPIBackends.PromptExpansionParam_Wan, out bool expand)) request["enable_prompt_expansion"] = expand;
        AddSeedAndNegative(input, request, negative: true);
    }

    /// <summary>MiniMax H3 Max and Max Turbo: duration, resolution (480P/768P/1080P), aspect_ratio on text-to-video, seed, and a
    /// required prompt_expansion_mode (the Max schema has no enable_prompt_expansion).</summary>
    private static void BuildH3MaxVideoParams(T2IParamInput input, JObject request, bool aspect, bool endImage)
    {
        PutInt(input, request, "duration", SwarmUIAPIBackends.DurationParam_H3Max);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_H3Max);
        if (aspect) Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_H3);
        request["prompt_expansion_mode"] = input.TryGet(SwarmUIAPIBackends.PromptExpansionModeParam_H3Max, out string mode) && !string.IsNullOrEmpty(mode) ? mode : "balanced";
        if (endImage) Put(input, request, "end_image_url", SwarmUIAPIBackends.EndImageUrlParam);
        AddSeedAndNegative(input, request, negative: false);
    }

    /// <summary>Gemini Omni Flash v1.2: integer duration 3-15, resolution up to 4k, aspect_ratio (16:9 or 9:16). No seed, audio or negative.</summary>
    private static void BuildOmniVideoParams(T2IParamInput input, JObject request, bool endImage)
    {
        PutInt(input, request, "duration", SwarmUIAPIBackends.DurationParam_Omni);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_Omni);
        Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Omni);
        if (endImage) Put(input, request, "end_image_url", SwarmUIAPIBackends.EndImageUrlParam);
    }

    /// <summary>Wan 3.0 reference-to-video: reference image/video/audio URL arrays plus the Wan 3.0 controls. No start frame.</summary>
    private static void BuildWan3RefVideoParams(T2IParamInput input, JObject request)
    {
        AddReferenceUrls(input, request, "reference_image_urls", "reference_video_urls", "reference_audio_urls");
        BuildWan3VideoParams(input, request, endImage: false);
    }

    /// <summary>MiniMax H3 Max reference-to-video: reference arrays, adaptive-capable aspect, and the required prompt_expansion_mode.</summary>
    private static void BuildH3MaxRefVideoParams(T2IParamInput input, JObject request)
    {
        AddReferenceUrls(input, request, "reference_image_urls", "reference_video_urls", "reference_audio_urls");
        BuildH3MaxVideoParams(input, request, aspect: false, endImage: false);
        Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_H3Ref);
    }

    /// <summary>Kling 4.0 reference-to-video: image_urls and video_urls arrays, duration, aspect_ratio.</summary>
    private static void BuildKling4RefVideoParams(T2IParamInput input, JObject request)
    {
        PutInt(input, request, "duration", SwarmUIAPIBackends.DurationParam_Kling);
        Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Kling);
        AddReferenceUrls(input, request, "image_urls", "video_urls", null);
    }

    /// <summary>Vidu Q4 reference-to-video: reference image and audio arrays, aspect_ratio, duration, resolution, audio switch, seed.</summary>
    private static void BuildVidu4RefVideoParams(T2IParamInput input, JObject request)
    {
        AddReferenceUrls(input, request, "reference_image_urls", null, "reference_audio_urls");
        BuildVidu4VideoParams(input, request);
        Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Vidu4);
        if (input.TryGet(SwarmUIAPIBackends.GenerateAudioParam_FalVideo, out bool audio)) request["audio"] = audio;
    }

    /// <summary>Gemini Omni reference-to-video: image_urls and reference_video_urls arrays.</summary>
    private static void BuildOmniRefVideoParams(T2IParamInput input, JObject request)
    {
        AddReferenceUrls(input, request, "image_urls", "reference_video_urls", null);
        BuildOmniVideoParams(input, request, endImage: false);
    }

    /// <summary>FLUX.2 [flash] and [turbo] text-to-image: image_size, batch (up to 4), seed, format, safety, prompt expansion.
    /// No safety_tolerance, steps or negative prompt.</summary>
    private static void BuildFlux2FastImageParams(T2IParamInput input, JObject request)
    {
        request["image_size"] = input.TryGet(SwarmUIAPIBackends.ImageSizeParam_Fal, out string size) ? size : "landscape_4_3";
        request["num_images"] = Math.Min(GetNumImages(input), 4);
        if (input.TryGet(SwarmUIAPIBackends.SeedParam_Fal, out long seed) && seed >= 0) request["seed"] = seed;
        if (input.TryGet(SwarmUIAPIBackends.OutputFormatParam_Fal, out string format)) request["output_format"] = format;
        if (input.TryGet(SwarmUIAPIBackends.SafetyCheckerParam_Fal, out bool safe)) request["enable_safety_checker"] = safe;
        if (input.TryGet(SwarmUIAPIBackends.PromptExpansionParam_Wan, out bool expand)) request["enable_prompt_expansion"] = expand;
    }

    /// <summary>Image size for the auto-capable edit size param: 'auto' means leave it out so the endpoint keeps its own default.</summary>
    private static void PutSizeUnlessAuto(T2IParamInput input, JObject request)
    {
        if (input.TryGet(SwarmUIAPIBackends.ImageSizeParam_Flux2Edit, out string size) && !string.IsNullOrEmpty(size) && size != "auto")
        {
            request["image_size"] = size;
        }
    }

    /// <summary>Krea v3 and its edit endpoint: image_size (auto allowed), seed, reasoning_level, negative prompt, format, safety.
    /// The edit endpoint takes image_urls only.</summary>
    private static void BuildKrea3ImageParams(T2IParamInput input, JObject request)
    {
        request["image_size"] = input.TryGet(SwarmUIAPIBackends.ImageSizeParam_Flux2Edit, out string size) && !string.IsNullOrEmpty(size) ? size : "auto";
        if (input.TryGet(SwarmUIAPIBackends.SeedParam_Fal, out long seed) && seed >= 0) request["seed"] = seed;
        Put(input, request, "reasoning_level", SwarmUIAPIBackends.ReasoningLevelParam_Krea3);
        if (input.TryGet(SwarmUIAPIBackends.OutputFormatParam_Fal, out string format)) request["output_format"] = format;
        if (input.TryGet(SwarmUIAPIBackends.SafetyCheckerParam_Fal, out bool safe)) request["enable_safety_checker"] = safe;
        if (input.TryGet(SwarmUIAPIBackends.NegativePromptParam_FalImage, out string neg) && !string.IsNullOrEmpty(neg)) request["negative_prompt"] = neg;
        request.Remove("image_url");
    }

    /// <summary>Microsoft MAI Image 2.7: image_size (min side 768), 1K/2K preset resolution, output format, background.
    /// 'square' is 512px, which is below the minimum, so it becomes square_hd. Transparent needs PNG.</summary>
    private static void BuildMaiImageParams(T2IParamInput input, JObject request, bool edit)
    {
        if (edit)
        {
            PutSizeUnlessAuto(input, request);
        }
        else
        {
            request["image_size"] = input.TryGet(SwarmUIAPIBackends.ImageSizeParam_Fal, out string size) ? size : "square_hd";
        }
        if (request["image_size"]?.ToString() == "square") request["image_size"] = "square_hd";
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_Mai);
        Put(input, request, "background", SwarmUIAPIBackends.BackgroundParam_Mai);
        if (input.TryGet(SwarmUIAPIBackends.OutputFormatParam_Fal, out string format)) request["output_format"] = format;
        if (request.Value<string>("background") == "transparent") request["output_format"] = "png";
        request.Remove("image_url");
    }

    /// <summary>Meta Muse Image: aspect_ratio as "w:h" (omitted for auto), batch up to 10, output format. No seed or size.</summary>
    private static void BuildMuseImageParams(T2IParamInput input, JObject request)
    {
        if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_FalImage, out string aspect) && aspect != "auto") request["aspect_ratio"] = aspect;
        request["num_images"] = Math.Min(GetNumImages(input), 10);
        if (input.TryGet(SwarmUIAPIBackends.OutputFormatParam_FalAspect, out string format)) request["output_format"] = format;
        request.Remove("image_url");
    }

    /// <summary>Luma Uni-1: aspect_ratio and web search on text-to-image, style, png/jpeg output, safety. Extra images go in
    /// reference_image_urls; the edit endpoint additionally requires the source image as image_url.</summary>
    private static void BuildUni1ImageParams(T2IParamInput input, JObject request, bool edit)
    {
        if (!edit)
        {
            Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Uni1);
            if (input.TryGet(SwarmUIAPIBackends.WebSearchParam_Uni1, out bool search) && search) request["enable_web_search"] = true;
        }
        Put(input, request, "style", SwarmUIAPIBackends.StyleParam_Uni1);
        if (input.TryGet(SwarmUIAPIBackends.OutputFormatParam_Fal, out string format)) request["output_format"] = format;
        if (input.TryGet(SwarmUIAPIBackends.SafetyCheckerParam_Fal, out bool safe)) request["enable_safety_checker"] = safe;
        request.Remove("image_urls");
        if (!edit)
        {
            AddReferenceUrls(input, request, "reference_image_urls", null, null);
        }
        else
        {
            JArray extra = UrlList(input, SwarmUIAPIBackends.RefImageUrlsParam);
            if (extra is not null) request["reference_image_urls"] = extra;
        }
    }

    /// <summary>MiniMax H3 Image: image_size (auto allowed on edit), batch up to 10, output format, prompt expansion on text-to-image.</summary>
    private static void BuildH3ImageParams(T2IParamInput input, JObject request, bool edit)
    {
        if (edit)
        {
            request["image_size"] = input.TryGet(SwarmUIAPIBackends.ImageSizeParam_Flux2Edit, out string size) && !string.IsNullOrEmpty(size) ? size : "auto";
            request.Remove("image_url");
        }
        else
        {
            request["image_size"] = input.TryGet(SwarmUIAPIBackends.ImageSizeParam_Fal, out string size) ? size : "square_hd";
            if (input.TryGet(SwarmUIAPIBackends.PromptExpansionParam_Wan, out bool expand)) request["enable_prompt_expansion"] = expand;
        }
        request["num_images"] = Math.Min(GetNumImages(input), 10);
        if (input.TryGet(SwarmUIAPIBackends.OutputFormatParam_Fal, out string format)) request["output_format"] = format;
    }

    /// <summary>Bria FIBO 2: aspect_ratio (auto omitted) and seed. Generation adds a 1K/2K resolution; editing takes an
    /// instruction in place of the prompt, image_urls, and an optional mask_url. No format, steps or guidance.</summary>
    private static void BuildFibo2ImageParams(T2IParamInput input, JObject request, bool edit)
    {
        if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_FalImage, out string aspect) && aspect != "auto") request["aspect_ratio"] = aspect;
        if (input.TryGet(SwarmUIAPIBackends.SeedParam_Fal, out long seed) && seed >= 0) request["seed"] = seed;
        if (edit)
        {
            if (request.Remove("prompt", out JToken prompt)) request["instruction"] = prompt;
            if (MaskDataUrl(input) is string mask) request["mask_url"] = mask;
            request.Remove("image_url");
        }
        else
        {
            Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_Fibo2);
        }
    }

    /// <summary>Kling V3 Turbo Pro: prompt, image_url and duration only. No aspect, resolution, audio, negative or seed.</summary>
    private static void BuildKlingTurboVideoParams(T2IParamInput input, JObject request)
    {
        Put(input, request, "duration", SwarmUIAPIBackends.DurationParam_KlingTurbo);
    }

    /// <summary>Grok Imagine Video Edit: edits an existing video, so video_url is required and there is no image input.</summary>
    private static void BuildGrokVideoEditParams(T2IParamInput input, JObject request, ModelDefinition model)
    {
        if (!input.TryGet(SwarmUIAPIBackends.VideoUrlParam_FalUtility, out string videoUrl) || string.IsNullOrEmpty(videoUrl))
        {
            throw new Exception($"{model.Title} requires an Input Video URL.");
        }
        request["video_url"] = videoUrl;
    }

    /// <summary>Grok Imagine Video: duration, aspect_ratio, generate_audio, negative_prompt, seed</summary>
    private static void BuildGrokVideoParams(T2IParamInput input, JObject request)
    {
        if (input.TryGet(SwarmUIAPIBackends.DurationParam_FalVideo, out string duration))
        {
            if (int.TryParse(duration, out int durationInt))
            {
                request["duration"] = durationInt;
            }
        }
        if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_FalVideo, out string aspectRatio))
        {
            request["aspect_ratio"] = aspectRatio;
        }
        if (input.TryGet(SwarmUIAPIBackends.GenerateAudioParam_FalVideo, out bool genAudio))
        {
            request["generate_audio"] = genAudio;
        }
        if (input.TryGet(SwarmUIAPIBackends.NegativePromptParam_FalVideo, out string negPrompt) && !string.IsNullOrEmpty(negPrompt))
        {
            request["negative_prompt"] = negPrompt;
        }
        if (input.TryGet(SwarmUIAPIBackends.SeedParam_Fal, out long seed) && seed >= 0)
        {
            request["seed"] = seed;
        }
    }

    /// <summary>Seedance 2.0: duration (auto/4-15), aspect_ratio (many incl auto), resolution (480p/720p), generate_audio, seed</summary>
    private static void BuildSeedance2VideoParams(T2IParamInput input, JObject request)
    {
        if (input.TryGet(SwarmUIAPIBackends.DurationParam_Seedance2, out string duration))
        {
            request["duration"] = duration;
        }
        if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_Seedance2, out string aspectRatio))
        {
            request["aspect_ratio"] = aspectRatio;
        }
        if (input.TryGet(SwarmUIAPIBackends.ResolutionParam_Seedance2, out string resolution))
        {
            request["resolution"] = resolution;
        }
        if (input.TryGet(SwarmUIAPIBackends.GenerateAudioParam_Seedance2, out bool genAudio))
        {
            request["generate_audio"] = genAudio;
        }
        if (input.TryGet(SwarmUIAPIBackends.SeedParam_Fal, out long seed) && seed >= 0)
        {
            request["seed"] = seed;
        }
    }

    /// <summary>Seedance 1.0: duration (2-12), aspect_ratio (no auto), resolution (480p/720p/1080p), camera_fixed, seed</summary>
    private static void BuildSeedance1VideoParams(T2IParamInput input, JObject request)
    {
        if (input.TryGet(SwarmUIAPIBackends.DurationParam_Seedance1, out string duration))
        {
            request["duration"] = duration;
        }
        if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_Seedance1, out string aspectRatio))
        {
            request["aspect_ratio"] = aspectRatio;
        }
        if (input.TryGet(SwarmUIAPIBackends.ResolutionParam_Seedance1, out string resolution))
        {
            request["resolution"] = resolution;
        }
        if (input.TryGet(SwarmUIAPIBackends.CameraFixedParam_Seedance1, out bool cameraFixed))
        {
            request["camera_fixed"] = cameraFixed;
        }
        if (input.TryGet(SwarmUIAPIBackends.SeedParam_Fal, out long seed) && seed >= 0)
        {
            request["seed"] = seed;
        }
    }

    /// <summary>Attaches reference media. Endpoints disagree on the field names (Seedance uses image_urls,
    /// Wan and H3 use reference_image_urls), so the caller supplies them. Any Init Image already placed in
    /// image_url is folded in as the first reference.</summary>
    private static void AddReferenceUrls(T2IParamInput input, JObject request, string imageField, string videoField, string audioField)
    {
        JArray images = UrlList(input, SwarmUIAPIBackends.RefImageUrlsParam) ?? [];
        if (request.Remove("image_url", out JToken initImage))
        {
            images.AddFirst(initImage);
        }
        if (images.Count > 0)
        {
            request[imageField] = images;
        }
        if (videoField is not null && UrlList(input, SwarmUIAPIBackends.RefVideoUrlsParam) is JArray videos)
        {
            request[videoField] = videos;
        }
        if (audioField is not null && UrlList(input, SwarmUIAPIBackends.RefAudioUrlsParam) is JArray audio)
        {
            request[audioField] = audio;
        }
    }

    /// <summary>Image utilities (upscalers, background removal, face restoration). Input image comes from AttachInputMedia.</summary>
    private static void BuildUtilityImageParams(T2IParamInput input, JObject request)
    {
        if (input.TryGet(SwarmUIAPIBackends.UpscaleFactorParam_FalUtility, out double scale))
        {
            request["upscale_factor"] = scale;
        }
    }

    /// <summary>Video utilities (video upscale, video background removal). These take video_url, not image_url.</summary>
    private static void BuildUtilityVideoParams(T2IParamInput input, JObject request)
    {
        if (input.TryGet(SwarmUIAPIBackends.VideoUrlParam_FalUtility, out string videoUrl) && !string.IsNullOrEmpty(videoUrl))
        {
            request["video_url"] = videoUrl;
        }
        if (input.TryGet(SwarmUIAPIBackends.UpscaleFactorParam_FalUtility, out double scale))
        {
            request["upscale_factor"] = scale;
        }
    }

    /// <summary>Adds the fields shared by every video family: an optional negative prompt and the seed.</summary>
    private static void AddSeedAndNegative(T2IParamInput input, JObject request, bool negative)
    {
        if (negative && input.TryGet(SwarmUIAPIBackends.NegativePromptParam_FalVideo, out string neg) && !string.IsNullOrEmpty(neg)) request["negative_prompt"] = neg;
        if (input.TryGet(SwarmUIAPIBackends.SeedParam_Fal, out long seed) && seed >= 0) request["seed"] = seed;
    }

    private static void Put(T2IParamInput input, JObject request, string field, T2IRegisteredParam<string> param)
    {
        if (input.TryGet(param, out string val) && !string.IsNullOrEmpty(val)) request[field] = val;
    }

    private static int Seconds(T2IParamInput input, T2IRegisteredParam<string> param)
    {
        return input.TryGet(param, out string val) && int.TryParse(val, out int seconds) ? seconds : 0;
    }

    /// <summary>Writes a numeric field. Several fal endpoints declare integer enums and reject the quoted form.</summary>
    private static void PutInt(T2IParamInput input, JObject request, string field, T2IRegisteredParam<string> param)
    {
        int value = Seconds(input, param);
        if (value > 0)
        {
            request[field] = value;
        }
    }

    /// <summary>Wan 2.2 A14B: aspect (16:9,9:16,1:1), resolution (480p/580p/720p), negative, seed.
    /// Length is num_frames at 16fps, not duration. Rejects duration and generate_audio.</summary>
    private static void BuildWan22VideoParams(T2IParamInput input, JObject request)
    {
        int seconds = Seconds(input, SwarmUIAPIBackends.DurationParam_Wan22);
        if (seconds > 0) request["num_frames"] = Math.Clamp(seconds * 16 + 1, 17, 161);
        Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Wan22);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_Wan22);
        AddSeedAndNegative(input, request, negative: true);
    }

    /// <summary>PixVerse v5: duration (5 or 8), aspect, resolution (360p-1080p), negative, seed. No audio.</summary>
    private static void BuildPixVerseVideoParams(T2IParamInput input, JObject request)
    {
        int seconds = Seconds(input, SwarmUIAPIBackends.DurationParam_PixVerse);
        if (seconds > 0) request["duration"] = seconds;
        Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_PixVerse);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_PixVerse);
        AddSeedAndNegative(input, request, negative: true);
    }

    /// <summary>LTX-2 19B: video_size + num_frames at 25fps, generate_audio, negative, seed.
    /// Rejects duration, aspect_ratio and resolution.</summary>
    private static void BuildLtx2VideoParams(T2IParamInput input, JObject request)
    {
        int seconds = Seconds(input, SwarmUIAPIBackends.DurationParam_Ltx2);
        if (seconds > 0) request["num_frames"] = seconds * 25 + 1;
        if (input.TryGet(SwarmUIAPIBackends.GenerateAudioParam_FalVideo, out bool audio)) request["generate_audio"] = audio;
        AddSeedAndNegative(input, request, negative: true);
    }

    /// <summary>LTX-13B distilled: resolution (480p/720p), aspect (incl auto), negative, seed, num_frames at 24fps.</summary>
    private static void BuildLtx13bVideoParams(T2IParamInput input, JObject request)
    {
        int seconds = Seconds(input, SwarmUIAPIBackends.DurationParam_Ltx13b);
        if (seconds > 0) request["num_frames"] = seconds * 24 + 1;
        Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Ltx13b);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_Ltx13b);
        AddSeedAndNegative(input, request, negative: true);
    }

    /// <summary>Vidu Q3: duration (int), aspect, resolution, seed. Audio field is 'audio', not 'generate_audio'. No negative.</summary>
    private static void BuildViduVideoParams(T2IParamInput input, JObject request)
    {
        int seconds = Seconds(input, SwarmUIAPIBackends.DurationParam_Vidu);
        if (seconds > 0) request["duration"] = seconds;
        if (input.TryGet(SwarmUIAPIBackends.GenerateAudioParam_FalVideo, out bool audio)) request["audio"] = audio;
        Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Vidu);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_Vidu);
        AddSeedAndNegative(input, request, negative: false);
    }

    /// <summary>Pika v2.2: duration (5 or 10), aspect (7 ratios), resolution (720p/1080p), negative, seed. No audio.</summary>
    private static void BuildPikaVideoParams(T2IParamInput input, JObject request)
    {
        Put(input, request, "duration", SwarmUIAPIBackends.DurationParam_Pika);
        Put(input, request, "aspect_ratio", SwarmUIAPIBackends.AspectRatioParam_Pika);
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_Pika);
        AddSeedAndNegative(input, request, negative: true);
    }

    /// <summary>Kandinsky 5 Pro: resolution (512P/1024P), duration as a "5s" string, seed. No aspect, negative or audio.</summary>
    private static void BuildKandinskyVideoParams(T2IParamInput input, JObject request)
    {
        int seconds = Seconds(input, SwarmUIAPIBackends.DurationParam_Kandinsky);
        if (seconds > 0) request["duration"] = $"{seconds}s";
        Put(input, request, "resolution", SwarmUIAPIBackends.ResolutionParam_Kandinsky);
        AddSeedAndNegative(input, request, negative: false);
    }

    /// <summary>CogVideoX-5B: video_size, negative, seed. Rejects duration, aspect_ratio, resolution and audio.</summary>
    private static void BuildCogVideoXParams(T2IParamInput input, JObject request)
    {
        AddSeedAndNegative(input, request, negative: true);
    }

    /// <summary>Grok Imagine Video: duration, aspect_ratio, generate_audio, negative_prompt, seed</summary>
    private static void BuildGenericVideoParams(T2IParamInput input, JObject request)
    {
        if (input.TryGet(SwarmUIAPIBackends.DurationParam_FalVideo, out string duration))
        {
            // Try to parse as int first, otherwise send as string
            if (int.TryParse(duration, out int durationInt))
            {
                request["duration"] = durationInt;
            }
            else
            {
                request["duration"] = duration;
            }
        }
        if (input.TryGet(SwarmUIAPIBackends.AspectRatioParam_FalVideo, out string aspectRatio))
        {
            request["aspect_ratio"] = aspectRatio;
        }
        if (input.TryGet(SwarmUIAPIBackends.ResolutionParam_FalVideo, out string resolution))
        {
            request["resolution"] = resolution;
        }
        if (input.TryGet(SwarmUIAPIBackends.GenerateAudioParam_FalVideo, out bool genAudio))
        {
            request["generate_audio"] = genAudio;
        }
        if (input.TryGet(SwarmUIAPIBackends.NegativePromptParam_FalVideo, out string negPrompt) && !string.IsNullOrEmpty(negPrompt))
        {
            request["negative_prompt"] = negPrompt;
        }
        if (input.TryGet(SwarmUIAPIBackends.SeedParam_Fal, out long seed) && seed >= 0)
        {
            request["seed"] = seed;
        }
    }

    public override string GetEndpointUrl(ModelDefinition model, ProviderDefinition provider, T2IParamInput input)
    {
        string path = !string.IsNullOrEmpty(model.EndpointOverride) ? model.EndpointOverride : model.Id;
        return $"{provider.BaseUrl}/{path}";
    }

    public override async Task<byte[][]> ProcessResponse(JObject response, ProviderDefinition provider, string apiKey = null)
    {
        // Most image models return an array, one entry per image requested.
        if (response["images"] is JArray images && images.Count > 0)
        {
            return await CollectImages(images, "base64", "url", "Fal.ai");
        }
        // Some models return a single object instead.
        foreach (string key in (string[])["image", "video"])
        {
            string url = response[key]?["url"]?.ToString();
            if (!string.IsNullOrEmpty(url))
            {
                return [url.StartsWith("data:") ? DecodeBase64Image(url) : await DownloadImageFromUrl(url)];
            }
        }
        if (response["output"] is JArray outputArr && outputArr.Count > 0)
        {
            return await CollectImages(outputArr, null, "url", "Fal.ai");
        }
        throw new Exception($"Fal.ai response missing image/video data. Response keys: {string.Join(", ", response.Properties().Select(p => p.Name))}");
    }
}

#endregion
