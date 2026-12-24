using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using SwarmUI.Accounts;
using SwarmUI.Core;
using Hartsy.Extensions.APIBackends.Backends;
using SwarmUI.WebAPI;
using SwarmUI.Utils;
using Hartsy.Extensions.APIBackends.Models;

namespace Hartsy.Extensions.APIBackends.WebAPI;

/// <summary>Serves the declared model capabilities to the browser, so parameter visibility is driven by
/// the same data the request builders use instead of by model-name pattern matching in JavaScript.</summary>
public static class APIBackendsAPI
{
    public static void Register()
    {
        API.RegisterAPICall(APIBackendsListModelCapabilities, false, APIBackendsPermissions.PermViewCapabilities);
        API.RegisterAPICall(APIBackendsFalAssets, false, APIBackendsPermissions.PermUseFal);
    }

    /// <summary>One confirmed Seed3D or Tatami request with the caller's key on the official fal endpoint.</summary>
    public static async Task<JObject> APIBackendsFalAssets(Session session, JObject raw)
    {
        if (!session.User.HasPermission(APIBackendsPermissions.PermUseFal)
            || !Program.Backends.RunningBackendsOfType<DynamicAPIBackend>().Any(b => b.IsEnabled && b.Settings.EnableFal
                && string.IsNullOrWhiteSpace(b.Settings.CustomBaseUrl)))
            return new JObject { ["error"] = "Enable fal with the official endpoint and grant fal access." };
        string key = session.User.GetGenericData("fal_api", "key")?.Trim();
        if (string.IsNullOrEmpty(key)) return new JObject { ["error"] = "Set your fal key in the User tab." };
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(session.SessInterrupt.Token, Program.GlobalProgramCancel);
        stop.CancelAfter(TimeSpan.FromMinutes(10));
        try
        {
            JObject files = await FalAssets.Generate(raw, session.User.UserID, key, FalAssets.Client, stop.Token);
            return new JObject { ["files"] = files };
        }
        catch (SwarmReadableErrorException ex)
        {
            return new JObject { ["error"] = ex.Message };
        }
        catch (Exception)
        {
            return new JObject { ["error"] = "Unable to retrieve the fal result. Check fal history before retrying." };
        }
    }

    public static async Task<JObject> APIBackendsListModelCapabilities(Session session)
    {
        bool includeAudio = Program.Backends.RunningBackendsOfType<DynamicAPIBackend>().Any(backend => backend.FalAudioEnabled);
        return await Task.FromResult(ModelCapabilities.BuildClientMap(includeAudio));
    }
}
