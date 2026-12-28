using System;
using System.Collections.Generic;
using SwarmUI.Utils;
using SwarmUI.Text2Image;
using Hartsy.Extensions.APIBackends.Providers;

namespace Hartsy.Extensions.APIBackends.Models;

public sealed class APIProviderRegistry
{
    private static readonly Lazy<APIProviderRegistry> _instance = new(() => new APIProviderRegistry());

    public static APIProviderRegistry Instance => _instance.Value;

    public IReadOnlyDictionary<string, APIProviderMetadata> Providers { get; }

    public IReadOnlyDictionary<string, ProviderDefinition> ProviderDefs { get; }

    /// <summary>Every model by its full SwarmUI name ("API Models/Fal/BFL/FLUX/flux-dev"). The one place model
    /// capabilities are resolved from, so request building, output handling and the UI cannot drift apart.</summary>
    public IReadOnlyDictionary<string, ModelDefinition> ModelsByFullName { get; }

    /// <summary>Provider owning each full Swarm model name.</summary>
    public IReadOnlyDictionary<string, string> ProviderIdsByFullName { get; }

    private APIProviderRegistry()
    {
        Dictionary<string, APIProviderMetadata> providers = [];
        Dictionary<string, ProviderDefinition> definitions = [];
        Dictionary<string, ModelDefinition> byName = [];
        Dictionary<string, string> providerIds = [];
        foreach (ProviderDefinition provider in ProviderDefinitions.All)
        {
            try
            {
                providers.Add(provider.Id, CreateProviderMetadata(provider));
                definitions.Add(provider.Id, provider);
            }
            catch (Exception ex)
            {
                Logs.Error($"[APIProviderRegistry] Failed to initialize {provider.Name}: {ex.Message}");
                continue;
            }
            foreach (ModelDefinition model in provider.Models)
            {
                string name = model.GetFullName(provider.ModelPrefix);
                byName.Add(name, model);
                providerIds.Add(name, provider.Id);
            }
        }
        Providers = providers;
        ProviderDefs = definitions;
        ModelsByFullName = byName;
        ProviderIdsByFullName = providerIds;
        Logs.Debug($"[APIProviderRegistry] Initialized with {Providers.Count} providers, {ModelsByFullName.Count} models: {string.Join(", ", Providers.Keys)}");
    }

    private static APIProviderMetadata CreateProviderMetadata(ProviderDefinition providerDef)
    {
        Dictionary<string, T2IModel> models = ModelFactory.CreateAllModels(providerDef);
        IRequestBuilder requestBuilder = RequestBuilderFactory.GetBuilder(providerDef.Id);
        return new APIProviderMetadata
        {
            Models = models,
            RequestConfig = new RequestConfig
            {
                BaseUrl = providerDef.BaseUrl,
                BuildRequest = input =>
                {
                    string modelName = input.Get(T2IParamTypes.Model).Name;
                    if (!models.ContainsKey(modelName) || !APIProviderRegistry.TryGetModel(modelName, out ModelDefinition modelDef))
                    {
                        throw new SwarmUserErrorException($"Unknown model for {providerDef.Name}.");
                    }
                    return requestBuilder.BuildRequest(input, modelDef, providerDef);
                },
                ProcessResponse = (response, apiKey) => requestBuilder.ProcessResponse(response, providerDef, apiKey)
            }
        };
    }

    public static bool TryGetModel(string fullModelName, out ModelDefinition model)
    {
        if (string.IsNullOrEmpty(fullModelName))
        {
            model = null;
            return false;
        }
        return Instance.ModelsByFullName.TryGetValue(fullModelName, out model);
    }
}
