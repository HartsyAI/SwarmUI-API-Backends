using System.Net;
using Hartsy.Extensions.APIBackends.Backends;
using Hartsy.Extensions.APIBackends.WebAPI;
using Newtonsoft.Json.Linq;
using SwarmUI.Core;
using SwarmUI.Utils;
using Xunit;

namespace Hartsy.Extensions.APIBackends.Tests;

public sealed partial class BackendTests
{
    [Fact]
    public async Task LyriaRequiresBothPermissionsAndAnExplicitlyEnabledOfficialBackend()
    {
        await using Pilot pilot = new();
        pilot.Api.Settings.EnableGoogle = true;
        await pilot.Api.Init();
        var user = Program.Sessions.GetUser("lyria-editor");
        var session = user.GetGenericSession();
        user.CalculatedRole.Data.PermissionFlags = ["use_google_api", "use_api_cloud_audio"];
        async Task<bool> Visible() => (bool)(await APIBackendsAPI.APIBackendsListModelCapabilities(session))["lyria"];
        Assert.False(await Visible());
        pilot.Api.Settings.EnableLyria = true;
        Assert.True(await Visible());
        Assert.Contains("key", (string)(await APIBackendsAPI.APIBackendsLyriaEdit(session, new JObject()))["error"]);
        user.CalculatedRole.Data.PermissionFlags = ["use_api_cloud_audio"];
        Assert.False(await Visible());
        user.CalculatedRole.Data.PermissionFlags = ["use_google_api"];
        Assert.False(await Visible());
        user.CalculatedRole.Data.PermissionFlags.Add("use_api_cloud_audio");
        pilot.Api.Settings.CustomBaseUrl = "https://example.org";
        Assert.False(await Visible());
        pilot.Api.Settings.CustomBaseUrl = "";
        pilot.Api.Settings.EnableGoogle = false;
        Assert.False(await Visible());
        pilot.Api.Settings.EnableGoogle = true;
        Assert.True(await Visible());
        Program.T2IModelSets.Remove("Audio");
        Assert.False(await Visible());
    }

    private static JObject Selection(string action = "section")
    {
        using MemoryStream wav = new();
        using BinaryWriter writer = new(wav);
        int size = 192000 * 4;
        writer.Write("RIFF"u8);
        writer.Write(size + 36);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)2);
        writer.Write(48000);
        writer.Write(192000);
        writer.Write((short)4);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(size);
        writer.Write(new byte[size]);
        return new JObject
        {
            ["action"] = action,
            ["instrumental"] = true,
            ["instruction"] = "Test only",
            ["seconds"] = 3,
            ["start"] = 1,
            ["end"] = 4,
            ["audio"] = Convert.ToBase64String(wav.ToArray()),
            ["approval"] = $"pay-lyria-{action}:{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}:{Guid.NewGuid():N}"
        };
    }

    private sealed class OfflineGoogle : HttpMessageHandler
    {
        internal readonly List<(string Key, JArray Parts)> Calls = [];
        internal bool Invalid;
        internal HttpStatusCode Status = HttpStatusCode.OK;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/lyria-4:generateContent", request.RequestUri.AbsoluteUri);
            JObject body = JObject.Parse(await request.Content.ReadAsStringAsync(token));
            JArray parts = (JArray)body["contents"][0]["parts"];
            Calls.Add((request.Headers.GetValues("x-goog-api-key").Single(), parts));
            Assert.Single(body.Properties());
            Assert.Equal(2, parts.Count);
            // 48 kHz stereo silent MPEG-1 Layer III frames at 192 kbps.
            byte[] bytes = new byte[576 * 200];
            for (int frame = 0; frame < bytes.Length; frame += 576)
            {
                bytes[frame] = 255;
                bytes[frame + 1] = 251;
                bytes[frame + 2] = 180;
                bytes[frame + 3] = 100;
            }
            JObject audio = new()
            {
                ["inlineData"] = new JObject { ["mimeType"] = "audio/mpeg", ["data"] = Convert.ToBase64String(Invalid ? bytes[..8] : bytes) },
                ["thoughtSignature"] = "editing-state"
            };
            JObject content = new() { ["parts"] = new JArray(new JObject { ["text"] = "header" }, audio) };
            JObject response = new() { ["candidates"] = new JArray(new JObject { ["content"] = content }) };
            return new HttpResponseMessage(Status) { Content = new StringContent(response.ToString()) };
        }
    }

    [Fact]
    public async Task LyriaKeepsSignedTakeAndRejectsAnApprovalReplay()
    {
        OfflineGoogle mock = new();
        using HttpClient client = new(mock);
        JObject input = Selection();
        JObject result = await LyriaEdit.Submit(input, "one", "key1", client, default);
        Assert.Equal("audio/wav", (string)mock.Calls.Single().Parts[0]["inlineData"]["mimeType"]);
        Assert.Contains("0:01 to 0:04", (string)mock.Calls[0].Parts[1]["text"]);
        await Assert.ThrowsAsync<SwarmUserErrorException>(() => LyriaEdit.Submit(input, "one", "key1", client, default));
        Assert.Single(mock.Calls);
        JObject next = Selection("prepend");
        next["signature"] = result["signature"];
        next["audio"] = result["audio"];
        await LyriaEdit.Submit(next, "one", "key1", client, default);
        Assert.Equal("editing-state", (string)mock.Calls[1].Parts[0]["thoughtSignature"]);
        Assert.Equal((string)result["audio"], (string)mock.Calls[1].Parts[0]["inlineData"]["data"]);
        Assert.Contains("Prepend", (string)mock.Calls[1].Parts[1]["text"]);
        await LyriaEdit.Submit(input, "two", "key2", client, default);
        Assert.Equal(new[] { "key1", "key1", "key2" }, mock.Calls.Select(c => c.Key));
    }

    [Theory]
    [InlineData("extend")]
    [InlineData("isolate")]
    [InlineData("remove")]
    [InlineData("swap")]
    [InlineData("add")]
    public async Task LyriaSubmitsOneAction(string action)
    {
        OfflineGoogle mock = new();
        using HttpClient client = new(mock);
        await LyriaEdit.Submit(Selection(action), "user", "key", client, default);
        Assert.Contains(action, (string)mock.Calls.Single().Parts[1]["text"], StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("end", 5)]
    [InlineData("start", 4)]
    [InlineData("start", -1)]
    [InlineData("instrumental", false)]
    [InlineData("instruction", " ")]
    [InlineData("approval", "missing")]
    [InlineData("action", "unsupported")]
    [InlineData("audio", "AA==")]
    public async Task LyriaRejectsInvalidInputBeforeSending(string field, object value)
    {
        OfflineGoogle mock = new();
        using HttpClient client = new(mock);
        JObject input = Selection();
        input[field] = JToken.FromObject(value);
        await Assert.ThrowsAsync<SwarmUserErrorException>(() => LyriaEdit.Submit(input, "one", "test", client, default));
        Assert.Empty(mock.Calls);
    }

    [Fact]
    public async Task LyriaDoesNotResubmitAfterAProviderFailure()
    {
        OfflineGoogle mock = new() { Status = HttpStatusCode.TooManyRequests };
        using HttpClient client = new(mock);
        JObject input = Selection();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => LyriaEdit.Submit(input, "one", "test", client, new CancellationToken(true)));
        Assert.Empty(mock.Calls);
        await Assert.ThrowsAsync<SwarmUserErrorException>(() => LyriaEdit.Submit(input, "one", "test", client, default));
        mock.Status = HttpStatusCode.OK;
        await Assert.ThrowsAsync<SwarmUserErrorException>(() => LyriaEdit.Submit(input, "one", "test", client, default));
        Assert.Single(mock.Calls);
        mock.Invalid = true;
        await Assert.ThrowsAnyAsync<Exception>(() => LyriaEdit.Submit(Selection(), "one", "test", client, default));
        Assert.Equal(2, mock.Calls.Count);
    }
}
