using SwarmUI.Text2Image;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Hartsy.Extensions.APIBackends.Models;

public interface IParameterHandler
{
    object GetValue(T2IParamInput input);
}

public class ParameterHandler<T>(T2IRegisteredParam<T> param) : IParameterHandler
{
    private readonly T2IRegisteredParam<T> _param = param;

    public object GetValue(T2IParamInput input)
    {
        return input.Get(_param);
    }
}

public class APIProviderMetadata
{
    public string Name { get; set; }

    public Dictionary<string, T2IModel> Models { get; set; }

    public Dictionary<string, Dictionary<string, IParameterHandler>> ModelParameters { get; private set; } = new Dictionary<string, Dictionary<string, IParameterHandler>>();

    public RequestConfig RequestConfig { get; set; }

    public Dictionary<string, IParameterHandler> GetParametersForModel(string modelName)
    {
        if (!ModelParameters.TryGetValue(modelName, out Dictionary<string, IParameterHandler> parameters))
        {
            parameters = new Dictionary<string, IParameterHandler>();
            ModelParameters[modelName] = parameters;
        }
        return parameters;
    }

    public void AddParameterToModel<T>(string modelName, string paramName, T2IRegisteredParam<T> param)
    {
        Dictionary<string, IParameterHandler> parameters = GetParametersForModel(modelName);
        parameters[paramName] = new ParameterHandler<T>(param);
    }
}

public class RequestConfig
{
    public string BaseUrl { get; set; }

    public string AuthHeader { get; set; }

    public Func<T2IParamInput, JObject> BuildRequest { get; set; }

    /// <summary>Function to process the API response into one byte array per returned image.</summary>
    public Func<JObject, string, Task<byte[][]>> ProcessResponse { get; set; }
}
