using System.Globalization;
using System.IO;
using System.Net.Http;
using SwarmUI.Utils;

namespace Hartsy.Extensions.APIBackends.Backends;

/// <summary>Single-use approval and bounded responses for explicit paid actions.</summary>
internal static class PaidRequest
{
    private static readonly Dictionary<(string User, Guid Id), long> Used = [];

    /// <summary>Deduplicate retries across backend instances. An approval never comes from a saved control.</summary>
    internal static void Consume(string user, string approval, string prefix)
    {
        string[] parts = (approval ?? string.Empty).Split(':');
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (parts.Length != 3 || parts[0] != prefix || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out long issued)
            || issued < now - 300 || issued > now + 60 || !Guid.TryParseExact(parts[2], "N", out Guid id))
        {
            throw new SwarmUserErrorException("Invalid or expired approval. Check your clock and confirm again.");
        }
        lock (Used)
        {
            foreach ((string User, Guid Id) expired in Used.Where(pair => pair.Value < now).Select(pair => pair.Key).ToArray())
            {
                Used.Remove(expired);
            }
            if (!Used.TryAdd((user, id), issued + 300))
            {
                throw new SwarmUserErrorException("This paid request was already submitted.");
            }
        }
    }

    internal static async Task<byte[]> Read(HttpClient client, HttpRequestMessage request, int limit, CancellationToken token)
    {
        using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        if (!response.IsSuccessStatusCode)
        {
            throw new SwarmUserErrorException($"Provider request failed (HTTP {(int)response.StatusCode}). Check provider history before retrying.");
        }
        if (response.Content.Headers.ContentLength > limit)
        {
            throw new SwarmUserErrorException("Provider response exceeds the size limit.");
        }
        await using Stream source = await response.Content.ReadAsStreamAsync(token);
        using MemoryStream data = new();
        byte[] buffer = new byte[16384];
        int count;
        while ((count = await source.ReadAsync(buffer, token)) != 0)
        {
            if (data.Length + count > limit)
            {
                throw new SwarmUserErrorException("Provider response exceeds the size limit.");
            }
            data.Write(buffer, 0, count);
        }
        return data.ToArray();
    }
}
