using Hartsy.Extensions.APIBackends.Models;
using Newtonsoft.Json.Linq;
using SwarmUI.Text2Image;
using SwarmUI.Utils;
using static Hartsy.Extensions.APIBackends.SwarmUIAPIBackends;

namespace Hartsy.Extensions.APIBackends.Providers;

public sealed partial class FalRequestBuilder
{
    private static void KlingPreview(T2IParamInput input, JObject body, ModelDefinition model)
    {
        PutInt(input, body, "duration", Kling45Duration);
        Put(input, body, "resolution", Kling45Resolution);
        if (model.ExtraFlags.Contains("fal_kling45_aspect"))
        {
            Put(input, body, "aspect_ratio", Kling45Aspect);
            if (model.SupportsInitImage)
            {
                AddReferenceUrls(input, body, "image_urls", null, null);
                CheckCount(body, "image_urls", 1, 9);
            }
            return;
        }
        if (body.Remove("image_url", out JToken start)) body["start_image_url"] = start;
        Put(input, body, "end_image_url", EndImageUrlParam);
        if (body["start_image_url"] is null && body["end_image_url"] is null)
            throw new SwarmUserErrorException("Kling requires an Init Image or an end image URL.");
        if (body["end_image_url"] is not null && string.IsNullOrWhiteSpace((string)body["prompt"]))
            throw new SwarmUserErrorException("Kling requires a prompt when using an end image.");
    }

    private static void KlingDraft(T2IParamInput input, JObject body, ModelDefinition model)
    {
        body.Remove("prompt");
        if (!input.TryGet(Kling45Draft, out string draft) || string.IsNullOrWhiteSpace(draft))
            throw new SwarmUserErrorException("Enter the fal_draft_id from a 480p Kling preview.");
        body["draft_id"] = draft.Trim();
    }

    private static void Seedance26(T2IParamInput input, JObject body, ModelDefinition model)
    {
        bool flash = model.ExtraFlags.Contains("fal_seed26_flash");
        Put(input, body, "resolution", flash ? Seed26FlashResolution : Seed26Resolution);
        if (flash && (string)body["resolution"] == "4k")
            throw new SwarmUserErrorException("Seedance 2.6 Flash supports 720p and 1080p.");
        Put(input, body, "duration", Seed26Duration);
        if (input.TryGet(GenerateAudioParam_FalVideo, out bool audio)) body["generate_audio"] = audio;
        if (model.ExtraFlags.Contains("fal_end_image_url"))
        {
            RequireImage(body);
            Put(input, body, "end_image_url", EndImageUrlParam);
            return;
        }
        Put(input, body, "aspect_ratio", Seed26Aspect);
        if (!model.SupportsInitImage) return;

        AddReferenceUrls(input, body, "image_urls", "video_urls", "audio_urls");
        AddSeedAndNegative(input, body, negative: false);
        string task = input.Get(Seed26Task, "reference");
        body["task"] = task;
        bool videoRequired = task is "editing" or "extension";
        if (videoRequired) body["aspect_ratio"] = "auto";
        if (task == "editing") body["duration"] = "auto";
        CheckCount(body, "video_urls", videoRequired ? 1 : 0, 10);
        CheckCount(body, "image_urls", 0, 30);
        CheckCount(body, "audio_urls", 0, 10);
        RequireVisualReference(body);
    }

    private static void PixVerse7(T2IParamInput input, JObject body, ModelDefinition model)
    {
        PutInt(input, body, "duration", Pix7Duration);
        Put(input, body, "resolution", Pix7Resolution);
        AddSeedAndNegative(input, body, negative: false);
        if (input.TryGet(GenerateAudioParam_FalVideo, out bool audio)) body["generate_audio_switch"] = audio;
        if (!model.SupportsInitImage)
        {
            Put(input, body, "aspect_ratio", Pix7Aspect);
            return;
        }
        if (!model.ExtraFlags.Contains("fal_ref_images"))
        {
            RequireImage(body);
            return;
        }
        Put(input, body, "aspect_ratio", Pix7RefAspect);
        AddReferenceUrls(input, body, "image_urls", "video_urls", "audio_urls");
        RequireVisualReference(body);
        foreach (string type in new[] { "image", "video", "audio" })
        {
            string field = type + "_urls";
            CheckCount(body, field, 0, type == "image" ? 30 : 5);
            if (!body.Remove(field, out JToken urls)) continue;
            string label = char.ToUpperInvariant(type[0]) + type[1..];
            body[type + "_references"] = new JArray(urls.Select((url, index) => new JObject
            {
                [type + "_url"] = url,
                ["ref_name"] = $"{label}{index + 1}"
            }));
        }
    }

    private static void MuseVideo(T2IParamInput input, JObject body, ModelDefinition model)
    {
        PutInt(input, body, "duration", Muse2Duration);
        bool followSource = model.ExtraFlags.Contains("fal_muse2_auto");
        Put(input, body, "aspect_ratio", followSource ? Muse2SourceAspect : Muse2Aspect);
        if ((string)body["aspect_ratio"] == "auto") body.Remove("aspect_ratio");
        if (!model.SupportsInitImage) return;
        if (!model.ExtraFlags.Contains("fal_ref_images"))
        {
            RequireImage(body);
            return;
        }
        bool edit = model.ExtraFlags.Contains("fal_ref_videos");
        AddReferenceUrls(input, body, "reference_image_urls", edit ? "video_urls" : null, "reference_audio_urls");
        CheckCount(body, "reference_image_urls", 0, 20);
        CheckCount(body, "reference_audio_urls", 0, 5);
        if (edit) CheckCount(body, "video_urls", 1, 5);
        else if (model.ExtraFlags.Contains("fal_utility_video_params"))
        {
            if (!input.TryGet(VideoUrlParam_FalUtility, out string url) || string.IsNullOrWhiteSpace(url))
                throw new SwarmUserErrorException("Enter the Input Video URL to continue.");
            body["video_url"] = url.Trim();
        }
        else if (body["reference_image_urls"] is null && body["reference_audio_urls"] is null)
            throw new SwarmUserErrorException("Add an image or audio reference for Muse Video 2.");
    }

    private static void MuseImage(T2IParamInput input, JObject body, ModelDefinition model)
    {
        int count = GetNumImages(input);
        if (count > 10) throw new SwarmUserErrorException("Muse Image 2 supports up to 10 images per batch.");
        body["num_images"] = count;
        Put(input, body, "output_format", OutputFormatParam_Fal);
        Put(input, body, "aspect_ratio", Muse2ImageAspect);
        if ((string)body["aspect_ratio"] == "auto") body.Remove("aspect_ratio");
        if (!model.SupportsInitImage) return;
        AddReferenceUrls(input, body, "image_urls", null, null);
        CheckCount(body, "image_urls", 1, 10);
    }

    private static void RequireImage(JObject body)
    {
        if (body["image_url"] is null) throw new SwarmUserErrorException("Choose an Init Image for image-to-video.");
    }

    private static void RequireVisualReference(JObject body)
    {
        if (body["image_urls"] is null && body["video_urls"] is null)
            throw new SwarmUserErrorException("Add at least one image or video reference.");
    }

    private static void CheckCount(JObject body, string field, int min, int max)
    {
        int count = (body[field] as JArray)?.Count ?? 0;
        if (count < min || count > max)
            throw new SwarmUserErrorException($"Expected {min} to {max} entries for {field}, received {count}.");
    }
}
