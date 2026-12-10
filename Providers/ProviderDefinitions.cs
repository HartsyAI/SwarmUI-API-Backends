using System.Collections.Generic;
using Hartsy.Extensions.APIBackends.Models;

namespace Hartsy.Extensions.APIBackends.Providers;

public static class ProviderDefinitions
{
    public static IReadOnlyList<ProviderDefinition> All =>
    [
        OpenAIProvider.Instance.GetProvider(),
        IdeogramProvider.Instance.GetProvider(),
        BlackForestLabsProvider.Instance.GetProvider(),
        GrokProvider.Instance.GetProvider(),
        GoogleProvider.Instance.GetProvider(),
        FalProvider.Instance.GetProvider()
    ];
}
