using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using SwarmUI.Accounts;
using SwarmUI.Core;
using Hartsy.Extensions.APIBackends.Backends;
using SwarmUI.WebAPI;
using Hartsy.Extensions.APIBackends.Models;

namespace Hartsy.Extensions.APIBackends.WebAPI;

/// <summary>Serves the declared model capabilities to the browser, so parameter visibility is driven by
/// the same data the request builders use instead of by model-name pattern matching in JavaScript.</summary>
public static class APIBackendsAPI
{
    public static void Register()
    {
        API.RegisterAPICall(APIBackendsListModelCapabilities, false, APIBackendsPermissions.PermViewCapabilities);
    }

    public static async Task<JObject> APIBackendsListModelCapabilities(Session session)
    {
        bool includeAudio = Program.Backends.RunningBackendsOfType<DynamicAPIBackend>().Any(backend => backend.FalAudioEnabled);
        return await Task.FromResult(ModelCapabilities.BuildClientMap(includeAudio));
    }
}
