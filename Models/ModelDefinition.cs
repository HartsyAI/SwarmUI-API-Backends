using System;
using System.Collections.Generic;

namespace Hartsy.Extensions.APIBackends.Models;

/// <summary>What kind of output a model produces. Declared per model, never inferred from its name.</summary>
public enum ModelModality
{
    Image,
    Video,
    Audio,
    Utility
}

public sealed class ModelDefinition
{
    public required string Id { get; init; }

    public required string Title { get; init; }

    public required string Description { get; init; }

    public string Author { get; init; } = "";

    public int StandardWidth { get; init; } = 1024;

    public int StandardHeight { get; init; } = 1024;

    public string PreviewImagePath { get; init; } = "";

    public string Date { get; init; } = "";

    public string License { get; init; } = "Commercial";

    public string UsageHint { get; init; } = "";

    public string[] Tags { get; init; } = [];

    public string FeatureFlag { get; init; } = "";

    public string EndpointOverride { get; init; } = "";

    /// <summary>Which parameter family this model belongs to, as "modality.variant" (e.g. "video.veo", "image.aspect").
    /// Drives request building, UI param visibility and output handling. Declared, never inferred from the model name.</summary>
    public string Family { get; init; } = "image.standard";

    public bool SupportsInitImage { get; init; }

    /// <summary>Extra feature flags beyond the family's own, for models with additional param groups.</summary>
    public string[] ExtraFlags { get; init; } = [];

    /// <summary>Output modality, derived from the <see cref="Family"/> prefix.</summary>
    public ModelModality Modality => Family switch
    {
        string f when f.StartsWith("audio.") => ModelModality.Audio,
        string f when f.StartsWith("video.") => ModelModality.Video,
        string f when f.StartsWith("utility.") => ModelModality.Utility,
        _ => ModelModality.Image
    };

    public string GetFullName(string providerPrefix) => $"API Models/{providerPrefix}/{Id}";
}

public sealed class ProviderDefinition
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required string ModelPrefix { get; init; }

    public required string BaseUrl { get; init; }

    public string AuthHeaderType { get; init; } = "Bearer";

    public string CustomAuthHeader { get; init; } = "";

    public required string ModelClassId { get; init; }

    public required string ModelClassName { get; init; }

    public required IReadOnlyList<ModelDefinition> Models { get; init; }
}

public sealed class ModelDefinitionBuilder
{
    private string _id = "";
    private string _title = "";
    private string _description = "";
    private string _author = "";
    private int _width = 1024;
    private int _height = 1024;
    private string _previewPath = "";
    private string _date = "";
    private string _license = "Commercial";
    private string _usageHint = "";
    private readonly List<string> _tags = [];
    private string _featureFlag = "";
    private string _endpointOverride = "";
    private string _family = "image.standard";
    private bool _supportsInitImage;
    private readonly List<string> _extraFlags = [];

    public ModelDefinitionBuilder WithId(string id) { _id = id; return this; }
    public ModelDefinitionBuilder WithTitle(string title) { _title = title; return this; }
    public ModelDefinitionBuilder WithDescription(string desc) { _description = desc; return this; }
    public ModelDefinitionBuilder WithAuthor(string author) { _author = author; return this; }
    public ModelDefinitionBuilder WithDimensions(int width, int height) { _width = width; _height = height; return this; }
    public ModelDefinitionBuilder WithPreviewImage(string path) { _previewPath = path; return this; }
    public ModelDefinitionBuilder WithDate(string date) { _date = date; return this; }
    public ModelDefinitionBuilder WithLicense(string license) { _license = license; return this; }
    public ModelDefinitionBuilder WithUsageHint(string hint) { _usageHint = hint; return this; }
    public ModelDefinitionBuilder WithTags(params string[] tags) { _tags.AddRange(tags); return this; }
    public ModelDefinitionBuilder WithFeatureFlag(string flag) { _featureFlag = flag; return this; }
    public ModelDefinitionBuilder WithEndpointOverride(string endpoint) { _endpointOverride = endpoint; return this; }
    public ModelDefinitionBuilder WithFamily(string family) { _family = family; return this; }
    public ModelDefinitionBuilder WithInitImage() { _supportsInitImage = true; return this; }
    public ModelDefinitionBuilder WithExtraFlags(params string[] flags) { _extraFlags.AddRange(flags); return this; }

    public ModelDefinition Build()
    {
        if (string.IsNullOrEmpty(_id)) throw new InvalidOperationException("Model ID is required");
        if (string.IsNullOrEmpty(_title)) throw new InvalidOperationException("Model title is required");
        if (string.IsNullOrEmpty(_description)) throw new InvalidOperationException("Model description is required");
        if (string.IsNullOrEmpty(_family)) throw new InvalidOperationException($"Model '{_id}' must declare a Family");

        return new ModelDefinition
        {
            Id = _id,
            Title = _title,
            Description = _description,
            Author = _author,
            StandardWidth = _width,
            StandardHeight = _height,
            PreviewImagePath = _previewPath,
            Date = _date,
            License = _license,
            UsageHint = _usageHint,
            Tags = [.. _tags],
            FeatureFlag = _featureFlag,
            EndpointOverride = _endpointOverride,
            Family = _family,
            SupportsInitImage = _supportsInitImage,
            ExtraFlags = [.. _extraFlags]
        };
    }

    public static ModelDefinitionBuilder Create() => new();
}

public sealed class ProviderDefinitionBuilder
{
    private string _id = "";
    private string _name = "";
    private string _modelPrefix = "";
    private string _baseUrl = "";
    private string _authHeaderType = "Bearer";
    private string _customAuthHeader = "";
    private string _modelClassId = "";
    private string _modelClassName = "";
    private readonly List<ModelDefinition> _models = [];

    public ProviderDefinitionBuilder WithId(string id) { _id = id; return this; }
    public ProviderDefinitionBuilder WithName(string name) { _name = name; return this; }
    public ProviderDefinitionBuilder WithModelPrefix(string prefix) { _modelPrefix = prefix; return this; }
    public ProviderDefinitionBuilder WithBaseUrl(string url) { _baseUrl = url; return this; }
    public ProviderDefinitionBuilder WithAuthHeader(string type, string customHeader = "")
    {
        _authHeaderType = type;
        _customAuthHeader = customHeader;
        return this;
    }
    public ProviderDefinitionBuilder WithModelClass(string id, string name)
    {
        _modelClassId = id;
        _modelClassName = name;
        return this;
    }
    public ProviderDefinitionBuilder AddModel(ModelDefinition model) { _models.Add(model); return this; }
    public ProviderDefinitionBuilder AddModels(IEnumerable<ModelDefinition> models) { _models.AddRange(models); return this; }

    public ProviderDefinition Build()
    {
        if (string.IsNullOrEmpty(_id)) throw new InvalidOperationException("Provider ID is required");
        if (string.IsNullOrEmpty(_name)) throw new InvalidOperationException("Provider name is required");
        if (string.IsNullOrEmpty(_modelPrefix)) throw new InvalidOperationException("Model prefix is required");
        if (string.IsNullOrEmpty(_baseUrl)) throw new InvalidOperationException("Base URL is required");
        if (_models.Count == 0) throw new InvalidOperationException("At least one model is required");

        return new ProviderDefinition
        {
            Id = _id,
            Name = _name,
            ModelPrefix = _modelPrefix,
            BaseUrl = _baseUrl,
            AuthHeaderType = _authHeaderType,
            CustomAuthHeader = _customAuthHeader,
            ModelClassId = _modelClassId,
            ModelClassName = _modelClassName,
            Models = _models.AsReadOnly()
        };
    }

    public static ProviderDefinitionBuilder Create() => new();
}
