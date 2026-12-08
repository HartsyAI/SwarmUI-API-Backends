using System.Collections.Generic;
using Hartsy.Extensions.APIBackends.Models;

namespace Hartsy.Extensions.APIBackends.Providers;

/// <summary>Grok (xAI) API provider for image and video generation.</summary>
public sealed class GrokProvider : IProviderSource
{
    public static GrokProvider Instance { get; } = new();

    public ProviderDefinition GetProvider() => ProviderDefinitionBuilder.Create()
        .WithId("grok_api")
        .WithName("Grok")
        .WithModelPrefix("Grok")
        .WithBaseUrl("https://api.x.ai/v1/images/generations")
        .WithAuthHeader("Bearer")
        .WithModelClass("grok_api", "Grok")
        .AddModels(Models)
        .Build();

    private static IEnumerable<ModelDefinition> Models =>
    [
        ModelDefinitionBuilder.Create()
            .WithId("grok-2-image")
            .WithTitle("Grok 2 Image")
            .WithDescription("xAI's Grok 2 image generation model")
            .WithAuthor("xAI")
            .WithDimensions(1024, 1024)
            .WithPreviewImage("Images/ModelPreviews/Grok/grok-2-image.png")
            .WithDate("2024")
            .WithUsageHint("High-quality image generation from xAI")
            .WithTags("grok", "xai", "generative")
            .WithFeatureFlag("grok_2_image_params")
            .WithFamily("image.grok")
            .Build(),

        ModelDefinitionBuilder.Create()
            .WithId("grok-imagine-image")
            .WithTitle("Grok Imagine Image")
            .WithDescription("xAI's Grok Imagine image generation model, version 1.0")
            .WithAuthor("xAI")
            .WithDimensions(1024, 1024)
            .WithDate("2026")
            .WithUsageHint("Lower-cost Grok Imagine image generation")
            .WithTags("grok", "xai", "imagine", "generative")
            .WithFeatureFlag("grok_2_image_params")
            .WithFamily("image.grok")
            .Build(),

        ModelDefinitionBuilder.Create()
            .WithId("grok-imagine-image-2.0")
            .WithTitle("Grok Imagine Image 2.0")
            .WithDescription("xAI's recommended image generation and editing model")
            .WithAuthor("xAI")
            .WithDimensions(1024, 1024)
            .WithDate("2026")
            .WithUsageHint("Recommended Grok model for image generation and editing")
            .WithTags("grok", "xai", "imagine", "generative")
            .WithFeatureFlag("grok_2_image_params")
            .WithInitImage()
            .WithFamily("image.grok")
            .Build(),

        ModelDefinitionBuilder.Create()
            .WithId("grok-imagine-video-1.5")
            .WithTitle("Grok Imagine Video 1.5")
            .WithDescription("xAI's flagship video model: native 1080p, lip-synced speech and generated audio, clips up to 15 seconds")
            .WithAuthor("xAI")
            .WithDimensions(1280, 720)
            .WithDate("2026")
            .WithUsageHint("Text-to-video, or supply an Init Image to animate it (output then matches the image's aspect ratio)")
            .WithTags("grok", "xai", "video", "audio")
            .WithFeatureFlag("grok_video_params")
            .WithExtraFlags("fal_ref_images", "grok_video_15")
            .WithFamily("video.grok_native")
            .WithInitImage()
            .Build(),

        ModelDefinitionBuilder.Create()
            .WithId("grok-imagine-video-1.5-lite")
            .WithTitle("Grok Imagine Video 1.5 Lite")
            .WithDescription("Lowest price per second for simple videos: text-to-video and image-to-video with audio, 1080p by upscaling 720p")
            .WithAuthor("xAI")
            .WithDimensions(1280, 720)
            .WithDate("2026")
            .WithUsageHint("Text-to-video, or supply an Init Image to animate it")
            .WithTags("grok", "xai", "video", "audio", "fast")
            .WithFeatureFlag("grok_video_params")
            .WithFamily("video.grok_native")
            .WithInitImage()
            .Build(),

        ModelDefinitionBuilder.Create()
            .WithId("grok-imagine-video")
            .WithTitle("Grok Imagine Video")
            .WithDescription("First-generation Grok Imagine video model: text-to-video and image-to-video up to 720p, clips up to 15 seconds")
            .WithAuthor("xAI")
            .WithDimensions(1280, 720)
            .WithDate("2026")
            .WithUsageHint("Text-to-video, or supply an Init Image to animate it; resolution is capped at 720p")
            .WithTags("grok", "xai", "video", "audio")
            .WithFeatureFlag("grok_video_params")
            .WithExtraFlags("grok_video_720", "fal_ref_images")
            .WithFamily("video.grok_native")
            .WithInitImage()
            .Build(),

        ModelDefinitionBuilder.Create()
            .WithId("grok-imagine-video-edit")
            .WithTitle("Grok Imagine Video Edit")
            .WithDescription("Edit an existing video from a text instruction. The result keeps the source's length, aspect ratio and resolution (capped at 720p)")
            .WithAuthor("xAI")
            .WithDimensions(1280, 720)
            .WithDate("2026")
            .WithUsageHint("Set Input Video URL to a public .mp4 (H.264, H.265 or AV1, up to 8.7s) and describe the change")
            .WithTags("grok", "xai", "video", "editing")
            .WithFeatureFlag("grok_video_edit_params")
            .WithExtraFlags("grok_video_edit", "fal_utility_video_params")
            .WithFamily("video.grok_native")
            .Build(),

        ModelDefinitionBuilder.Create()
            .WithId("grok-imagine-video-extend")
            .WithTitle("Grok Imagine Video Extend")
            .WithDescription("Continue an existing video by 2 to 10 seconds, keeping its aspect ratio and resolution (capped at 720p)")
            .WithAuthor("xAI")
            .WithDimensions(1280, 720)
            .WithDate("2026")
            .WithUsageHint("Set Input Video URL to a public .mp4 (H.264, H.265 or AV1, 2 to 15s) and describe what happens next")
            .WithTags("grok", "xai", "video", "extension")
            .WithFeatureFlag("grok_video_extend_params")
            .WithExtraFlags("grok_video_extend", "fal_utility_video_params")
            .WithFamily("video.grok_native")
            .Build()
    ];
}
