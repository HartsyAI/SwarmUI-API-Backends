using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Hartsy.Extensions.APIBackends.Models;

/// <summary>Maps declared model families to the UI feature flags that expose their params.
/// This is the single source of truth: the C# request builders and the browser both read from here,
/// so the UI can no longer offer a param the request builder ignores (or vice versa).</summary>
public static class ModelCapabilities
{
    private static readonly Dictionary<string, string[]> FamilyFlags = new()
    {
        ["image.standard"] = ["fal_img_size", "fal_img_common", "fal_t2i_params"],
        // FLUX.2 generation and edits differ only in the size selector and source image.
        ["image.flux2"] = ["fal_img_common", "fal_flux2_params"],
        ["image.flux2_flex"] = ["fal_img_common", "fal_flux2_params", "fal_t2i_params"],
        ["image.flux2_dev"] = ["fal_img_common", "fal_t2i_params", "fal_prompt_expansion"],
        ["image.flux2_klein"] = ["fal_img_common", "fal_img_steps"],
        ["image.flux2_fast"] = ["fal_img_common", "fal_img_guidance", "fal_prompt_expansion"],
        // Qwen 3 has no steps or guidance; Z-Image has steps but no guidance.
        ["image.qwen3"] = ["fal_img_size", "fal_img_common", "fal_prompt_expansion"],
        ["image.zimage"] = ["fal_img_size", "fal_img_common", "fal_img_steps", "fal_prompt_expansion"],
        ["image.nanobanana2"] = ["fal_nb2_params"],
        ["image.aspect"] = ["fal_aspect_image"],
        ["image.aspect_res"] = ["fal_aspect_image", "fal_resolution_image"],
        // Edit endpoints with a mask: Ideogram V3 Edit requires it; Bria FIBO Edit takes it optionally.
        ["image.mask_edit"] = ["fal_img_safety", "fal_prompt_expansion"],
        ["image.bria_edit"] = ["fal_t2i_params"],
        ["image.recraft4"] = ["fal_img_size"],
        ["image.nanobanana21"] = ["fal_nb2_params"],
        ["image.flux3"] = ["fal_aspect_image", "fal_resolution_image"],
        ["image.recraft"] = ["fal_img_size", "fal_recraft_params"],
        ["image.bria"] = ["fal_aspect_image", "fal_no_format", "fal_img_steps"],
        // FLUX (BFL) image models: size, seed and init image come from core params; BFL's own controls
        // (prompt enhancement, guidance, raw mode) come from each model's ExtraFlags.
        ["image.bfl"] = [],
        // FLUX (BFL) models that take steps (Dev, Flex). fal_img_steps is the shared "model takes steps" gate.
        ["image.bfl_steps"] = ["fal_img_steps"],
        ["utility.image"] = [],
        ["utility.video"] = ["fal_utility_video_params"],
        ["video.kling45"] = ["fal_kling45"],
        ["video.kling45_draft"] = ["fal_kling45_draft"],
        ["video.seedance26"] = ["fal_seed26", "fal_video_audio"],
        ["video.pixverse7"] = ["fal_pix7", "fal_video_audio"],
        ["video.muse2"] = ["fal_muse2"],
        ["image.muse2"] = ["fal_muse2_image", "fal_img_format"],
        ["video.kling"] = ["fal_kling_video_params", "fal_kling_audio", "fal_kling_negative"],
        ["video.kling_start_image"] = ["fal_kling_video_params", "fal_kling_audio", "fal_kling_negative"],
        ["video.kling4"] = ["fal_kling_video_params"],
        ["video.kling4_i2v"] = ["fal_kling_video_params"],
        ["video.veo"] = ["fal_veo_video_params"],
        ["video.veo_ref"] = ["fal_veo_video_params", "fal_ref_images"],
        ["video.minimax"] = ["fal_minimax_video_params"],
        ["video.seedance2"] = ["fal_seedance2_video_params", "fal_seedance2_duration"],
        // Per-family video enums, verified against fal's published schemas 2026-08-12.
        ["video.wan22"] = ["fal_wan22_params", "fal_video_negative"],
        ["video.pixverse"] = ["fal_pixverse_params", "fal_video_negative"],
        ["video.ltx2"] = ["fal_ltx2_params", "fal_video_audio", "fal_video_negative"],
        ["video.ltx13b"] = ["fal_ltx13b_params", "fal_video_negative"],
        ["video.vidu"] = ["fal_vidu_params", "fal_video_audio"],
        ["video.wan25"] = ["fal_wan25_params", "fal_wan_audio", "fal_wan_expansion", "fal_video_negative"],
        ["video.wan26"] = ["fal_wan26_params", "fal_wan2x_resolution", "fal_wan_audio", "fal_wan_expansion", "fal_wan_multishot", "fal_video_negative"],
        ["video.wan27"] = ["fal_wan27_params", "fal_wan27_aspect", "fal_wan2x_resolution", "fal_wan_audio", "fal_wan_expansion", "fal_video_negative"],
        // Image-to-video takes its aspect ratio from the input image, so no aspect param.
        ["video.wan27_i2v"] = ["fal_wan27_params", "fal_wan2x_resolution", "fal_wan_audio", "fal_wan_expansion", "fal_end_image_url", "fal_video_negative"],
        ["video.wan27_ref"] = ["fal_wan27ref_params", "fal_wan27_aspect", "fal_wan2x_resolution", "fal_wan_multishot", "fal_video_negative"],
        // Kling V3 Turbo takes prompt, image and duration only.
        ["video.kling_turbo"] = ["fal_kling_turbo_params"],
        // Seedance 2.5 runs to 30s and accepts a seed on reference requests; 2.0 (incl. Mini) stays capped at 15s.
        ["video.seedance25"] = ["fal_seedance25_params", "fal_seedance2_video_params"],
        ["video.seedance25_i2v"] = ["fal_seedance25_params", "fal_seedance2_video_params", "fal_end_image_url"],
        // FLUX 3: no seed input, safety_tolerance instead of a negative prompt. i2v shares the same params.
        ["video.flux3"] = ["fal_flux3_params", "fal_video_audio"],
        // Same model on BFL's own API: duration/aspect/safety match fal, but resolution is hd/fhd.
        ["video.bfl_flux3"] = ["bfl_flux3_params", "fal_flux3_params", "fal_video_audio"],
        // MiniMax H3: 768P/2K/4K. i2v derives aspect from the image and adds a last frame.
        ["video.h3"] = ["fal_h3_params", "fal_h3_aspect", "fal_prompt_expansion"],
        ["video.h3_i2v"] = ["fal_h3_params", "fal_prompt_expansion", "fal_end_image_url"],
        ["video.h3_ref"] = ["fal_h3_params", "fal_h3_ref_aspect", "fal_prompt_expansion", "fal_ref_images", "fal_ref_videos", "fal_ref_audio"],
        ["video.grok"] = ["fal_video_params", "fal_img_safety"],
        ["video.wan3"] = ["fal_wan3_params", "fal_video_audio", "fal_prompt_expansion"],
        ["video.wan3_i2v"] = ["fal_wan3_params", "fal_video_audio", "fal_prompt_expansion", "fal_end_image_url"],
        ["video.vidu4"] = ["fal_vidu4_params"],
        ["video.pixverse6"] = ["fal_pixverse6_params", "fal_pixverse6_aspect", "fal_video_audio"],
        ["video.pixverse6_i2v"] = ["fal_pixverse6_params", "fal_video_audio"],
        ["video.ltx25_pro"] = ["fal_ltx25pro_params", "fal_ltx25_aspect", "fal_ltx25_fps", "fal_video_audio"],
        ["video.ltx25_pro_i2v"] = ["fal_ltx25pro_params", "fal_ltx25_fps", "fal_video_audio", "fal_end_image_url"],
        ["video.ltx25_fast"] = ["fal_ltx25fast_params", "fal_ltx25_aspect", "fal_ltx25_fps", "fal_video_audio"],
        ["video.ltx25_fast_i2v"] = ["fal_ltx25fast_params", "fal_ltx25_fps", "fal_video_audio", "fal_end_image_url"],
        ["video.luma32"] = ["fal_luma32_params", "fal_luma32_extras"],
        ["video.luma32_i2v"] = ["fal_luma32_params", "fal_luma32_extras", "fal_end_image_url"],
        ["video.kandinsky6"] = ["fal_kand6_aspect", "fal_video_audio", "fal_video_negative", "fal_prompt_expansion"],
        ["video.kandinsky6_i2v"] = ["fal_video_audio", "fal_video_negative", "fal_prompt_expansion"],
        ["video.h3max"] = ["fal_h3max_params", "fal_h3_aspect"],
        ["video.h3max_i2v"] = ["fal_h3max_params", "fal_end_image_url"],
        ["video.omni"] = ["fal_omni_params"],
        ["video.omni_i2v"] = ["fal_omni_params", "fal_end_image_url"],
        // Reference-to-video: references come from the shared reference URL params, plus the init image as the first reference.
        ["video.wan3_ref"] = ["fal_wan3_params", "fal_video_audio", "fal_prompt_expansion", "fal_ref_images", "fal_ref_videos", "fal_ref_audio"],
        ["video.h3max_ref"] = ["fal_h3max_params", "fal_h3_ref_aspect", "fal_ref_images", "fal_ref_videos", "fal_ref_audio"],
        ["video.kling4_ref"] = ["fal_kling_video_params", "fal_ref_images", "fal_ref_videos"],
        ["video.vidu4_ref"] = ["fal_vidu4_params", "fal_vidu4_aspect", "fal_video_audio", "fal_ref_images", "fal_ref_audio"],
        ["video.omni_ref"] = ["fal_omni_params", "fal_ref_images", "fal_ref_videos"],
        ["image.krea3"] = ["fal_flux2_edit_params", "fal_img_format", "fal_img_safety", "fal_krea3_params"],
        ["image.mai"] = ["fal_img_size", "fal_img_format", "fal_mai_params"],
        ["image.mai_edit"] = ["fal_flux2_edit_params", "fal_img_format", "fal_mai_params"],
        ["image.muse"] = ["fal_aspect_image"],
        ["image.uni1"] = ["fal_uni1_params", "fal_uni1_t2i", "fal_img_format", "fal_img_safety", "fal_ref_images"],
        ["image.uni1_edit"] = ["fal_uni1_params", "fal_img_format", "fal_img_safety", "fal_ref_images"],
        ["image.h3img"] = ["fal_img_size", "fal_img_format", "fal_prompt_expansion"],
        ["image.h3img_edit"] = ["fal_flux2_edit_params", "fal_img_format"],
        ["image.fibo2"] = ["fal_aspect_image", "fal_no_format", "fal_fibo2_resolution"],
        ["image.fibo2_edit"] = ["fal_aspect_image", "fal_no_format"],
        ["video.grok_edit"] = ["fal_utility_video_params"],

        // Non-Fal providers keep their own per-model flags on the ModelDefinition.
        // OpenAI: size/quality/background/format controls apply to every GPT Image model; the per-model
        // gpt-image-2_params flag comes from the model's own feature flag.
        ["image.openai"] = ["gpt_image_params", "openai_image_size"],
        // Google, Ideogram and Grok carry their params on each model's own feature flag.
        ["image.google"] = ["google_aspect"],
        ["image.ideogram"] = [],
        ["image.grok"] = [],
        ["video.grok_native"] = [],
        ["video.google_omni"] = []
    };

    /// <summary>Families whose request builders send a per-call image count. Everything else produces exactly
    /// one result per call, so offering Batch Size for them would be a knob that does nothing.</summary>
    private static readonly HashSet<string> BatchCapableFamilies =
    [
        "image.standard", "image.mask_edit", "image.aspect", "image.aspect_res",
        "image.qwen3", "image.zimage", "image.nanobanana2", "image.nanobanana21", "image.openai", "image.grok", "image.flux2_dev",
        "image.flux2_fast", "image.flux2_klein", "image.muse", "image.muse2", "image.h3img", "image.h3img_edit"
    ];

    public static bool SupportsBatch(ModelDefinition model) => BatchCapableFamilies.Contains(model.Family)
        && model.EndpointOverride is not ("fal-ai/ideogram/v2/turbo" or "fal-ai/ideogram/v2a" or "fal-ai/ideogram/v2a/turbo");

    public static string UpscaleField(ModelDefinition model) => model.EndpointOverride switch
    {
        "fal-ai/esrgan" or "fal-ai/creative-upscaler" => "scale",
        "fal-ai/clarity-upscaler" or "fal-ai/codeformer" or "fal-ai/topaz/upscale/image" or "fal-ai/topaz/upscale/video" => "upscale_factor",
        _ => null
    };

    /// <summary>Only expose Seed when the endpoint accepts it as an input. Some return a seed only.</summary>
    public static bool SupportsSeed(ModelDefinition model) => model.Family switch
    {
        "image.standard" => !model.EndpointOverride.StartsWith("bytedance/seedream/v5"),
        "image.aspect" or "image.aspect_res" => model.EndpointOverride is "fal-ai/flux-pro/v1.1-ultra"
            or "fal-ai/nano-banana-pro" or "fal-ai/nano-banana-pro/edit",
        "image.bfl" => model.Id is not ("flux-3-image" or "flux-3.1-image"),
        "video.seedance25" or "video.seedance26" => model.EndpointOverride.EndsWith("/reference-to-video"),
        "image.ideogram" or "image.bfl_steps" or "image.flux2" or "image.flux2_klein" or "image.flux2_dev"
            or "image.flux2_flex" or "image.mask_edit" or "image.bria" or "image.bria_edit" or "image.qwen3"
            or "image.zimage" or "image.nanobanana2" or "image.nanobanana21" or "image.flux2_fast"
            or "image.krea3" or "image.fibo2" or "image.fibo2_edit"
            or "video.veo" or "video.h3" or "video.h3_i2v" or "video.h3_ref" or "video.pixverse"
            or "video.wan27" or "video.wan27_i2v" or "video.wan27_ref" or "video.wan26" or "video.wan25"
            or "video.wan22" or "video.ltx2" or "video.ltx13b" or "video.vidu" or "video.wan3" or "video.wan3_i2v"
            or "video.vidu4" or "video.pixverse6" or "video.pixverse6_i2v" or "video.pixverse7" or "video.kandinsky6"
            or "video.kandinsky6_i2v" or "video.h3max" or "video.h3max_i2v" or "video.wan3_ref" or "video.h3max_ref"
            or "video.vidu4_ref" => true,
        _ => false
    };

    public static bool UsesBflAspectRatio(ModelDefinition model) => model.Id is "flux-3.1-image" or "flux-3-image"
        or "flux-3-image-klein" or "flux-pro-1.1-ultra" or "flux-kontext-pro" or "flux-kontext-max";

    public static bool SupportsSteps(List<string> flags) => flags.Contains("fal_t2i_params") || flags.Contains("fal_img_steps");

    public static bool SupportsGuidance(List<string> flags) => flags.Contains("fal_t2i_params") || flags.Contains("fal_img_guidance");

    /// <summary>Swarm parameters consumed directly by the selected request builder.</summary>
    private static IEnumerable<string> CoreParamsFor(ModelDefinition model, List<string> flags)
    {
        if (model.SupportsInitImage) yield return "initimage";
        if (SupportsBatch(model)) yield return "batchsize";
        if (SupportsSeed(model))
        {
            yield return "seed";
            yield return "noseedincrement";
        }
        if (SupportsSteps(flags)) yield return "steps";
        if (SupportsGuidance(flags)) yield return "cfgscale";
        if (model.Family is "image.mask_edit" or "image.bria_edit" or "image.fibo2_edit"
            || model.Family == "image.ideogram" && model.Id is "V_2" or "V_2_TURBO" or "V_3" or "ideogram-4-5" or "ideogram-4-6")
        {
            yield return "maskimage";
        }
        if (model.Family is "image.bfl" or "image.bfl_steps")
        {
            // Swarm uses Aspect Ratio and Side Length to calculate Width and Height.
            yield return "aspectratio";
            if (!UsesBflAspectRatio(model))
            {
                yield return "sidelength";
                yield return "width";
                yield return "height";
            }
        }
    }

    public static List<string> FlagsFor(ModelDefinition model)
    {
        List<string> flags = [];
        if (FamilyFlags.TryGetValue(model.Family, out string[] familyFlags))
        {
            flags.AddRange(familyFlags);
        }
        if (model.Family.StartsWith("image.flux2"))
        {
            flags.Add(model.SupportsInitImage ? "fal_flux2_edit_params" : "fal_img_size");
        }
        if (model.EndpointOverride == "fal-ai/minimax/image-01")
        {
            flags.AddRange(["fal_img_safety", "fal_no_format"]);
        }
        if (model.Family == "image.standard")
        {
            flags = model.EndpointOverride switch
            {
                "fal-ai/flux-pro/kontext" or "fal-ai/flux-pro/kontext/max" => ["fal_aspect_image", "fal_img_guidance"],
                "fal-ai/flux-pro/v1.1" => ["fal_img_size", "fal_img_format"],
                "fal-ai/flux-kontext-lora" => ["fal_img_common", "fal_t2i_params"],
                "fal-ai/ideogram/v2/turbo" or "fal-ai/ideogram/v2a" or "fal-ai/ideogram/v2a/turbo"
                    => ["fal_aspect_image", "fal_no_format", "fal_img_safety"],
                "fal-ai/ideogram/v3" or "ideogram/v4.5" or "ideogram/v4.6" or "fal-ai/bytedance/seedream/v4/edit"
                    => ["fal_img_size", "fal_img_safety"],
                "fal-ai/fast-lightning-sdxl" => ["fal_img_size", "fal_img_safety", "fal_img_steps"],
                "fal-ai/hidream-i1-fast" => ["fal_img_size", "fal_img_common", "fal_img_steps"],
                string id when id.StartsWith("bytedance/seedream/v5") => ["fal_img_size", "fal_img_common"],
                _ => flags
            };
        }
        if (UpscaleField(model) is not null)
        {
            flags.Add("fal_utility_params");
        }
        if (!string.IsNullOrEmpty(model.FeatureFlag))
        {
            flags.Add(model.FeatureFlag);
        }
        flags.AddRange(model.ExtraFlags);
        // Shared image-control flags split into per-control flags so a family can opt out of one (no safety checker, no format).
        if (flags.Contains("fal_img_common"))
        {
            flags.AddRange(["fal_img_safety", "fal_img_format"]);
        }
        if (flags.Contains("fal_aspect_image") && !flags.Contains("fal_no_format"))
        {
            flags.Add("fal_aspect_format");
        }
        return [.. flags.Distinct()];
    }

    public static List<string> UnknownFamilies(IEnumerable<ModelDefinition> models)
    {
        List<string> bad = [];
        foreach (ModelDefinition model in models)
        {
            if (!FamilyFlags.ContainsKey(model.Family) && !bad.Contains(model.Family))
            {
                bad.Add(model.Family);
            }
        }
        return bad;
    }

    public static JObject BuildClientMap()
    {
        JObject models = [];
        foreach ((string fullName, ModelDefinition model) in APIProviderRegistry.Instance.ModelsByFullName)
        {
            List<string> flags = FlagsFor(model);
            models[fullName] = new JObject
            {
                ["family"] = model.Family,
                ["modality"] = model.Modality.ToString().ToLowerInvariant(),
                ["init_image"] = model.SupportsInitImage,
                ["supports_batch"] = SupportsBatch(model),
                ["core_params"] = new JArray(CoreParamsFor(model, flags)),
                ["flags"] = new JArray(flags)
            };
        }
        return new JObject { ["models"] = models };
    }
}
