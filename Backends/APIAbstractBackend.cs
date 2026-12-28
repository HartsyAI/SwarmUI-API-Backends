using Newtonsoft.Json.Linq;
using SwarmUI.Text2Image;
using SwarmUI.Utils;
using SwarmUI.Media;
using SwarmUI.Backends;
using Hartsy.Extensions.APIBackends.Models;
using System.Net.Http;
using System.Threading.Tasks;
using System;

namespace Hartsy.Extensions.APIBackends.Backends;

public abstract class APIAbstractBackend : AbstractT2IBackend
{
    protected static readonly HttpClient HttpClient = NetworkBackendUtils.MakeHttpClient();

    /// <summary>Resolve permissions, credentials and request handling together for the selected model.</summary>
    internal abstract (RequestConfig Config, string Key) Authorize(T2IParamInput input);

    protected abstract string GetBaseUrl(T2IParamInput input, string defaultUrl);

    protected abstract HttpRequestMessage CreateHttpRequest(string baseUrl, JObject requestBody, T2IParamInput input, string apiKey);

    public override Task<bool> LoadModel(T2IModel model, T2IParamInput input)
    {
        if (model is null || Models is null || !Models.TryGetValue("Stable-Diffusion", out List<string> names) || !names.Contains(model.Name))
        {
            return Task.FromResult(false);
        }
        CurrentModelName = model.Name;
        return Task.FromResult(true);
    }

    /// <summary>Determines the media type of a response. The model's declared modality is authoritative, so video models without a "video" key are not labelled as images.</summary>
    protected virtual MediaType DetermineResponseMediaType(JObject responseJson, T2IParamInput input)
    {
        string modelName = input?.Get(T2IParamTypes.Model)?.Name ?? "";
        if (APIProviderRegistry.TryGetModel(modelName, out ModelDefinition model) && model.ProducesVideo)
        {
            return MediaType.VideoMp4;
        }
        if (responseJson["video"] is not null)
        {
            return MediaType.VideoMp4;
        }
        return MediaType.ImagePng;
    }

    public override async Task<Image[]> Generate(T2IParamInput input)
    {
        Logs.Verbose($"[APIAbstractBackend] {GetType().Name} - Starting generation with model: {CurrentModelName}");
        (RequestConfig config, string apiKey) = Authorize(input);
        string baseUrl = GetBaseUrl(input, config.BaseUrl);
        JObject requestBody = config.BuildRequest(input);
        using HttpRequestMessage request = CreateHttpRequest(baseUrl, requestBody, input, apiKey);
        using HttpResponseMessage response = await HttpClient.SendAsync(request, input.InterruptToken);
        string responseText = await response.Content.ReadAsStringAsync(input.InterruptToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new SwarmUserErrorException($"API request failed ({(int)response.StatusCode} {response.StatusCode}). Check your provider settings and model inputs.");
        }
        Logs.Verbose($"[APIAbstractBackend] {GetType().Name} - Received successful response: {response.StatusCode}");
        JObject responseJson = JObject.Parse(responseText);
        if (responseJson["draft_id"]?.Type == JTokenType.String
            && APIProviderRegistry.TryGetModel(input.Get(T2IParamTypes.Model)?.Name ?? "", out ModelDefinition selected)
            && selected.Family == "video.kling45")
        {
            input.ExtraMeta["fal_draft_id"] = (string)responseJson["draft_id"];
            if (responseJson["draft_expires_at"] is JToken expiry) input.ExtraMeta["fal_draft_expires_at"] = expiry.ToString();
        }
        byte[][] data = await config.ProcessResponse(responseJson, request.RequestUri, apiKey, input.InterruptToken);
        MediaType mediaType = DetermineResponseMediaType(responseJson, input);
        Logs.Verbose($"[APIAbstractBackend] {GetType().Name} - Response media type: {mediaType.Extension}, {data.Length} result(s)");
        return [.. data.Select(d => new Image(d, mediaType))];
    }
}
