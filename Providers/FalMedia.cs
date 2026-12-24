using Hartsy.Extensions.APIBackends.Models;

namespace Hartsy.Extensions.APIBackends.Providers;

public sealed partial class FalProvider
{
    /// <summary>Keep each route paired with its controls and the request family that consumes them.</summary>
    private static IEnumerable<ModelDefinition> MediaModels()
    {
        const string kling = "kling/v4.5-preview/";
        const string pix = "pixverse/v7/";
        const string muse = "meta/muse-video-2/";
        yield return Video("Kling/kling-4.5-preview-t2v", "Kling 4.5 Preview", kling + "text-to-video", "kling45", false, "fal_kling45_aspect");
        yield return Video("Kling/kling-4.5-preview-i2v", "Kling 4.5 Preview", kling + "image-to-video", "kling45", true, "fal_end_image_url");
        yield return Video("Kling/kling-4.5-preview-ref2v", "Kling 4.5 Preview", kling + "reference-to-video", "kling45", true,
            "fal_kling45_aspect", "fal_ref_images");
        yield return Video("Kling/kling-4.5-preview-draft", "Kling 4.5 Preview", kling + "draft-to-video", "kling45_draft", false);

        foreach (bool flash in new[] { false, true })
        {
            string id = flash ? "ByteDance/seedance-2.6-flash" : "ByteDance/seedance-2.6";
            string title = flash ? "Seedance 2.6 Flash" : "Seedance 2.6";
            string route = flash ? "bytedance/seedance-2.6/flash/" : "bytedance/seedance-2.6/";
            string resolution = flash ? "fal_seed26_flash" : "fal_seed26_standard";
            yield return Video(id + "-t2v", title, route + "text-to-video", "seedance26", false, resolution, "fal_seed26_aspect");
            yield return Video(id + "-i2v", title, route + "image-to-video", "seedance26", true, resolution, "fal_end_image_url");
            yield return Video(id + "-ref2v", title, route + "reference-to-video", "seedance26", true,
                resolution, "fal_seed26_aspect", "fal_seed26_task", "fal_ref_images", "fal_ref_videos", "fal_ref_audio");
        }

        yield return Video("PixVerse/pixverse-v7-t2v", "PixVerse V7", pix + "text-to-video", "pixverse7", false, "fal_pix7_aspect");
        yield return Video("PixVerse/pixverse-v7-i2v", "PixVerse V7", pix + "image-to-video", "pixverse7", true);
        yield return Video("PixVerse/pixverse-v7-ref2v", "PixVerse V7", pix + "reference-to-video", "pixverse7", true,
            "fal_pix7_ref_aspect", "fal_ref_images", "fal_ref_videos", "fal_ref_audio");

        yield return Video("Meta/muse-video-2-t2v", "Muse Video 2", muse + "text-to-video", "muse2", false, "fal_muse2_aspect");
        yield return Video("Meta/muse-video-2-i2v", "Muse Video 2", muse + "image-to-video", "muse2", true, "fal_muse2_auto");
        yield return Video("Meta/muse-video-2-ref2v", "Muse Video 2", muse + "reference-to-video", "muse2", true,
            "fal_muse2_aspect", "fal_ref_images", "fal_ref_audio");
        yield return Video("Meta/muse-video-2-v2v", "Muse Video 2", muse + "video-to-video", "muse2", true,
            "fal_muse2_auto", "fal_ref_images", "fal_ref_audio", "fal_ref_videos");
        yield return Video("Meta/muse-video-2-continue", "Muse Video 2", muse + "continue-video", "muse2", true,
            "fal_muse2_auto", "fal_ref_images", "fal_ref_audio", "fal_utility_video_params");
        yield return MuseImage(false);
        yield return MuseImage(true);
    }

    private static ModelDefinition Video(string id, string title, string endpoint, string family, bool init, params string[] flags)
    {
        string mode = endpoint[(endpoint.LastIndexOf('/') + 1)..];
        ModelDefinitionBuilder builder = ModelDefinitionBuilder.Create()
            .WithId(id).WithTitle($"{title} ({mode})").WithAuthor(id[..id.IndexOf('/')])
            .WithDescription($"{title} {mode} via fal. Uses your fal credits.")
            .WithEndpointOverride(endpoint).WithFamily($"video.{family}").WithExtraFlags(flags)
            .WithDimensions(1280, 720).WithTags("video", mode);
        if (init) builder.WithInitImage();
        return builder.Build();
    }

    private static ModelDefinition MuseImage(bool edit)
    {
        ModelDefinitionBuilder builder = ModelDefinitionBuilder.Create()
            .WithId(edit ? "Meta/muse-image-2-edit" : "Meta/muse-image-2")
            .WithTitle(edit ? "Muse Image 2 (Edit)" : "Muse Image 2").WithAuthor("Meta")
            .WithDescription(edit ? "Edit one to ten reference images." : "Generate an image from a prompt.")
            .WithEndpointOverride(edit ? "meta/muse-image-2/edit" : "meta/muse-image-2")
            .WithFamily("image.muse2").WithTags("image", edit ? "edit" : "text-to-image");
        if (edit) builder.WithInitImage().WithExtraFlags("fal_ref_images");
        return builder.Build();
    }
}
