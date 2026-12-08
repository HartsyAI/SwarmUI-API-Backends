using Hartsy.Extensions.APIBackends.Models;

namespace Hartsy.Extensions.APIBackends.Providers;

/// <summary>OpenAI API provider for GPT Image models.</summary>
public sealed class OpenAIProvider : IProviderSource
{
    public static OpenAIProvider Instance { get; } = new();

    public ProviderDefinition GetProvider() => ProviderDefinitionBuilder.Create()
        .WithId("openai_api")
        .WithName("OpenAI")
        .WithModelPrefix("OpenAI")
        .WithBaseUrl("https://api.openai.com/v1/images/generations")
        .WithAuthHeader("Bearer")
        .WithModelClass("openai_api", "GPT Image")
        .AddModels(Models)
        .Build();

    private static ModelDefinition[] Models =>
    [
        ModelDefinitionBuilder.Create()
            .WithId("gpt-image-2")
            .WithTitle("GPT Image 2")
            .WithDescription("Photorealistic image generation with precise text rendering and up to 2K resolution. Deprecated by OpenAI: shuts down Feb 10, 2027; use GPT Image 2.6.")
            .WithAuthor("OpenAI")
            .WithDimensions(1024, 1024)
            .WithPreviewImage("Images/ModelPreviews/OpenAI/gpt-image-2.png")
            .WithDate("2026")
            .WithUsageHint("Deprecated, shuts down Feb 10, 2027. Prefer GPT Image 2.6 Sunburst or Flare")
            .WithTags("gpt-image", "high-quality", "text-accurate", "photorealistic")
            .WithFeatureFlag("gpt-image-2_params")
            .WithFamily("image.openai")
            .WithInitImage()
            .Build(),

        ModelDefinitionBuilder.Create()
            .WithId("gpt-image-2.5-sunburst")
            .WithTitle("GPT Image 2.5 Sunburst")
            .WithDescription("OpenAI's most capable model for image generation and editing")
            .WithAuthor("OpenAI")
            .WithDimensions(1024, 1024)
            .WithDate("2026")
            .WithUsageHint("Best for workflows where editing precision matters most")
            .WithTags("gpt-image", "high-quality", "editing")
            .WithFeatureFlag("gpt-image-2_params")
            .WithExtraFlags("openai_complexity")
            .WithFamily("image.openai")
            .WithInitImage()
            .Build(),

        ModelDefinitionBuilder.Create()
            .WithId("gpt-image-2.5-flare")
            .WithTitle("GPT Image 2.5 Flare")
            .WithDescription("OpenAI's fastest model for high-quality everyday image generation")
            .WithAuthor("OpenAI")
            .WithDimensions(1024, 1024)
            .WithDate("2026")
            .WithUsageHint("Best for fast, high-quality everyday image generation")
            .WithTags("gpt-image", "high-quality", "fast")
            .WithFeatureFlag("gpt-image-2_params")
            .WithExtraFlags("openai_complexity")
            .WithFamily("image.openai")
            .WithInitImage()
            .Build(),

        ModelDefinitionBuilder.Create()
            .WithId("gpt-image-2.6-sunburst")
            .WithTitle("GPT Image 2.6 Sunburst")
            .WithDescription("OpenAI's latest high-detail image generation and editing model, with greater precision than 2.5")
            .WithAuthor("OpenAI")
            .WithDimensions(1024, 1024)
            .WithDate("2026")
            .WithUsageHint("Best for detailed images and precise edits")
            .WithTags("gpt-image", "high-quality", "editing")
            .WithFeatureFlag("gpt-image-2_params")
            .WithExtraFlags("openai_complexity")
            .WithFamily("image.openai")
            .WithInitImage()
            .Build(),

        ModelDefinitionBuilder.Create()
            .WithId("gpt-image-2.6-flare")
            .WithTitle("GPT Image 2.6 Flare")
            .WithDescription("OpenAI's latest fast image generation model for iterative, everyday work")
            .WithAuthor("OpenAI")
            .WithDimensions(1024, 1024)
            .WithDate("2026")
            .WithUsageHint("Best for fast, iterative image generation")
            .WithTags("gpt-image", "high-quality", "fast")
            .WithFeatureFlag("gpt-image-2_params")
            .WithExtraFlags("openai_complexity")
            .WithFamily("image.openai")
            .WithInitImage()
            .Build()
    ];
}
