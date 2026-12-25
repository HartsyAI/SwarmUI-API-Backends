using System.Buffers.Binary;
using System.IO;
using System.Net.Http;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SwarmUI.Utils;

namespace Hartsy.Extensions.APIBackends.Backends;

/// <summary>One stateless edit. Only the selected PCM or a previous signed take goes to Google.</summary>
internal static class LyriaEdit
{
    private const string Endpoint = "https://generativelanguage.googleapis.com/v1beta/models/lyria-4:generateContent";
    private const int MaxBody = 19_000_000;
    internal static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10)
    }) { Timeout = TimeSpan.FromMinutes(6) };

    // Match the 48 kHz stereo PCM16 header produced by the selection control.
    private static double SelectionLength(byte[] wav)
    {
        int samples = wav.Length - 44;
        if (samples is < 3 * 192000 or > 70 * 192000 || samples % 4 != 0
            || !wav.AsSpan(0, 4).SequenceEqual("RIFF"u8)
            || BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(4)) != wav.Length - 8
            || !wav.AsSpan(8, 8).SequenceEqual("WAVEfmt "u8)
            || BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(16)) != 16
            || BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(20)) != 1
            || BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(22)) != 2
            || BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24)) != 48000
            || BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(28)) != 192000
            || BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(32)) != 4
            || BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(34)) != 16
            || !wav.AsSpan(36, 4).SequenceEqual("data"u8)
            || BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(40)) != samples)
            throw new SwarmUserErrorException("Choose 3 to 70 seconds of instrumental audio.");
        return samples / 192000d;
    }

    private static double TakeLength(byte[] bytes)
    {
        using MemoryStream stream = new(bytes, writable: false);
        ATL.Track track = new(stream);
        if (track.AudioFormat.ID != ATL.AudioData.AudioDataIOFactory.CID_MPEG || track.SampleRate != 48000
            || !double.IsFinite(track.DurationMs) || track.DurationMs is < 3000 or > 308000)
            throw new SwarmUserErrorException("Invalid Lyria MP3. Check billing before retrying.");
        return track.DurationMs / 1000;
    }

    private static string Instruction(JObject input, double duration)
    {
        string direction = ((string)input["instruction"])?.Trim();
        if (string.IsNullOrEmpty(direction) || direction.Length > 1000 || input["instrumental"]?.Type != JTokenType.Boolean
            || !(bool)input["instrumental"])
            throw new SwarmUserErrorException("Confirm instrumental audio and describe the edit in up to 1,000 characters.");
        string action = (string)input["action"];
        static string Stamp(int value) => FormattableString.Invariant($"{value / 60}:{value % 60:00}");
        if (action == "section" && input["start"]?.Type == JTokenType.Integer && input["end"]?.Type == JTokenType.Integer
            && (long)input["start"] >= 0 && (long)input["end"] <= duration + 0.001 && (long)input["end"] > (long)input["start"])
            return $"Regenerate only {Stamp((int)input["start"])} to {Stamp((int)input["end"])}. Keep the rest unchanged. Instrumental only. {direction}";
        if (action is "extend" or "prepend" && input["seconds"]?.Type == JTokenType.Integer
            && (long)input["seconds"] > 0 && duration + (long)input["seconds"] <= 307)
        {
            string side = action == "extend" ? "Extend the ending by" : "Prepend an intro before 0:00 lasting";
            return $"{side} {input["seconds"]} seconds. Preserve the existing audio. Instrumental only. {direction}";
        }
        if (action is "isolate" or "remove" or "add" or "swap")
            return $"On this timeline, {action} one instrumental stem. Keep the timing unchanged. Instrumental only. {direction}";
        throw new SwarmUserErrorException("Check the edit range. The result must fit within 307 seconds.");
    }

    internal static async Task<JObject> Submit(JObject input, string user, string key, HttpClient client, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (input["audio"]?.Type != JTokenType.String || ((string)input["audio"]).Length is 0 or > MaxBody
            || (input["signature"] is JToken signature && (signature.Type != JTokenType.String || ((string)signature).Length is 0 or > 8_000_000)))
            throw new SwarmUserErrorException("Choose a valid instrumental selection or previous take.");
        string data = (string)input["audio"];
        string state = (string)input["signature"];
        if (data.Length + (state?.Length ?? 0) > MaxBody)
            throw new SwarmUserErrorException("This take is too large for inline editing.");
        byte[] bytes = Convert.FromBase64String(data);
        double duration = state is null ? SelectionLength(bytes) : TakeLength(bytes);
        JObject part = new() { ["inlineData"] = new JObject { ["mimeType"] = state is null ? "audio/wav" : "audio/mpeg", ["data"] = data } };
        if (state is not null) part["thoughtSignature"] = state;
        JObject content = new() { ["parts"] = new JArray(part, new JObject { ["text"] = Instruction(input, duration) }) };
        JObject body = new() { ["contents"] = new JArray(content) };
        string json = body.ToString(Formatting.None);
        if (Encoding.UTF8.GetByteCount(json) > 20_000_000)
            throw new SwarmUserErrorException("This edit is too large for inline audio.");
        using HttpRequestMessage request = new(HttpMethod.Post, Endpoint) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        DynamicAPIBackend.AddAuthHeader(request, "google_api", key);
        token.ThrowIfCancellationRequested();
        PaidRequest.Consume(user, (string)input["approval"], "pay-lyria-" + (string)input["action"]);
        byte[] payload = await PaidRequest.Read(client, request, 22_000_000, token);
        JObject result = JObject.Parse(Encoding.UTF8.GetString(payload));
        if (result["promptFeedback"]?["blockReason"] is not null)
            throw new SwarmUserErrorException("Google declined this input. Use an instrumental without speech, singing or humming.");
        JArray parts = result["candidates"]?[0]?["content"]?["parts"] as JArray;
        JObject audio = parts?.OfType<JObject>().FirstOrDefault(p => (string)p["inlineData"]?["mimeType"] is "audio/mpeg" or "audio/mp3");
        if (audio?["inlineData"]?["data"]?.Type != JTokenType.String)
            throw new SwarmUserErrorException("No MP3 came back. Check Google billing before retrying.");
        string output = (string)audio["inlineData"]["data"];
        double seconds = TakeLength(Convert.FromBase64String(output));
        token.ThrowIfCancellationRequested();
        return new JObject { ["audio"] = output, ["seconds"] = seconds, ["signature"] = (string)audio["thoughtSignature"] };
    }
}
