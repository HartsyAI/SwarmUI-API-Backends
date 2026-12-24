using System.Net;
using Hartsy.Extensions.APIBackends.Backends;
using Hartsy.Extensions.APIBackends.Models;
using Newtonsoft.Json.Linq;
using SwarmUI.Core;
using SwarmUI.Media;
using SwarmUI.Text2Image;
using SwarmUI.Utils;
using Xunit;

namespace Hartsy.Extensions.APIBackends.Tests;

public sealed partial class BackendTests
{
    private const string Sound = "API Models/Fal/Audio/Sound Effects/elevenlabs-v3";

    private const string Music = "API Models/Fal/Audio/Music/elevenlabs-v2";
    private const string Speech = "API Models/Fal/Audio/Speech/eleven-v4";

    private sealed class OfflineFal : HttpMessageHandler
    {
        internal readonly List<HttpMethod> Calls = [];
        internal string Endpoint = "elevenlabs/sound-effects/v3";
        internal JObject Body;
        internal JObject Result;
        internal HttpStatusCode Status = HttpStatusCode.OK;
        internal string Location = "https://v3.fal.media/files/example.mp3";
        internal byte[] Media = SilentMp3();
        internal bool Cancel;

        internal static byte[] SilentMp3(int frames = 40)
        {
            // Silent MPEG-1 Layer III frames, 128 kbps and 44.1 kHz.
            byte[] bytes = new byte[417 * frames];
            for (int i = 0; i < bytes.Length; i += 417)
            {
                bytes[i] = 255;
                bytes[i + 1] = 251;
                bytes[i + 2] = 144;
                bytes[i + 3] = 100;
            }
            return bytes;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls.Add(request.Method);
            if (Cancel)
            {
                throw new TaskCanceledException("secret");
            }
            if (request.Method == HttpMethod.Post)
            {
                Assert.Equal("https://fal.run/" + Endpoint, request.RequestUri.AbsoluteUri);
                Assert.Equal("Key dummy", request.Headers.GetValues("Authorization").Single());
                Body = JObject.Parse(await request.Content.ReadAsStringAsync(token));
                return new(Status) { Content = new StringContent((Result ?? new JObject { ["audio"] = new JObject { ["url"] = Location } }).ToString()) };
            }
            Assert.False(request.Headers.Contains("Authorization"));
            Assert.Equal(Location, request.RequestUri.AbsoluteUri);
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(Media) };
        }
    }

    private sealed class Pilot : IAsyncDisposable
    {
        private readonly AudioLab.AudioLab extension = new();
        internal readonly DynamicAPIBackend Api = Backend();
        internal readonly OfflineFal Handler = new();

        internal Pilot()
        {
            Program.Extensions.Extensions.Add(extension);
            Program.Backends.BackendTypes["audio-backend"] = Program.Backends.BackendTypes["dynamic_api_backend"];
            Program.T2IModelSets["Audio"] = new();
            Api.Settings.EnableFalAudio = true;
            Api.AudioClient = new HttpClient(Handler);
            Program.Backends.AllBackends[1] = Api.AbstractBackendData;
        }

        public async ValueTask DisposeAsync()
        {
            await Api.Shutdown();
            Api.AudioClient.Dispose();
            Program.Backends.AllBackends.Clear();
            Program.Extensions.Extensions.Remove(extension);
            Program.Backends.BackendTypes.Remove("audio-backend");
            Program.T2IModelSets.Remove("Audio");
        }
    }

    private static T2IParamInput Approved(string model = Sound)
    {
        T2IParamInput input = Request("composer", model, "dummy");
        input.SourceSession.User.CalculatedRole.Data.PermissionFlags.Add("use_api_cloud_audio");
        input.Set(T2IParamTypes.Prompt, "surf breaking");
        string approval = "pay-fal";
        if (model == Music)
        {
            input.Set(FalAudio.MusicSeconds, 15);
            approval = "pay-fal-music";
        }
        else if (model == Speech)
        {
            input.Set(FalAudio.Voice, "Aria");
            approval = "pay-fal-speech";
        }
        else
        {
            input.Set(FalAudio.Duration, 1d);
        }
        input.Set(FalAudio.Approval, $"{approval}:{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}:{Guid.NewGuid():N}");
        return input;
    }

    [Fact]
    public async Task OnlyAnAudioBackendAdvertisesThePilotAndRefreshPreservesOtherInstances()
    {
        await using Pilot pilot = new();
        DynamicAPIBackend api = pilot.Api;
        api.Settings.EnableFalAudio = false;
        api.Settings.EnableFal = true;
        await api.Init();
        Assert.DoesNotContain(Sound, api.Models["Stable-Diffusion"]);
        Assert.Null(ModelCapabilities.BuildClientMap(false)["models"][Sound]);
        api.Settings.EnableFalAudio = true;
        api.Settings.EnableFal = false;
        await api.Init();
        Assert.Contains("api_fal_music", api.SupportedFeatures);
        Assert.Equal(new[] { Music, Sound, Speech }, api.Models["Stable-Diffusion"].Order());
        Assert.Contains("api_fal_speech", api.SupportedFeatures);
        Assert.Contains("api_fal_sfx", api.SupportedFeatures);
        Assert.Equal("api_cloud_audio", Program.MainSDModels.Models[Sound].ModelClass.ID);
        Assert.Equal("audio", (string)ModelCapabilities.BuildClientMap(true)["models"][Sound]["modality"]);
        DynamicAPIBackend second = Backend();
        second.Settings.EnableFalAudio = true;
        Program.Backends.AllBackends[2] = second.AbstractBackendData;
        await second.Init();
        await api.Shutdown();
        Assert.True(Program.MainSDModels.Models.ContainsKey(Sound));
        Program.MainSDModels.Models.Clear();
        Program.ModelRefreshEvent.Invoke();
        Assert.True(Program.MainSDModels.Models.ContainsKey(Sound));
        await second.Shutdown();
        Assert.False(Program.MainSDModels.Models.ContainsKey(Sound));
    }

    [Fact]
    public async Task OnePaidActionReturnsOneNativeAudioFileAndCannotBeReplayed()
    {
        await using Pilot pilot = new();
        await pilot.Api.Init();
        T2IParamInput input = Approved();
        T2IEngine.PreGenerateEvent(new(input));
        Assert.Contains("api_fal_sfx", input.RequiredFlags);
        List<object> output = [];
        await pilot.Api.GenerateLive(input, "0", output.Add);
        AudioFile file = Assert.Single(output.OfType<AudioFile>());
        Assert.Same(MediaType.AudioMp3, file.Type);
        Assert.Equal(pilot.Handler.Media, file.RawData);
        Assert.Equal(new[] { "duration_seconds", "output_format", "text" }, pilot.Handler.Body.Properties().Select(p => p.Name).Order());
        Assert.Equal("surf breaking", (string)pilot.Handler.Body["text"]);
        Assert.Equal(1, (double)pilot.Handler.Body["duration_seconds"]);
        Assert.Equal("mp3_44100_128", (string)pilot.Handler.Body["output_format"]);
        await Assert.ThrowsAsync<SwarmUserErrorException>(() => pilot.Api.GenerateLive(input.Clone(), "1", output.Add));
        Assert.Equal(new[] { HttpMethod.Post, HttpMethod.Get }, pilot.Handler.Calls);
    }

    [Fact]
    public async Task SpeechOnlySendsTextVoiceAndOutputFormat()
    {
        await using Pilot pilot = new();
        await pilot.Api.Init();
        pilot.Handler.Endpoint = "elevenlabs/tts/eleven-v4";
        T2IParamInput input = Approved(Speech);
        T2IEngine.PreGenerateEvent(new(input));
        Assert.Contains("api_fal_speech", input.RequiredFlags);
        Assert.DoesNotContain("api_fal_sfx", input.RequiredFlags);
        List<object> output = [];
        await pilot.Api.GenerateLive(input, "0", output.Add);
        Assert.Equal(pilot.Handler.Media, Assert.Single(output.OfType<AudioFile>()).RawData);
        Assert.Equal(new[] { "output_format", "text", "voice" }, pilot.Handler.Body.Properties().Select(p => p.Name).Order());
        Assert.Equal("Aria", (string)pilot.Handler.Body["voice"]);
        Assert.Equal("surf breaking", (string)pilot.Handler.Body["text"]);
        Assert.Equal("mp3_44100_128", (string)pilot.Handler.Body["output_format"]);
        await Assert.ThrowsAsync<SwarmUserErrorException>(() => pilot.Api.GenerateLive(input.Clone(), "1", output.Add));
        Assert.Equal(new[] { HttpMethod.Post, HttpMethod.Get }, pilot.Handler.Calls);
    }

    [Fact]
    public async Task SpeechRequiresPresetVoiceShortTextAndItsOwnApproval()
    {
        await using Pilot pilot = new();
        await pilot.Api.Init();
        foreach (Action<T2IParamInput> change in new Action<T2IParamInput>[] {
            i => i.Remove(FalAudio.Voice.Type),
            i => i.Set(FalAudio.Voice, "custom-voice-id"),
            i => i.Set(T2IParamTypes.Prompt, " "),
            i => i.Set(T2IParamTypes.Prompt, new string('a', 1001)),
            i => i.Set(FalAudio.Duration, 1d),
            i => i.Set(FalAudio.Approval, Approved().Get(FalAudio.Approval))
        })
        {
            T2IParamInput input = Approved(Speech);
            change(input);
            await Assert.ThrowsAsync<SwarmUserErrorException>(() => pilot.Api.GenerateLive(input, "0", _ => {}));
        }
        Assert.Empty(pilot.Handler.Calls);
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(60, true)]
    public async Task MusicSendsMillisecondsAndInstrumentalMode(int seconds, bool instrumental)
    {
        await using Pilot pilot = new();
        await pilot.Api.Init();
        pilot.Handler.Endpoint = "elevenlabs/music/v2";
        // Each MPEG-1 Layer III frame carries 1,152 samples.
        pilot.Handler.Media = OfflineFal.SilentMp3(seconds * 44100 / 1152);
        if (instrumental)
        {
            pilot.Handler.Location = "https://storage.googleapis.com/falserverless/music.mp3";
        }
        T2IParamInput input = Approved(Music);
        input.Set(FalAudio.MusicSeconds, seconds);
        if (instrumental)
        {
            input.Set(FalAudio.Instrumental, true);
        }
        T2IEngine.PreGenerateEvent(new(input));
        Assert.Contains("api_fal_music", input.RequiredFlags);
        List<object> output = [];
        await pilot.Api.GenerateLive(input, "0", output.Add);
        Assert.Equal(pilot.Handler.Media, Assert.Single(output.OfType<AudioFile>()).RawData);
        Assert.Equal(new[] { "force_instrumental", "music_length_ms", "output_format", "prompt" },
            pilot.Handler.Body.Properties().Select(p => p.Name).Order());
        Assert.Equal(seconds * 1000, (int)pilot.Handler.Body["music_length_ms"]);
        Assert.Equal(instrumental, (bool)pilot.Handler.Body["force_instrumental"]);
        Assert.Equal("surf breaking", (string)pilot.Handler.Body["prompt"]);
        Assert.Equal("mp3_44100_128", (string)pilot.Handler.Body["output_format"]);
        await Assert.ThrowsAsync<SwarmUserErrorException>(() => pilot.Api.GenerateLive(input.Clone(), "1", output.Add));
        Assert.Equal(new[] { HttpMethod.Post, HttpMethod.Get }, pilot.Handler.Calls);
    }

    [Fact]
    public async Task RejectMusicLongerThanTheDurationLimit()
    {
        await using Pilot pilot = new();
        await pilot.Api.Init();
        pilot.Handler.Endpoint = "elevenlabs/music/v2";
        pilot.Handler.Media = OfflineFal.SilentMp3(65 * 44100 / 1152);
        List<object> output = [];
        await Assert.ThrowsAsync<SwarmUserErrorException>(() => pilot.Api.GenerateLive(Approved(Music), "0", output.Add));
        Assert.Empty(output.OfType<AudioFile>());
        Assert.Equal(new[] { HttpMethod.Post, HttpMethod.Get }, pilot.Handler.Calls);
    }

    [Fact]
    public async Task MusicChecksDurationPromptAndApprovalBeforeSubmitting()
    {
        await using Pilot pilot = new();
        await pilot.Api.Init();
        foreach (Action<T2IParamInput> change in new Action<T2IParamInput>[] {
            i => i.Remove(FalAudio.MusicSeconds.Type),
            i => i.Set(FalAudio.MusicSeconds, 2),
            i => i.Set(FalAudio.MusicSeconds, 61),
            i => i.Set(T2IParamTypes.Prompt, new string('a', 1001)),
            i => i.Set(FalAudio.Voice, "Aria"),
            i => i.Set(FalAudio.Duration, 3d),
            i => i.Set(FalAudio.Approval, Approved(Speech).Get(FalAudio.Approval))
        })
        {
            T2IParamInput input = Approved(Music);
            change(input);
            await Assert.ThrowsAsync<SwarmUserErrorException>(() => pilot.Api.GenerateLive(input, "0", _ => {}));
        }
        Assert.Empty(pilot.Handler.Calls);
    }

    [Theory]
    [InlineData(Music, "https://storage.googleapis.com/falserverless-other/file.mp3")]
    [InlineData(Music, "https://storage.googleapis.com/falserverless/../other/file.mp3")]
    [InlineData(Music, "https://storage.googleapis.com.example.org/falserverless/file.mp3")]
    [InlineData(Sound, "https://storage.googleapis.com/falserverless/file.mp3")]
    public async Task OnlyMusicCanUseTheFalStorageBucket(string model, string url)
    {
        await using Pilot pilot = new();
        await pilot.Api.Init();
        if (model == Music)
        {
            pilot.Handler.Endpoint = "elevenlabs/music/v2";
        }
        pilot.Handler.Location = url;
        await Assert.ThrowsAsync<SwarmUserErrorException>(() => pilot.Api.GenerateLive(Approved(model), "0", _ => {}));
        Assert.Equal(HttpMethod.Post, Assert.Single(pilot.Handler.Calls));
    }

    [Fact]
    public async Task RejectedRequestsNeverSend()
    {
        await using Pilot pilot = new();
        await pilot.Api.Init();
        foreach (Action<T2IParamInput> change in new Action<T2IParamInput>[] {
            i => i.Remove(FalAudio.Approval.Type),
            i => i.Set(FalAudio.Approval, $"pay-fal:1:{Guid.NewGuid():N}"),
            i => i.Set(T2IParamTypes.Prompt, new string('a',451)),
            i => i.Set(T2IParamTypes.Images, 2),
            i => i.Set(T2IParamTypes.BatchSize, 2),
            i => i.Set(T2IParamTypes.DoNotSave, true),
            i => i.Set(FalAudio.Duration, double.NaN),
            i => i.Set(FalAudio.Duration, 31d),
            i => i.Set(FalAudio.Duration, 0.1d),
            i => i.SourceSession.User.CalculatedRole.Data.PermissionFlags.Remove("use_fal_api"),
            i => i.SourceSession.User.CalculatedRole.Data.PermissionFlags.Remove("use_api_cloud_audio"),
            i => i.SourceSession.User.DeleteGenericData("fal_api", "key")
        })
        {
            T2IParamInput input = Approved();
            change(input);
            await Assert.ThrowsAsync<SwarmUserErrorException>(() => pilot.Api.GenerateLive(input, "0", _ => {}));
        }
        await Assert.ThrowsAsync<SwarmUserErrorException>(() => pilot.Api.Generate(Approved()));
        pilot.Api.Settings.CustomBaseUrl = "https://example.org";
        await Assert.ThrowsAsync<SwarmUserErrorException>(() => pilot.Api.GenerateLive(Approved(), "0", _ => {}));
        pilot.Api.Settings.CustomBaseUrl = "";
        pilot.Api.Settings.EnableFalAudio = false;
        await Assert.ThrowsAsync<SwarmUserErrorException>(() => pilot.Api.GenerateLive(Approved(), "0", _ => {}));
        Assert.Empty(pilot.Handler.Calls);
    }

    [Theory]
    [InlineData("401")]
    [InlineData("429")]
    [InlineData("500")]
    [InlineData("302")]
    [InlineData("timeout")]
    [InlineData("missing")]
    [InlineData("host")]
    [InlineData("oversize")]
    [InlineData("corrupt")]
    public async Task FailureDoesNotResubmitOrPublish(string mode)
    {
        await using Pilot pilot = new();
        await pilot.Api.Init();
        OfflineFal handler = pilot.Handler;
        switch (mode)
        {
            case "missing": handler.Location = null; break;
            case "timeout": handler.Cancel = true; break;
            case "host": handler.Location = "https://fal.media.example.org/secret"; break;
            case "oversize": handler.Media = new byte[2 * 1024 * 1024 + 1]; break;
            case "corrupt": handler.Media = "secret"u8.ToArray(); break;
            default: handler.Status = (HttpStatusCode)int.Parse(mode); break;
        }
        List<object> output = [];
        Exception error = await Assert.ThrowsAsync<SwarmUserErrorException>(() => pilot.Api.GenerateLive(Approved(), "0", output.Add));
        Assert.DoesNotContain("secret", error.Message);
        Assert.Empty(output.OfType<MediaFile>());
        Assert.Single(handler.Calls.Where(method => method == HttpMethod.Post));
        Assert.Equal(mode is "oversize" or "corrupt" ? 2 : 1, handler.Calls.Count);
    }

    [Fact]
    public async Task StaleConfigurationAndRemovedExtensionMakeAudioUnavailable()
    {
        await using Pilot pilot = new();
        await pilot.Api.Init();
        Program.T2IModelSets.Remove("Audio");
        await Assert.ThrowsAsync<SwarmUserErrorException>(() => pilot.Api.GenerateLive(Approved(), "0", _ => {}));
        await pilot.Api.Init();
        Assert.False(Program.MainSDModels.Models.ContainsKey(Sound));
        Assert.DoesNotContain("api_fal_sfx", pilot.Api.SupportedFeatures);
        Assert.Empty(pilot.Handler.Calls);
    }

    [Fact]
    public async Task CancelledJobsAndUnconfirmedPreviewsDoNotReachTheTransport()
    {
        await using Pilot pilot = new();
        await pilot.Api.Init();
        T2IParamInput input = Approved();
        input.InterruptToken = new CancellationToken(canceled: true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pilot.Api.GenerateLive(input, "0", _ => {}));
        input = Approved();
        input.Remove(FalAudio.Approval.Type);
        Assert.Throws<SwarmUserErrorException>(() => T2IEngine.PreGenerateEvent(new(input)));
        Assert.Empty(pilot.Handler.Calls);
    }

    [Fact]
    public async Task ConcurrentCopiesOfOneApprovalSubmitOnce()
    {
        await using Pilot pilot = new();
        await pilot.Api.Init();
        T2IParamInput input = Approved();
        async Task<bool> Submit(T2IParamInput copy)
        {
            try
            {
                await pilot.Api.GenerateLive(copy, "0", _ => {});
                return true;
            }
            catch (SwarmUserErrorException error) when (error.Message.Contains("already submitted"))
            {
                return false;
            }
        }
        T2IParamInput second = input.Clone();
        bool[] success = await Task.WhenAll(Task.Run(() => Submit(input)), Task.Run(() => Submit(second)));
        Assert.Single(success.Where(result => result));
        Assert.Equal(new[] { HttpMethod.Post, HttpMethod.Get }, pilot.Handler.Calls);
    }
}
