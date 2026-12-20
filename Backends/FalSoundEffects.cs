using System.IO;
using System.Net.Http;
using System.Text;
using System.Globalization;
using Hartsy.Extensions.APIBackends.Models;
using Newtonsoft.Json.Linq;
using SwarmUI.Core;
using SwarmUI.Media;
using SwarmUI.Text2Image;
using SwarmUI.Utils;

namespace Hartsy.Extensions.APIBackends.Backends;

/// <summary>One explicitly confirmed fal sound effect through Swarm's normal Generate path.</summary>
internal static class FalSoundEffects
{
    internal const string Feature = "api_fal_sfx";
    internal static T2IRegisteredParam<double> Duration;
    internal static T2IRegisteredParam<string> Approval;

    // A fal result points to a separate media host. Neither request may follow redirects.
    internal static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10)
    });
    private static readonly Dictionary<(string User, Guid Id), long> Used = [];

    internal static void Register()
    {
        T2IParamGroup group = new("Cloud Sound Effects", Toggles: true, Open: true, OrderPriority: -20);
        Duration = T2IParamTypes.Register<double>(new("Fal Sound Seconds", "", "3", Min: 0.5, Max: 30, Step: 0.5,
            Group: group, FeatureFlag: Feature, DoNotPreview: true, ViewType: ParamViewType.SLIDER));
        Approval = T2IParamTypes.Register<string>(new("Fal Sound Approval", "", "", VisibleNormally: false,
            FeatureFlag: Feature, HideFromMetadata: true, ExtraHidden: true, DoNotSave: true, Nonreusable: true,
            DoNotPreview: true, IgnoreIf: "", Permission: APIBackendsPermissions.PermUseCloudAudio));
        T2IEngine.PreGenerateEvent += request =>
        {
            T2IParamInput input = request.UserInput;
            if (IsSelected(input))
            {
                Validate(input);
                input.RequiredFlags.Add(Feature);
            }
            else if (input.TryGet(Approval, out _))
            {
                throw new SwarmUserErrorException("The selected model changed. Select the fal sound effect again.");
            }
        };
    }

    internal static bool IsSelected(T2IParamInput input) =>
        APIProviderRegistry.TryGetModel(input.Get(T2IParamTypes.Model)?.Name, out ModelDefinition model)
        && model.Modality == ModelModality.Audio;

    private static void Validate(T2IParamInput input)
    {
        if (!SwarmUIAPIBackends.AudioLabAvailable || Approval is null || !input.TryGet(Approval, out string id)
            || string.IsNullOrEmpty(id) || !input.TryGet(Duration, out double seconds))
        {
            throw new SwarmUserErrorException("Enable Cloud Sound Effects and choose Generate paid sound once.");
        }
        if (input.Get(T2IParamTypes.Images, 1) != 1 || input.Get(T2IParamTypes.BatchSize, 1) != 1
            || input.Get(T2IParamTypes.DoNotSave, false))
        {
            throw new SwarmUserErrorException("Paid sound effects require a single saved result. Previews and batches are disabled.");
        }
        string text = input.Get(T2IParamTypes.Prompt, "");
        if (!double.IsFinite(seconds) || seconds is < 0.5 or > 30 || string.IsNullOrWhiteSpace(text)
            || text.EnumerateRunes().Count() > 450)
        {
            throw new SwarmUserErrorException("Enter a description of up to 450 characters and a duration of 0.5 to 30 seconds.");
        }
    }

    /// <summary>Deduplicate retries across backend instances. An approval never comes from a saved control.</summary>
    private static void Consume(T2IParamInput input)
    {
        string[] parts = input.Get(Approval).Split(':');
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (parts.Length != 3 || parts[0] != "pay-fal" || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out long issued)
            || issued < now - 300 || issued > now + 60 || !Guid.TryParseExact(parts[2], "N", out Guid id))
        {
            throw new SwarmUserErrorException("Invalid or expired sound approval. Check your clock and confirm again.");
        }
        lock (Used)
        {
            foreach ((string User, Guid Id) expired in Used.Where(pair => pair.Value < now).Select(pair => pair.Key).ToArray())
            {
                Used.Remove(expired);
            }
            if (!Used.TryAdd((input.SourceSession.User.UserID, id), issued + 300))
            {
                throw new SwarmUserErrorException("This paid sound request was already submitted.");
            }
        }
    }

    internal static async Task<AudioFile> Generate(T2IParamInput input, string key, HttpClient client)
    {
        Validate(input);
        RequestConfig config = APIProviderRegistry.Instance.Providers["fal_api"].RequestConfig;
        if (!APIProviderRegistry.TryGetModel(input.Get(T2IParamTypes.Model).Name, out ModelDefinition model)
            || model.Family != "audio.fal_sfx")
        {
            throw new SwarmUserErrorException("Unsupported sound model.");
        }
        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(input.InterruptToken, Program.GlobalProgramCancel);
        deadline.CancelAfter(TimeSpan.FromSeconds(90));
        CancellationToken token = deadline.Token;
        using HttpRequestMessage request = new(HttpMethod.Post, $"{config.BaseUrl}/{model.EndpointOverride}")
        {
            Content = new StringContent(config.BuildRequest(input).ToString(), Encoding.UTF8, "application/json")
        };
        DynamicAPIBackend.AddAuthHeader(request, "fal_api", key);
        token.ThrowIfCancellationRequested();
        Consume(input);
        try
        {
            byte[] json = await Read(client, request, 64 * 1024, token);
            string url = (string)JObject.Parse(Encoding.UTF8.GetString(json))["audio"]?["url"];
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri media) || media.Scheme != Uri.UriSchemeHttps
                || !media.IsDefaultPort || media.UserInfo.Length != 0
                || !(media.IdnHost == "fal.media" || media.IdnHost.EndsWith(".fal.media", StringComparison.Ordinal)))
            {
                throw new SwarmUserErrorException("fal returned an invalid audio location.");
            }
            using HttpRequestMessage download = new(HttpMethod.Get, media);
            byte[] bytes = await Read(client, download, 2 * 1024 * 1024, token);
            using MemoryStream stream = new(bytes, writable: false);
            ATL.Track track = new(stream);
            if (track.AudioFormat.ID != ATL.AudioData.AudioDataIOFactory.CID_MPEG || track.SampleRate != 44100
                || !double.IsFinite(track.DurationMs) || track.DurationMs is <= 0 or > 32000)
            {
                throw new SwarmUserErrorException("fal returned invalid MP3 audio.");
            }
            token.ThrowIfCancellationRequested();
            return new AudioFile(bytes, MediaType.AudioMp3);
        }
        catch (SwarmReadableErrorException)
        {
            throw;
        }
        catch (OperationCanceledException) when (input.InterruptToken.IsCancellationRequested || Program.GlobalProgramCancel.IsCancellationRequested)
        {
            throw new OperationCanceledException(input.InterruptToken);
        }
        catch (Exception)
        {
            // Do not expose the prompt, signed media URL, provider body or credentials in host logs.
            throw new SwarmUserErrorException("fal sound generation timed out or returned invalid audio. Check fal history before retrying.");
        }
    }

    private static async Task<byte[]> Read(HttpClient client, HttpRequestMessage request, int limit, CancellationToken token)
    {
        using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        if (!response.IsSuccessStatusCode)
        {
            throw new SwarmUserErrorException($"fal sound request failed (HTTP {(int)response.StatusCode}). Check fal history before retrying.");
        }
        if (response.Content.Headers.ContentLength > limit)
        {
            throw new SwarmUserErrorException("fal response exceeds the audio size limit.");
        }
        await using Stream source = await response.Content.ReadAsStreamAsync(token);
        using MemoryStream data = new();
        byte[] buffer = new byte[16384];
        int count;
        while ((count = await source.ReadAsync(buffer, token)) != 0)
        {
            if (data.Length + count > limit)
            {
                throw new SwarmUserErrorException("fal response exceeds the audio size limit.");
            }
            data.Write(buffer, 0, count);
        }
        return data.ToArray();
    }
}
