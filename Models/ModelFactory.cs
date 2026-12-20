using System;
using System.Collections.Generic;
using System.IO;
using SwarmUI.Text2Image;
using SwarmUI.Utils;

namespace Hartsy.Extensions.APIBackends.Models;

public static class ModelFactory
{
    private static readonly Dictionary<string, T2IModelClass> _modelClasses = [];
    private const string ExtensionRoot = "src/Extensions/SwarmUI-API-Backends";

    public static T2IModel Create(ModelDefinition model, ProviderDefinition provider)
    {
        string fullName = model.GetFullName(provider.ModelPrefix);
        string previewImage = LoadPreviewImage(model.PreviewImagePath);
        T2IModelClass modelClass = model.Modality == ModelModality.Audio
            ? GetOrCreateModelClass("api_cloud_audio", "Cloud Audio")
            : GetOrCreateModelClass(provider.ModelClassId, provider.ModelClassName);
        List<string> allTags = [provider.Id, provider.Name.ToLowerInvariant(), .. model.Tags];
        if (!string.IsNullOrEmpty(model.FeatureFlag))
        {
            allTags.Add(model.FeatureFlag);
        }
        return new T2IModel(null, null, null, fullName)
        {
            Title = model.Title,
            Description = model.Description,
            ModelClass = modelClass,
            StandardWidth = model.StandardWidth,
            StandardHeight = model.StandardHeight,
            IsSupportedModelType = true,
            PreviewImage = previewImage,
            Metadata = new T2IModelHandler.ModelMetadataStore
            {
                ModelName = fullName,
                Title = model.Title,
                Author = string.IsNullOrEmpty(model.Author) ? provider.Name : model.Author,
                Description = model.Description,
                PreviewImage = previewImage,
                StandardWidth = model.StandardWidth,
                StandardHeight = model.StandardHeight,
                License = model.License,
                UsageHint = string.IsNullOrEmpty(model.UsageHint) ? $"API-based generation via {provider.Name}" : model.UsageHint,
                Date = model.Date,
                ModelClassType = modelClass.ID,
                Tags = [.. allTags],
                TimeCreated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                TimeModified = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            }
        };
    }

    public static Dictionary<string, T2IModel> CreateAllModels(ProviderDefinition provider)
    {
        Dictionary<string, T2IModel> models = [];
        foreach (ModelDefinition modelDef in provider.Models)
        {
            string fullName = modelDef.GetFullName(provider.ModelPrefix);
            models[fullName] = Create(modelDef, provider);
            Logs.Debug($"[ModelFactory] Created model: {fullName}");
        }
        return models;
    }

    public static T2IModelClass GetOrCreateModelClass(string id, string name)
    {
        if (!_modelClasses.TryGetValue(id, out T2IModelClass modelClass))
        {
            // Core and the browser key on compat class, and the browser warns when a model class has none.
            T2IModelCompatClass compat = T2IModelClassSorter.RegisterCompat(new() { ID = id });
            modelClass = new T2IModelClass
            {
                ID = id,
                Name = name,
                CompatClass = compat,
                StandardWidth = 1024,
                StandardHeight = 1024,
                // Claim ONLY this extension's own virtual models: a catch-all `=> true` here used to swallow
                // any LOCAL checkpoint no earlier-registered class matched (a 7.7 GB ACE-Step file classified
                // as "DALL-E"), which blocked later extensions' real header-based detectors entirely.
                IsThisModelOfClass = (model, header) => model?.Name?.StartsWith("API Models/", StringComparison.Ordinal) == true
            };
            _modelClasses[id] = modelClass;
            T2IModelClassSorter.Register(modelClass);
            Logs.Debug($"[ModelFactory] Registered model class: {id} ({name})");
        }
        return modelClass;
    }

    private const string PlaceholderImage = "imgs/model_placeholder.jpg";

    private static string LoadPreviewImage(string relativePath)
    {
        if (string.IsNullOrEmpty(relativePath))
        {
            return PlaceholderImage;
        }
        string fullPath = Path.Combine(ExtensionRoot, relativePath);
        if (!File.Exists(fullPath))
        {
            Logs.Verbose($"[ModelFactory] Preview image not found, using placeholder: {fullPath}");
            return PlaceholderImage;
        }
        try
        {
            byte[] imageBytes = File.ReadAllBytes(fullPath);
            string extension = Path.GetExtension(relativePath).ToLowerInvariant();
            string mimeType = extension switch
            {
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".gif" => "image/gif",
                ".webp" => "image/webp",
                _ => "image/png"
            };
            return $"data:{mimeType};base64,{Convert.ToBase64String(imageBytes)}";
        }
        catch (Exception ex)
        {
            Logs.Warning($"[ModelFactory] Failed to load preview image {fullPath}: {ex.Message}");
            return PlaceholderImage;
        }
    }
}
