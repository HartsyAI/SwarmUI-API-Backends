using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Hartsy.Extensions.APIBackends.Models;

/// <summary>Maps declared model families to the UI feature flags that expose their params.
/// This is the single source of truth: the C# request builders and the browser both read from here,
/// so the UI can no longer offer a param the request builder ignores (or vice versa).</summary>
public static class ModelCapabilities
{
    /// <summary>Feature flags each param family turns on.</summary>
    private static readonly Dictionary<string, string[]> FamilyFlags = new()
    {
        ["image.standard"] = ["fal_img_size", "fal_img_common", "fal_t2i_params"],
        // FLUX.2 takes size plus safety only - no batch, steps, guidance or negative prompt.
        ["image.flux2"] = ["fal_img_size", "fal_img_common", "fal_flux2_params"],
        // FLUX.2 editing splits three ways: pro/max take neither steps nor guidance, flex takes both,
        // and dev additionally takes a batch count.
        ["image.flux2_edit"] = ["fal_flux2_edit_params", "fal_img_common", "fal_flux2_params"],
        ["image.flux2_edit_flex"] = ["fal_flux2_edit_params", "fal_img_common", "fal_flux2_params", "fal_t2i_params"],
        ["image.flux2_edit_dev"] = ["fal_flux2_edit_params", "fal_img_common", "fal_flux2_params", "fal_t2i_params", "fal_prompt_expansion"],
        // Qwen 2.0 has no steps or guidance; Z-Image has steps but no guidance.
        ["image.qwen2"] = ["fal_img_size", "fal_img_common", "fal_prompt_expansion"],
        ["image.zimage"] = ["fal_img_size", "fal_img_common", "fal_img_steps", "fal_prompt_expansion"],
        ["image.nanobanana2"] = ["fal_nb2_params"],
        ["image.aspect"] = ["fal_aspect_image"],
        ["image.aspect_res"] = ["fal_aspect_image", "fal_resolution_image"],
        // Edit endpoints with a mask: Ideogram V3 Edit requires it; Bria FIBO Edit takes it optionally.
        ["image.mask_edit"] = ["fal_img_size", "fal_img_common", "fal_t2i_params"],
        ["image.bria_edit"] = ["fal_img_steps"],
        ["image.recraft4"] = ["fal_img_size"],
        ["image.nanobanana21"] = ["fal_nb2_params"],
        ["image.flux3"] = ["fal_aspect_image", "fal_resolution_image"],
        ["image.recraft"] = ["fal_recraft_params"],
        ["image.bria"] = ["fal_aspect_image", "fal_t2i_params"],
        // FLUX (BFL) image models: size, seed and init image come from core params; BFL's own controls
        // (prompt enhancement, guidance, raw mode) come from each model's ExtraFlags.
        ["image.bfl"] = [],
        // FLUX (BFL) models that take steps (Dev, Flex). fal_img_steps is the shared "model takes steps" gate.
        ["image.bfl_steps"] = ["fal_img_steps"],
        ["utility.image"] = ["fal_utility_params"],
        ["utility.video"] = ["fal_utility_params", "fal_utility_video_params"],
        ["video.kling"] = ["fal_kling_video_params", "fal_kling_audio", "fal_kling_negative"],
        ["video.kling_start_image"] = ["fal_kling_video_params", "fal_kling_audio", "fal_kling_negative"],
        ["video.kling4"] = ["fal_kling_video_params"],
        ["video.kling4_i2v"] = ["fal_kling_video_params"],
        ["video.veo"] = ["fal_veo_video_params"],
        ["video.veo_ref"] = ["fal_veo_video_params", "fal_ref_images"],
        ["video.luma"] = ["fal_luma_video_params"],
        ["video.minimax"] = ["fal_minimax_video_params"],
        ["video.hunyuan"] = ["fal_hunyuan_video_params"],
        ["video.seedance1"] = ["fal_seedance1_video_params"],
        ["video.seedance2"] = ["fal_seedance2_video_params", "fal_seedance2_duration"],
        // Per-family video enums, verified against fal's published schemas 2026-08-12.
        ["video.wan22"] = ["fal_wan22_params", "fal_video_negative"],
        ["video.pixverse"] = ["fal_pixverse_params", "fal_video_negative"],
        ["video.ltx2"] = ["fal_ltx2_params", "fal_video_audio", "fal_video_negative"],
        ["video.ltx13b"] = ["fal_ltx13b_params", "fal_video_negative"],
        ["video.vidu"] = ["fal_vidu_params", "fal_video_audio"],
        ["video.pika"] = ["fal_pika_params", "fal_video_negative"],
        ["video.kandinsky"] = ["fal_kandinsky_params"],
        ["video.cogvideox"] = ["fal_video_negative"],
        ["video.wan25"] = ["fal_wan25_params", "fal_wan_audio", "fal_wan_expansion", "fal_video_negative"],
        ["video.wan26"] = ["fal_wan26_params", "fal_wan2x_resolution", "fal_wan_audio", "fal_wan_expansion", "fal_wan_multishot", "fal_video_negative"],
        ["video.wan27"] = ["fal_wan27_params", "fal_wan27_aspect", "fal_wan2x_resolution", "fal_wan_audio", "fal_wan_expansion", "fal_video_negative"],
        // Image-to-video takes its aspect ratio from the input image, so no aspect param.
        ["video.wan27_i2v"] = ["fal_wan27_params", "fal_wan2x_resolution", "fal_wan_audio", "fal_wan_expansion", "fal_end_image_url", "fal_video_negative"],
        ["video.wan27_ref"] = ["fal_wan27ref_params", "fal_wan27_aspect", "fal_wan2x_resolution", "fal_wan_multishot", "fal_video_negative"],
        // Kling V3 Turbo takes prompt, image and duration only.
        ["video.kling_turbo"] = ["fal_kling_turbo_params"],
        // Seedance 2.5 runs to 30s and takes no seed input; 2.0 (incl. Mini) stays capped at 15s.
        ["video.seedance25"] = ["fal_seedance25_params", "fal_seedance2_video_params"],
        ["video.seedance25_i2v"] = ["fal_seedance25_params", "fal_seedance2_video_params", "fal_end_image_url"],
        // FLUX 3: no seed input, safety_tolerance instead of a negative prompt. i2v shares the same params.
        ["video.flux3"] = ["fal_flux3_params", "fal_video_audio"],
        // Same model on BFL's own API: duration/aspect/safety match fal, but resolution is hd/fhd.
        ["video.bfl_flux3"] = ["bfl_flux3_params", "fal_flux3_params", "fal_video_audio"],
        // MiniMax H3: 768P/2K/4K, no seed input. i2v derives aspect from the image and adds a last frame.
        ["video.h3"] = ["fal_h3_params", "fal_h3_aspect", "fal_prompt_expansion"],
        ["video.h3_i2v"] = ["fal_h3_params", "fal_prompt_expansion", "fal_end_image_url"],
        ["video.h3_ref"] = ["fal_h3_params", "fal_h3_ref_aspect", "fal_prompt_expansion", "fal_ref_images", "fal_ref_videos", "fal_ref_audio"],
        ["video.grok"] = ["fal_video_params", "fal_video_audio", "fal_video_negative"],
        // Dec 2026 lines. Audio, negative prompt, prompt expansion and last frame reuse the shared flags.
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
        // Dec 2026 image lines.
        ["image.flux2_fast"] = ["fal_img_size", "fal_img_format", "fal_img_safety", "fal_prompt_expansion"],
        ["image.flux2_fast_edit"] = ["fal_flux2_edit_params", "fal_img_format", "fal_img_safety", "fal_prompt_expansion"],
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

    /// <summary>Families of providers whose params are exposed by each model's own feature flag rather than by the
    /// family. For these, <see cref="FlagsFor"/> also activates the model's declared feature flag.</summary>
    private static readonly HashSet<string> NativeProviderFamilies =
    [
        "image.openai", "image.google", "image.ideogram", "image.grok",
        "image.bfl", "image.bfl_steps", "video.bfl_flux3", "video.grok_native", "video.google_omni"
    ];

    /// <summary>Families whose request builders send a per-call image count. Everything else produces exactly
    /// one result per call, so offering Batch Size for them would be a knob that does nothing.</summary>
    private static readonly HashSet<string> BatchCapableFamilies =
    [
        "image.standard", "image.aspect", "image.aspect_res",
        "image.qwen2", "image.zimage", "image.nanobanana2", "image.nanobanana21", "image.openai", "image.grok", "image.flux2_edit_dev",
        "image.flux2_fast", "image.flux2_fast_edit", "image.muse", "image.h3img", "image.h3img_edit"
    ];

    /// <summary>Whether one call to this model can return more than one image.</summary>
    public static bool SupportsBatch(ModelDefinition model) => BatchCapableFamilies.Contains(model.Family);

    /// <summary>All flags a model activates: its family's, its own declared flag, and any extras.</summary>
    public static List<string> FlagsFor(ModelDefinition model)
    {
        List<string> flags = [];
        if (FamilyFlags.TryGetValue(model.Family, out string[] familyFlags))
        {
            flags.AddRange(familyFlags);
        }
        // Edit/reference image models additionally unhide the shared image-input params.
        if (model.SupportsInitImage && model.Modality == ModelModality.Image)
        {
            flags.Add("fal_i2i_params");
        }
        if (NativeProviderFamilies.Contains(model.Family) && !string.IsNullOrEmpty(model.FeatureFlag) && !flags.Contains(model.FeatureFlag))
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

    /// <summary>Whether every declared family is known. Returns the offending families, empty if all valid.</summary>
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

    /// <summary>Builds the capability map the browser uses to decide param visibility,
    /// replacing the model-name pattern matching that used to live in api-backends.js.</summary>
    public static JObject BuildClientMap()
    {
        JObject models = [];
        foreach ((string fullName, ModelDefinition model) in APIProviderRegistry.Instance.ModelsByFullName)
        {
            models[fullName] = new JObject
            {
                ["family"] = model.Family,
                ["modality"] = model.Modality.ToString().ToLowerInvariant(),
                ["init_image"] = model.SupportsInitImage,
                ["supports_batch"] = SupportsBatch(model),
                ["flags"] = new JArray(FlagsFor(model))
            };
        }
        return new JObject { ["models"] = models };
    }
}
