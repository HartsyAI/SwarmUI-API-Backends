# SwarmUI APIBackends Extension
---------------
![APIBackends](./Images/banner.png)

## Table of Contents
-----------------

1. [Introduction](#introduction)
2. [Features](#features)
3. [Prerequisites](#prerequisites)
4. [Installation](#installation)
5. [Usage](#usage)
6. [Configuration](#configuration)
7. [Architecture](#architecture)
8. [API](#api)
9. [Troubleshooting](#troubleshooting)
10. [Changelog](#changelog)
11. [License](#license)
12. [Contributing](#contributing)
13. [Acknowledgments](#acknowledgments)

## Introduction
---------------

The APIBackends Extension for SwarmUI enables integration with multiple commercial image and video generation APIs. It registers API-hosted models into SwarmUI's normal model list so they can be selected and used from the **Generate** tab like local models.

- Generate images using GPT Image 2, 2.5 or 2.6
- Access Black Forest Labs' Flux models
- Generate with Ideogram V3
- Create videos with Seedance 2.0, Veo 3.1, Kling, and more via Fal.ai
- Use utility models for background removal, upscaling, and face restoration
- Seamlessly switch between different API providers

> [!WARNING]
> API usage incurs costs from the respective providers. Make sure you understand the pricing before use.
> Always keep your API keys secure and never share them.

## Features
------------

* Currently supports 6 API providers:
  - OpenAI (GPT Image 2.6 Sunburst/Flare, GPT Image 2.5 Sunburst/Flare, GPT Image 2 - deprecated, shuts down Feb 10, 2027)
  - Ideogram (V1, V2, V2 Turbo, V2A, V3, V4, 4.5, 4.6)
  - Black Forest Labs (FLUX Pro, Ultra, Dev, Kontext Pro/Max, FLUX 2 Pro/Max/Flex/Klein, FLUX 3.1, FLUX 3, FLUX 3 Klein, FLUX 3 Video)
  - Grok (Grok Imagine Image 2.0, Grok Imagine Image, Grok 2 Image; Grok Imagine Video 1.5, 1.5 Lite, 1.0, plus video Edit and Extend, direct from xAI)
  - Google (Gemini 2.5 Flash Image, Gemini 3.1 Flash Image, Gemini 3.1 Flash Lite Image, Gemini Nano Banana 2.1, Gemini 3 Pro Image)
  - Fal.ai (image, video, utility and optional sound effects via a single API key)
* Provider-specific parameter controls that show/hide automatically per model
* Video generation support (Seedance 2.0, Veo 3.1, Kling, Grok Video, Hailuo, PixVerse, Wan, and more)
* Utility models for background removal, image/video upscaling, and face restoration
* Secure per-user API key management
* Custom base URL support for enterprise deployments
* Permission system integration for access control

### Fal.ai Model Catalog

Fal.ai acts as a unified gateway to models from many providers. With a single Fal API key you get access to all of them.

**Image Models** include Meta Muse Image 2 (generation and editing), FLUX (dev, schnell, pro, ultra, kontext, flex, LoRA, general), FLUX.2 (pro, max, dev, flex, klein 9B/4B), FLUX.3 (3.1, 3), Recraft (V3, V4.1), Ideogram (V2, V2a, V3, 4.5, 4.6), Stability AI (SD 3.5 Large, SDXL Lightning), Grok Imagine Image (1.0, 2.0), Google (Nano Banana Pro, Nano Banana 2, Nano Banana 2.1), Kling Image (V3, O3), Qwen Image (base, 2.0, 2.0 Pro, 3), Bria FIBO, ByteDance Seedream (4.0, 5.0 Pro, 5.5), HiDream (I1 Full/Fast, O1), Sana, MiniMax Image-01, Hunyuan Image 3.0, and Z-Image Turbo.

**Video Models** include Meta Muse Video 2, ByteDance Seedance (2.6, 2.6 Flash, 2.5, 2.5 Flash, 2.0, 2.0 Fast, 2.0 Mini, 1.0 Pro, 1.0 Lite), Veo (3.1, 3.1 Lite, 3), Kling (4.5 Preview, 4.0, 4.0 Flash, O3, V3, V3 Turbo Pro, V2.5 Turbo Pro), Grok Imagine Video (1.5, 1.0), MiniMax (H3, H3 Max, Hailuo 2.3, Hailuo 02), PixVerse (V7, V5, V6, V6 Max, C1), Wan (3.0, 3.0 Prime, 2.7, 2.6, 2.5, 2.2), LTX (2.5 Pro/Fast, 2 19B and 13B distilled), Vidu (Q4, Q3), Luma Ray 3.2, Kandinsky 6 Pro, Gemini Omni Flash 1.2, and FLUX 3 video.

**Utility Models** include background removal (rembg, Bria RMBG 2.0/3.0, BEN V2, BiRefNet V2), upscaling (Clarity, Topaz, Creative Upscaler, ESRGAN, Topaz Video), face restoration (CodeFormer), and video background removal (Bria Video BG Removal).

> [!NOTE]
> Future Features:
> - Additional API providers and models
> - Batch processing optimization
> - Cost estimation before generation
> - Usage tracking and reporting

## Prerequisites
----------------

Before installing the APIBackends Extension, ensure you have:
- SwarmUI installed and running
- Valid API keys for the services you plan to use
- Understanding of the associated costs and usage limits

## Installation
--------------

### Preferred Method (Via SwarmUI)

1. Open your SwarmUI instance
2. Navigate to the **Server** > **Extensions** tab
3. Find "SwarmUI-API-Backends" in the list
4. Click the **Install** button
5. Restart SwarmUI when prompted

### Manual Installation

If you prefer to install manually:

1. Close SwarmUI
2. Navigate to the `SwarmUI/src/Extensions` directory
3. Clone the repository:
   ```bash
   git clone https://github.com/HartsyAI/SwarmUI-API-Backends.git
   ```
4. Rebuild SwarmUI:
   - **Windows:** run `update-windows.bat` from the SwarmUI root
   - **Linux/Mac:** run `update-linuxmac.sh` from the SwarmUI root
5. Start SwarmUI and refresh your browser

## Usage
--------

### 1. Add Your API Keys

1. Go to the **User** tab
2. Scroll to the API key section -- you will see entries for each provider
3. Paste your API key for each provider and click **Save**

### 2. Add a Backend

1. Go to the **Server** tab > **Backends**
2. Click **Add New Backend**
3. Select **3rd Party Paid API Backends**
4. Toggle the providers you want to use:
   - Enable Black Forest Labs (Flux)
   - Enable Ideogram
   - Enable OpenAI
   - Enable Grok
   - Enable Google
   - Enable Fal.ai
5. Click **Save** then **Restart Backend**

### 3. Generate

1. Go to the **Generate** tab
2. Open the model dropdown -- API models appear under `API Models/<Provider>/...`
   - Example: `API Models/OpenAI/gpt-image-2`, `API Models/Fal/Kling/kling-o3-pro-t2v`
3. Select a model -- provider-specific parameters appear automatically
4. Enter a prompt and click **Generate**

Video outputs are saved as `.mp4` files. Image outputs follow your normal image format settings.

### fal image and video workflows

Under **API Models/Fal**, choose a model by input type. For a reference model, enter comma-separated media URLs. An Init Image becomes the first reference image. Use `@Image1`, `@Video1` and `@Audio1` in prompts where supported. Each generation uses fal credits.

| Model | How to use it |
|---|---|
| [Kling 4.5 Preview](https://fal.ai/models/kling/v4.5-preview/text-to-video/api) | Choose text, a start or end frame, or 1–9 reference images. For a 480p draft, copy `sui_extra_data.fal_draft_id` from the result metadata into **Kling Draft ID** on the draft-to-video model before expiry. Rendering the 1080p version is a separate paid request. |
| [Seedance 2.6](https://fal.ai/models/bytedance/seedance-2.6/reference-to-video/api) and Flash | Choose text, image or reference input. In **Seedance Reference Task**, editing follows the source duration and shape. Extension follows its shape. Both require a video URL. Standard supports 4K, Flash up to 1080p. |
| [PixVerse V7](https://fal.ai/models/pixverse/v7/reference-to-video/api) | Choose 3–60 seconds and up to 2K. Reference mode requires an image or video and accepts optional audio. |
| [Muse Image 2](https://fal.ai/models/meta/muse-image-2/edit/api) | Generate from text or edit 1–10 inputs. Batch Size controls outputs per paid call, up to 10. |
| [Muse Video 2](https://fal.ai/models/meta/muse-video-2/video-to-video/api) | Generate from text, an image or references. Use **Reference Video URLs** for editing and **Input Video URL** to continue one clip. Outputs are 720p and 4–30 seconds. |

### Fal Assets

Enable fal on a running API backend with **Custom Base URL** blank. Use your own fal key and the **Use Fal.ai API** permission. The **Fal Assets** tab asks before each paid request. Supply public HTTPS links that fal can read.

- [Seed3D 3.0](https://fal.ai/models/bytedance/seed3d/v3/api) creates a GLB from a front image with up to five additional views. Choose geometry quality and optional textures. [Texture a GLB](https://fal.ai/models/bytedance/seed3d/v3/texture/api) accepts an untextured GLB under 100 MB and can preserve UVs.
- [Comfy Tatami](https://fal.ai/models/comfy-org/tatami/image-to-material/api) returns five original PNGs with optional seamless tiling. The height map retains its 16-bit precision.

Save files from the temporary links before they expire. These results stay outside the image gallery. With ThreeD installed, use **Import into ThreeD** to save a GLB to your library. If the browser cannot fetch it, save the file and import it manually. Check fal history before retrying a timed-out request.

### Lyria 4 instrumental edits

With [SwarmUI-AudioLab](https://github.com/HartsyAI/SwarmUI-AudioLab) installed, enable **Google** and **EnableLyria** on the same running backend. Leave Custom Base URL blank. Grant **Use Google API** and **Use paid cloud audio**. Each user supplies their own paid Gemini key in the User tab.

Open **Lyria Edit**. Select an instrumental WAV or MP3 you have permission to upload. You can also use **Edit with Lyria** on a Swarm audio result. Choose 3–70 seconds for the initial selection. Reload Swarm after enabling Lyria to refresh tab visibility. Only that selection leaves your browser when you confirm. Google rejects speech, singing and humming. Each confirmed action sends one [Lyria 4 edit](https://ai.google.dev/gemini-api/docs/music-generation?generate-content=true#edit-a-song) to Google and can incur charges. Check billing before retrying a timeout.

Extend or prepend, regenerate a time range within the selection, or change one layer at a time. The result is a stereo MP3. Your file stays intact. Compare takes, undo, download or send a take to desktop AudioLab before closing the page. Up to eight takes and their Google editing state stay in this tab until you clear them, change the selection or leave the page.

### Optional Cloud Audio

With [SwarmUI-AudioLab](https://github.com/HartsyAI/SwarmUI-AudioLab) installed and loaded, the paid backend also offers **EnableFalAudio**. Leave **CustomBaseUrl** blank. The audio switch is off by default and works independently of fal image and video models. No local audio engine or running DAW is required.

1. Enable the audio switch and save the backend. Give each intended user both **Use Fal.ai API** and **Use paid cloud audio** permissions. Each user supplies their own fal key in User settings.
2. In Generate, select a model under **API Models/Fal/Audio**. Enter a prompt, enable the matching group and choose its paid generation button.

   | Model | Controls | What goes to fal |
   | --- | --- | --- |
   | [Sound Effects/elevenlabs-v3](https://fal.ai/models/elevenlabs/sound-effects/v3) | Cloud Sound Effects | Description up to 450 characters and duration from 0.5 to 30 seconds |
   | [Speech/eleven-v4](https://fal.ai/models/elevenlabs/tts/eleven-v4) | Cloud Speech | Text up to 1,000 characters and a preset voice. Billed by character. |
   | [Music/elevenlabs-v2](https://fal.ai/models/elevenlabs/music/v2) | Cloud Music | Prompt up to 1,000 characters, duration of 3 to 60 whole seconds and optional instrumental mode. Billing rounds up to a whole minute, even for short clips. |

3. Review and confirm one charge. The extension sends the resolved prompt and selected settings with a fixed MP3 output format. No microphone, reference files or custom voice IDs are uploaded. Check the model links for current pricing and terms.
4. Play the result in Generate or History. **Send to AudioLab** uses the existing handoff. Compressed imports need the DAW's optional audio decoder.

Each confirmation authorizes one paid call. Previews, Generate Forever, presets and the normal Generate button do not authorize paid audio. An interruption or timeout may still incur charges. Check fal history before retrying. The extension never automatically resubmits a failed call.

For direct Generate API clients, send a single saved result with explicit `falsoundapproval` set to `<prefix>:<UTC Unix seconds>:<32 random hex digits>`. For effects use `pay-fal` with `falsoundseconds`. For speech use `pay-fal-speech` with `falspeechvoice` (for example, `Rachel`). For music use `pay-fal-music` with `falmusicseconds` and optional `falinstrumental` (defaults to false). Use a fresh value for each intended charge. The server rejects stale values and deduplicates repeated submissions per user in memory for the approval window (five minutes, with one minute of forward clock skew). Use a synchronized clock. This is separate from session authentication and permissions.

## Configuration
----------------

This extension uses two configuration surfaces:

- **Backend settings** (Server-side)
  - Enable/disable providers via toggle switches
  - Optional: set a custom base URL override
- **User API keys** (Per-user)
  - Each provider has a dedicated API key entry. Enabling a provider publishes its models without requiring the server owner to set a key. Each request checks the caller's permission and uses only their saved key.
  - Keys are stored in SwarmUI user data (never hardcode keys in code)

### Providers

Each API provider requires an API key. Get yours here:

| Provider | Get API Key |
|---|---|
| OpenAI (ChatGPT) | https://platform.openai.com/api-keys |
| Black Forest Labs (FLUX) | https://dashboard.bfl.ai/ |
| Ideogram | https://developer.ideogram.ai/ideogram-api/api-setup |
| Grok (xAI) | https://accounts.x.ai/ |
| Google (Gemini) | https://ai.google.dev/gemini-api/docs/api-key |
| Fal.ai | https://fal.ai/dashboard/keys |

### Provider Parameters

Parameters are shown/hidden automatically based on which model you select.

* **OpenAI:** Image Size, Quality, Background (GPT Image), Output Format, Moderation, Output Compression. GPT Image 2 supports up to 2K resolution.
* **Ideogram:** Quality, Output Size, Background (4.5/4.6), Aspect Ratio, Style Type, Magic Prompt, Rendering Speed, Image Remix Weight, Color Theme, Negative Prompt, Image Prompt (for editing)
* **Black Forest Labs:** Width, Height, Guidance, Steps, Prompt Enhancement, Raw Mode, Init Image, Safety Filter Level, Output Format
* **Grok:** Aspect Ratio, Output Resolution; video: Duration, Aspect Ratio, Resolution, Generate Audio, Init Image (image-to-video), Reference Image URLs, preset Voices and Last Frame (1.5); Edit and Extend take an Input Video URL
* **Google:** Aspect Ratio, Image Resolution (Gemini 3)
* **Fal.ai Image:** Image Size, Aspect Ratio, Resolution, Guidance Scale, Inference Steps, Seed, Output Format, Safety Checker, Negative Prompt, Recraft Style
* **Fal.ai Video:** Each video model family has its own parameter set with model-specific Duration, Aspect Ratio, Resolution, Generate Audio, and Negative Prompt options. Supported families: Seedance 2.0, Seedance 1.0, Kling, Veo, MiniMax, and generic (Wan, PixVerse, etc.)
* **Fal.ai Seedance Ref2V:** Reference Image URLs, Reference Video URLs, Reference Audio URLs (for multi-reference video generation)

## Architecture
---------------

This extension uses a data-driven factory pattern to keep providers modular and scalable.

```
SwarmUI-API-Backends/
  Backends/
    APIAbstractBackend.cs      -- Base class for API backends
    DynamicAPIBackend.cs       -- Runtime backend that routes to providers
    APIProviderInit.cs         -- Builds provider metadata from definitions
  Models/
    ModelDefinition.cs         -- Model data structure + fluent builder
    ModelFactory.cs            -- Converts definitions to SwarmUI T2IModel
    APIProviderMetadata.cs     -- Provider metadata + request config
    APIProviderRegistry.cs     -- Singleton registry of all providers
    IProviderSource.cs         -- Interface for provider sources
  Providers/
    ProviderDefinitions.cs     -- Aggregates all provider definitions
    RequestBuilder.cs          -- Provider-specific request/response logic
    OpenAI.cs                  -- OpenAI provider (GPT Image)
    BlackForestLabs.cs         -- BFL provider (FLUX models)
    Ideogram.cs                -- Ideogram provider
    Grok.cs                    -- Grok/xAI provider
    Google.cs                  -- Google provider (Gemini)
    Fal.cs                     -- Fal.ai provider
  Assets/
    api-backends.js            -- UI parameter visibility (feature flags)
  SwarmUIAPIBackends.cs        -- Extension entry point, param registration
```

**How it works:**

1. Each provider class (e.g., `OpenAI.cs`, `Fal.cs`) implements `IProviderSource` and defines its models
2. `ProviderDefinitions` aggregates all provider sources into a single list
3. `APIProviderInit` + `ModelFactory` convert these into SwarmUI-compatible `T2IModel` objects
4. `DynamicAPIBackend.Init()` registers models only for the providers you enabled
5. When you generate, `DynamicAPIBackend` routes to the correct provider and uses `RequestBuilder` to call the API
6. `api-backends.js` controls which parameters are visible based on the selected model's feature flags

### Model naming / UI grouping

API models are registered with names like:

- `API Models/<Provider>/<ModelId>`

This groups all API-backed models under a single top-level folder in the model selector. Fal.ai models include a subfolder for the original provider, e.g. `API Models/Fal/Kling/kling-o3-pro-t2v` or `API Models/Fal/ByteDance/seedance-2.0-t2v`.

## API
------

This extension does **not** add brand-new HTTP routes. Instead, it integrates into SwarmUI's existing WebAPI in two places:

### 1) Model listing and metadata (ModelsAPI)

The backend registers an extra model provider via `ModelsAPI.ExtraModelProviders["dynamic_api_backends"]`. This makes API models appear as **remote models** in the normal model browser.

Relevant Swarm API calls (names as registered by SwarmUI; typically available at `/API/<CallName>`):

- **`ListModels`**
  - Purpose: list models in folders (includes API models when `allowRemote=true`)
  - Key inputs:
    - `path` (folder)
    - `depth`
    - `subtype` (usually `Stable-Diffusion`)
    - `allowRemote` (must be `true` to include API models)
- **`DescribeModel`**
  - Purpose: get metadata for a single model (works for API models too)
  - Key inputs:
    - `modelName`
    - `subtype`

### 2) Generate tab params + generation (T2IAPI)

Provider-specific parameters are registered into SwarmUI's parameter system and are returned through:

- **`ListT2IParams`**
  - Purpose: returns all T2I parameters, param groups, and model lists used by the Generate tab.

Actual generation uses SwarmUI's standard generation endpoints. This extension participates by providing a backend that can service requests for models under `API Models/...`:

- **`GenerateText2Image`**
- **`GenerateText2ImageWS`** (WebSocket live updates)

In requests, set the `model` parameter to an API model name, for example:

- `model: "API Models/Ideogram/V_3"`
- `model: "API Models/BFL/flux-2-max"`
- `model: "API Models/Fal/Kling/kling-o3-pro-t2v"`
- `model: "API Models/Fal/ByteDance/seedance-2.0-t2v"`

## Troubleshooting
-----------------

**No API models in the model list**
- Make sure at least one provider is enabled in the backend settings
- Check that you clicked **Save** and restarted the backend
- Look at the SwarmUI server logs for initialization errors

**"API key not found" error**
- Go to the **User** tab and add your key for the provider you're trying to use
- Make sure the key is saved (click Save after pasting)

**API request failed (4xx/5xx errors)**
- Verify your API key is valid and has credits/balance
- Check the server logs for the full error response from the provider
- Some providers have rate limits -- wait and retry

**Content policy violation**
- Some providers (e.g., ByteDance Seedance) have strict content filters that run server-side
- The video may be fully generated before being rejected, which can still incur costs
- Adjust your prompt to avoid content that may trigger safety filters

**Video generation completes but no output appears**
- Check server logs for errors
- Ensure you're using a video model (IDs ending in `-t2v`, `-i2v`, or `-ref2v`)

**Parameters not showing/hiding correctly**
- Hard-refresh your browser (`Ctrl+Shift+R`)
- Switch to a different model and back

For further help, join the [Hartsy Discord Community](https://discord.gg/nWfCupjhbm).

## Changelog
------------

* Version 1.3: ByteDance Seedance video models (2.0, 1.0 -- T2V, I2V, Ref2V), toggle switch UI for backend settings, expanded utility model catalog, content policy troubleshooting
* Version 1.2: Fal.ai video generation support (120+ models), automatic parameter visibility per model type, video output as .mp4
* Version 1.1: Modular provider/model factory architecture, unified `API Models/<Provider>/...` model naming

## License
----------

This extension is licensed under the [MIT License](https://opensource.org/licenses/MIT).

## Contributing
--------------

Contributions welcome! Please submit Pull Requests or open Issues on the [GitHub repo](https://github.com/HartsyAI/SwarmUI-API-Backends).

## Acknowledgments
-----------------

* [mcmonkey](https://github.com/mcmonkey4eva) for creating SwarmUI
* The API providers for their services and documentation
* The Hartsy development team
* [Hartsy AI](https://hartsy.ai) community for testing and feedback
