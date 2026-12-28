using Hartsy.Extensions.APIBackends.Backends;
using Hartsy.Extensions.APIBackends.Models;
using Newtonsoft.Json.Linq;
using SwarmUI.Media;
using SwarmUI.Text2Image;
using SwarmUI.Utils;
using Xunit;
using static Hartsy.Extensions.APIBackends.SwarmUIAPIBackends;

namespace Hartsy.Extensions.APIBackends.Tests;

public sealed partial class BackendTests
{
    private static T2IParamInput MediaInput(string id)
    {
        APIProviderMetadata fal = APIProviderRegistry.Instance.Providers["fal_api"];
        T2IParamInput input = new(null);
        input.Set(T2IParamTypes.Model, fal.Models["API Models/Fal/" + id]);
        input.Set(T2IParamTypes.Prompt, "A red kite");
        return input;
    }

    private static JObject BuildMedia(T2IParamInput input) =>
        APIProviderRegistry.Instance.Providers["fal_api"].RequestConfig.BuildRequest(input);

    [Fact]
    public void MaskEditorUsesSwarmInputsAndSendsEachImageOnce()
    {
        T2IParamInput input = MediaInput("Ideogram/ideogram-v3-edit");
        string name = input.Get(T2IParamTypes.Model).Name;
        JToken controls = ModelCapabilities.BuildClientMap()["models"][name]["core_params"];
        Assert.Contains("maskimage", controls.Values<string>());
        Assert.Contains("batchsize", controls.Values<string>());
        Assert.DoesNotContain("steps", controls.Values<string>());
        input.Set(T2IParamTypes.InitImage, new Image([1, 2], MediaType.ImageJpg));
        Assert.Throws<SwarmUserErrorException>(() => BuildMedia(input));
        input.Set(T2IParamTypes.MaskImage, new Image([3, 4], MediaType.ImagePng));
        input.Set(T2IParamTypes.BatchSize, 2);
        JObject body = BuildMedia(input);
        Assert.Equal("data:image/jpeg;base64,AQI=", (string)body["image_url"]);
        Assert.Equal("data:image/png;base64,AwQ=", (string)body["mask_url"]);
        Assert.Null(body["image_urls"]);
        Assert.Null(body["image_size"]);
        Assert.Equal(2, (int)body["num_images"]);
    }

    [Theory]
    [InlineData("Utility/rembg", null)]
    [InlineData("Utility/esrgan", "scale")]
    [InlineData("Utility/topaz-upscale", "upscale_factor")]
    public void UtilityOnlySendsSupportedScaleFields(string id, string field)
    {
        T2IParamInput input = MediaInput(id);
        input.Set(UpscaleFactorParam_FalUtility, 2.0);
        Assert.Throws<SwarmUserErrorException>(() => BuildMedia(input));
        input.Set(T2IParamTypes.InitImage, new Image([1, 2], MediaType.ImagePng));
        JObject body = BuildMedia(input);
        Assert.Equal(field == "scale", body.ContainsKey("scale"));
        Assert.Equal(field == "upscale_factor", body.ContainsKey("upscale_factor"));
    }

    [Theory]
    [InlineData("BFL/FLUX2/flux-2-klein-9b-edit", true, true, false)]
    [InlineData("BFL/FLUX2/flux-2-dev-edit", true, true, true)]
    [InlineData("BFL/FLUX2/flux-2-max-edit", false, false, false)]
    [InlineData("BFL/FLUX2/flux-2-flex-edit", false, true, true)]
    public void FluxEditsSendOnlyDeclaredControls(string id, bool batch, bool steps, bool guidance)
    {
        T2IParamInput input = MediaInput(id);
        input.Set(T2IParamTypes.InitImage, new Image([1, 2], MediaType.ImageJpg));
        input.Set(T2IParamTypes.Steps, 4);
        input.Set(T2IParamTypes.CFGScale, 2.0);
        input.Set(T2IParamTypes.BatchSize, 2);
        JObject body = BuildMedia(input);
        Assert.Null(body["image_url"]);
        Assert.Single((JArray)body["image_urls"]);
        Assert.Equal(batch, body.ContainsKey("num_images"));
        Assert.Equal(steps, body.ContainsKey("num_inference_steps"));
        Assert.Equal(guidance, body.ContainsKey("guidance_scale"));
    }

    [Fact]
    public void MediaRoutesUseOnlyTheirOwnInputs()
    {
        HashSet<string> routes = [];
        foreach (ModelDefinition model in APIProviderRegistry.Instance.ProviderDefs["fal_api"].Models
            .Where(m => m.Family is "video.kling45" or "video.kling45_draft" or "video.seedance26" or "video.pixverse7" or "video.muse2" or "image.muse2"))
        {
            Assert.True(routes.Add(model.EndpointOverride));
            T2IParamInput input = MediaInput(model.Id);
            input.Set(T2IParamTypes.InitImage, new Image([1, 2], MediaType.ImagePng));
            input.Set(RefImageUrlsParam, "https://example.org/i.jpg");
            input.Set(RefVideoUrlsParam, "https://example.org/v.mp4");
            input.Set(RefAudioUrlsParam, "https://example.org/a.wav");
            input.Set(VideoUrlParam_FalUtility, "https://example.org/intro.mp4");
            input.Set(Kling45Draft, "draft");
            input.Set(Kling45Duration, "45");
            input.Set(Kling45Resolution, "480p");
            input.Set(Pix7Duration, "60");
            input.Set(Pix7Resolution, "2k");
            input.Set(Seed26Duration, "30");
            input.Set(Seed26Resolution, "4k");
            input.Set(Seed26FlashResolution, "1080p");
            input.Set(Muse2Duration, "4");
            input.Set(Muse2SourceAspect, "auto");
            input.Set(GenerateAudioParam_FalVideo, true);
            input.Set(T2IParamTypes.BatchSize, 3);
            input.Set(T2IParamTypes.Seed, 27L);
            JObject body = BuildMedia(input);
            Assert.Equal(model.Modality == ModelModality.Image, body.ContainsKey("sync_mode"));
            Assert.Equal(model.Modality == ModelModality.Image, ModelCapabilities.SupportsBatch(model));
            if (model.EndpointOverride.EndsWith("text-to-video"))
                Assert.DoesNotContain(body.Properties(), field => field.Name.Contains("url"));
            if (model.Family == "video.seedance26")
            {
                Assert.Equal(model.Id.Contains("flash") ? "1080p" : "4k", (string)body["resolution"]);
                Assert.Equal(JTokenType.String, body["duration"].Type);
                Assert.Equal(model.Id.EndsWith("ref2v"), body.ContainsKey("seed"));
                Assert.True((bool)body["generate_audio"]);
            }
            if (model.Family == "video.kling45_draft") Assert.Equal(new[] { "draft_id" }, body.Properties().Select(p => p.Name));
            if (model.Family == "video.kling45" && model.Id.EndsWith("i2v"))
            {
                Assert.NotNull(body["start_image_url"]);
                Assert.Null(body["image_url"]);
                Assert.Equal(45, (int)body["duration"]);
            }
            if (model.Family == "video.pixverse7")
            {
                Assert.True((bool)body["generate_audio_switch"]);
                Assert.Equal(60, (int)body["duration"]);
                if (model.Id.EndsWith("ref2v"))
                {
                    Assert.Equal("Image2", (string)body["image_references"][1]["ref_name"]);
                    Assert.Equal("https://example.org/v.mp4", (string)body["video_references"][0]["video_url"]);
                    Assert.Equal("Audio1", (string)body["audio_references"][0]["ref_name"]);
                }
            }
            if (model.Family == "video.muse2")
            {
                Assert.Equal(4, (int)body["duration"]);
                Assert.Null(body["aspect_ratio"]);
                Assert.Equal(model.Id.EndsWith("continue"), body.ContainsKey("video_url"));
                Assert.Equal(model.Id.EndsWith("v2v"), body.ContainsKey("video_urls"));
            }
            if (model.Family == "image.muse2")
            {
                Assert.Equal(3, (int)body["num_images"]);
                Assert.Null(body["image_url"]);
                if (model.SupportsInitImage) Assert.Equal(2, ((JArray)body["image_urls"]).Count);
            }
        }
        Assert.Equal(20, routes.Count);
    }

    [Theory]
    [InlineData("editing", "auto")]
    [InlineData("extension", "15")]
    public void SeedanceVideoTasksFollowTheSource(string task, string duration)
    {
        T2IParamInput input = MediaInput("ByteDance/seedance-2.6-ref2v");
        input.Set(Seed26Task, task);
        input.Set(Seed26Aspect, "16:9");
        input.Set(Seed26Duration, "15");
        input.Set(RefImageUrlsParam, "https://example.org/photo");
        Assert.Throws<SwarmUserErrorException>(() => BuildMedia(input));
        input.Set(RefVideoUrlsParam, "https://example.org/video");
        JObject body = BuildMedia(input);
        Assert.Equal("auto", (string)body["aspect_ratio"]);
        Assert.Equal(duration, (string)body["duration"]);
    }

    [Theory]
    [InlineData("Meta/muse-image-2-edit")]
    [InlineData("Meta/muse-video-2-v2v")]
    [InlineData("Meta/muse-video-2-continue")]
    [InlineData("Kling/kling-4.5-preview-draft")]
    [InlineData("Kling/kling-4.5-preview-i2v")]
    [InlineData("PixVerse/pixverse-v7-ref2v")]
    [InlineData("ByteDance/seedance-2.6-flash-i2v")]
    public void MissingMediaFailsBeforeSubmission(string id) =>
        Assert.Throws<SwarmUserErrorException>(() => BuildMedia(MediaInput(id)));
}
