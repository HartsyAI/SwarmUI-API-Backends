using System.Collections.Generic;

namespace Hartsy.Extensions.APIBackends.Models;

public interface IProviderSource
{
    ProviderDefinition GetProvider();
}

public static class ProviderRegistry
{
    private static readonly List<IProviderSource> _sources = [];

    public static void Register(IProviderSource source) => _sources.Add(source);

    public static IReadOnlyList<ProviderDefinition> All => _sources.ConvertAll(s => s.GetProvider());

    public static void Clear() => _sources.Clear();
}
