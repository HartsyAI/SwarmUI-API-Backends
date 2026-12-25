using System.Net.Http;
using Newtonsoft.Json.Linq;
using SwarmUI.Utils;

namespace Hartsy.Extensions.APIBackends.Backends;

/// <summary>Mesh files and original-depth material maps bypass Swarm's image conversion and gallery.</summary>
internal static class FalAssets
{
    internal static readonly HttpClient Client = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = TimeSpan.FromMinutes(10)
    };

    private static readonly string[] Maps = ["basecolor", "normal", "height", "roughness", "ambient_occlusion"];

    internal static (string Path, JObject Body) Build(JObject input)
    {
        string action = (string)input["action"];
        string path = action switch
        {
            "shape" => "bytedance/seed3d/v3",
            "texture" => "bytedance/seed3d/v3/texture",
            "material" => "comfy-org/tatami/image-to-material",
            _ => throw new SwarmUserErrorException("Choose a fal 3D or material action.")
        };
        JObject body = new() { ["image_url"] = Source(input, "image_url") };
        if (action == "material")
        {
            body["enable_seamless_tiling"] = input.Value<bool?>("tile") ?? true;
            return (path, body);
        }
        body["output_format"] = "glb";
        foreach (string side in new[] { "left", "right", "back", "top", "bottom" })
        {
            string field = side + "_image_url";
            if (!string.IsNullOrWhiteSpace((string)input[field])) body[field] = Source(input, field);
        }
        if (action == "texture")
        {
            body["mesh_url"] = Source(input, "mesh_url");
            body["preserve_uv"] = input.Value<bool?>("preserve_uv") ?? false;
        }
        else
        {
            string quality = (string)input["geometry_quality"] ?? "medium";
            if (quality is not ("low" or "medium" or "high" or "xhigh" or "ultra"))
                throw new SwarmUserErrorException("Unsupported Seed3D geometry quality.");
            body["geometry_quality"] = quality;
            body["texture"] = input.Value<bool?>("texture") ?? true;
            if (!(bool)body["texture"]) return (path, body);
        }
        string resolution = (string)input["texture_resolution"] ?? "4k";
        if (resolution is not ("4k" or "8k")) throw new SwarmUserErrorException("Choose 4K or 8K textures.");
        body["texture_resolution"] = resolution;
        return (path, body);
    }

    private static string Source(JObject input, string field)
    {
        string url = ((string)input[field])?.Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri) || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length != 0 || url.Length > 8192)
            throw new SwarmUserErrorException($"Supply a public HTTPS URL for {field}.");
        return url;
    }

    private static string Media(JToken file)
    {
        string url = (string)file?["url"];
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri) || uri.Scheme != Uri.UriSchemeHttps
            || !uri.IsDefaultPort || uri.UserInfo.Length != 0
            || !(uri.IdnHost == "fal.media" || uri.IdnHost.EndsWith(".fal.media", StringComparison.Ordinal)))
            throw new SwarmUserErrorException("Invalid fal file location. Check fal history before retrying.");
        return url;
    }

    internal static JObject Files(JObject result, bool material)
    {
        if (!material) return new JObject { ["glb"] = Media(result["model_mesh"]) };
        JObject files = [];
        if (result["images"] is JArray images)
        {
            foreach (JToken map in images)
            {
                string type = (string)map["map_type"];
                if (Maps.Contains(type)) files[type] = Media(map);
            }
        }
        if (files.Count != Maps.Length)
            throw new SwarmUserErrorException("Incomplete Tatami map set. Check fal history before retrying.");
        return files;
    }

    internal static async Task<JObject> Generate(JObject input, string user, string key, HttpClient client, CancellationToken cancel)
    {
        (string path, JObject body) = Build(input);
        using HttpRequestMessage request = new(HttpMethod.Post, $"https://fal.run/{path}")
        {
            Content = new StringContent(body.ToString(), Encoding.UTF8, "application/json")
        };
        DynamicAPIBackend.AddAuthHeader(request, "fal_api", key);
        cancel.ThrowIfCancellationRequested();
        PaidRequest.Consume(user, (string)input["approval"], "pay-fal-" + (string)input["action"]);
        byte[] json = await PaidRequest.Read(client, request, 128 * 1024, cancel);
        return Files(JObject.Parse(Encoding.UTF8.GetString(json)), (string)input["action"] == "material");
    }
}
