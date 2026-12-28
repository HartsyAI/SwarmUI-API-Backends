using SwarmUI.Text2Image;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Hartsy.Extensions.APIBackends.Models;

public class APIProviderMetadata
{
    public Dictionary<string, T2IModel> Models { get; set; }

    public RequestConfig RequestConfig { get; set; }
}

public class RequestConfig
{
    public string BaseUrl { get; set; }

    public Func<T2IParamInput, JObject> BuildRequest { get; set; }

    /// <summary>Function to process the API response into one byte array per returned image.</summary>
    public Func<JObject, Uri, string, CancellationToken, Task<byte[][]>> ProcessResponse { get; set; }
}
