/**
 * API Backends Feature Handler for SwarmUI
 * Integrates API-based image generation services with SwarmUI's feature system.
 */

const APIBackendsConfig = {
    /* Model capabilities served by the extension (APIBackendsListModelCapabilities), keyed by full model name.
       This is the authoritative source: it is generated from the same ModelDefinition declarations the C#
       request builders use, so the UI cannot offer a param the request builder ignores.
       The model-name pattern matching further down is only a fallback for when this fetch hasn't landed yet. */
    capabilities: null,

    /// Returns the served capability entry for a model, or null if the map isn't loaded / model is unknown.
    capabilityFor(modelName) {
        if (!this.capabilities || !modelName) {
            return null;
        }
        return this.capabilities[modelName] || null;
    },

    providers: {
        api_cloud_audio: ['api_fal_sfx', 'api_fal_speech', 'api_fal_music'],
        openai_api: ['gpt-image-2_params', 'gpt_image_params', 'openai_image_size'],
        ideogram_api: ['ideogram_v1_params', 'ideogram_v2_params', 'ideogram_v3_params', 'ideogram_v4_params', 'ideogram_v46_params', 'ideogram_copyright', 'ideogram_aspect', 'ideogram_style'],
        bfl_api: ['flux_ultra_params', 'flux_pro_params', 'flux_dev_params', 'flux_kontext_pro_params', 'flux_kontext_max_params', 'flux_2_max_params', 'flux_2_pro_params', 'flux_2_flex_params', 'flux_2_klein_params', 'bfl_prompt_enhance', 'bfl_flux3_params'],
        grok_api: ['grok_2_image_params', 'grok_video_params', 'grok_video_720'],
        google_api: ['google_gemini_params', 'google_gemini3_params'],
        fal_api: ['fal_t2i_params', 'fal_i2i_params', 'fal_video_params', 'fal_utility_params', 'fal_aspect_image', 'fal_resolution_image', 'fal_recraft_params', 'fal_kling_video_params', 'fal_veo_video_params', 'fal_minimax_video_params', 'fal_seedance2_video_params', 'fal_seedance1_video_params', 'fal_seedance_ref_params']
    },

    // Model name patterns to feature flags (order matters)
    modelPatterns: {
        grok_api: [
            { pattern: 'grok-imagine-video-1.5', flag: 'grok_video_params' },
            { pattern: 'grok-imagine-video', flag: 'grok_video_params' },
            { pattern: 'grok-2-image', flag: 'grok_2_image_params' }
        ],
        google_api: [
            { pattern: 'gemini-3.1-flash-image', flag: 'google_gemini3_params' },
            { pattern: 'gemini-3.1-flash-lite-image', flag: 'google_gemini3_params' },
            { pattern: 'gemini-nano-banana-2.1', flag: 'google_gemini3_params' },
            { pattern: 'gemini-3-pro-image', flag: 'google_gemini3_params' },
            { pattern: 'gemini-2.5-flash-image', flag: 'google_gemini_params' }
        ]
    },

    coreParamsToShow: {
        bfl_api: {
            'flux-pro-1.1-ultra': ['seed', 'aspectratio', 'initimage'],
            'flux-pro-1.1': ['seed', 'width', 'height', 'initimage'],
            'flux-dev': ['seed', 'width', 'height', 'steps', 'initimage'],
            'flux-kontext-pro': ['seed', 'aspectratio', 'initimage'],
            'flux-kontext-max': ['seed', 'aspectratio', 'initimage'],
            'flux-2-pro': ['seed', 'width', 'height', 'initimage'],
            'flux-2-max': ['seed', 'width', 'height', 'initimage'],
            'flux-2-flex': ['seed', 'width', 'height', 'initimage'],
            'flux-2-klein': ['seed', 'width', 'height', 'initimage']
        },
        ideogram_api: {
            '*': ['seed', 'initimage', 'maskimage']
        },
        grok_api: {
            '*': ['initimage']
        },
        google_api: {
            'gemini-': ['seed', 'initimage'],
            '*': ['seed']
        },
        fal_api: {
            '/Utility/': ['initimage'],
            '-i2v': ['seed', 'initimage'],
            '-ref2v': ['seed', 'initimage'],
            'flux-pro-ultra': ['seed'],
            'nano-banana-pro': ['seed'],
            '*': ['seed']
        }
    },

    coreParamsToHide: [
        'steps', 'cfgscale', 'width', 'height', 'sidelength', 'aspectratio',
        'seed', 'batchsize', 'initimage', 'initimagecreativity', 'initimageresettonorm',
        'initimagenoise', 'maskimage', 'maskblur', 'maskgrow', 'maskshrinkgrow',
        'useinpaintingencode', 'initimagerecompositemask', 'unsamplepprompt', 'zeronegative',
        'seamlesstileable', 'cascadelatentcompression', 'sd3textencs',
        'fluxguidancescale', 'fluxdisableguidance', 'clipstopatlayer',
        'vaetilesize', 'vaetileoverlap', 'removebackground', 'automaticvae',
        'modelspecificenhancements'
    ],

    incompatibleFlags: [
        'sampling', 'refiners', 'controlnet', 'variation_seed', 'video',
        'autowebui', 'comfyui', 'frameinterps', 'ipadapter', 'sdxl',
        'cascade', 'sd3', 'seamless', 'freeu', 'teacache', 'text2video',
        'yolov8', 'aitemplate', 'endstepsearly', 'dynamic_thresholding',
        'flux-dev', 'zero_negative', 'sdcpp'
    ],

    // Core parameter groups that are local-only and should be hidden for all API models
    // Child groups are caught automatically by the parent-chain walk (e.g. controlnettwo via controlnet)
    // NOTE: 'resolution' is intentionally NOT here - BFL models need width/height from that group
    coreGroupsToHide: [
        'refineupscale',        // Refine / Upscale (+ child refinerparamoverrides)
        'controlnet',           // ControlNet (+ children controlnettwo, controlnetthree)
        'swarminternal',        // Swarm Internal (BatchSize, VAE format, wildcards, etc.)
        'advancedvideo',        // Advanced Video (+ child videoobscureoptions)
        'videoextend',          // Video Extend
        'advancedmodeladdons',  // Advanced Model Addons (VAE, LoRAs, CLIP models, etc.)
        'magicpromptautoenable',// Magic Prompt Auto Enable (extension)
        'dynamicthresholding',  // Dynamic Thresholding (extension)
        'regionalprompting',    // Regional Prompting (+ child segments)
        'segmentrefining',      // Segment Refining
        'segmentparamoverrides',// Segment Param Overrides
        'advancedsampling',     // Advanced Sampling
        // NOTE: 'initimage' intentionally NOT here - BFL models use Init Image for image_prompt/input_image
        'freeu',                // FreeU
        'texttovideo',          // Text to Video (local video gen)
        'texttoaudio',          // Text to Audio
        'alternateguidance'     // Alternate Guidance
        // NOTE: 'sampling', 'variation', 'resolution' are NOT here - they auto-hide via
        // incompatibleFlags, and individual params (steps, width, height) need to be
        // selectively shown for some BFL models via coreParamsToShow.
    ],

    /// True if a param's feature flag belongs to this extension (a provider id or any model-level flag).
    isExtensionFlag(flag) {
        if (!flag || typeof flag !== 'string') {
            return false;
        }
        const known = this.allApiFlags;
        return flag.split(',').map(f => f.trim()).some(f => known.includes(f));
    },

    get providerIds() {
        return Object.keys(this.providers);
    },

    /// Every model-level flag the extension can set: the static per-provider lists plus every flag that appears in the
    /// served capability map. Families add flags (fal_nb2_params, fal_img_size, ...) that are not in the static lists,
    /// so without the union they were never cleared when switching models and parameters piled up.
    get allModelFlags() {
        const flags = new Set(Object.values(this.providers).flat());
        for (const cap of Object.values(this.capabilities || {})) {
            for (const flag of (cap.flags || [])) {
                flags.add(flag);
            }
        }
        return [...flags];
    },

    get allApiFlags() {
        return [...this.providerIds, ...this.allModelFlags];
    },

    getActiveModelFlags(curArch, modelName) {
        // Declared capabilities win over any name-based guessing.
        const cap = this.capabilityFor(modelName);
        if (cap && cap.flags) {
            return cap.flags;
        }
        if (curArch == 'api_cloud_audio') {
            return [];
        }
        if (curArch === 'fal_api') return this.getFalModelFlags(modelName);
        if (curArch === 'bfl_api') return this.getBflModelFlags(modelName);
        if (curArch === 'ideogram_api') return this.getIdeogramModelFlags(modelName);
        if (curArch === 'google_api') return this.getGoogleModelFlags(modelName);
        if (curArch === 'openai_api') return this.getOpenAIModelFlags(modelName);
        const patterns = this.modelPatterns[curArch];
        if (!patterns) return this.providers[curArch] || [];
        for (const { pattern, flag } of patterns) {
            if (modelName.includes(pattern)) return [flag];
        }
        return this.providers[curArch] || [];
    },

    getGoogleModelFlags(modelName) {
        let flags = [];
        if (modelName.includes('gemini-3.1-flash-image') || modelName.includes('gemini-3.1-flash-lite-image') || modelName.includes('gemini-nano-banana-2.1') || modelName.includes('gemini-3-pro-image')) {
            flags.push('google_gemini3_params');
        }
        else if (modelName.includes('gemini-2.5-flash-image')) {
            flags.push('google_gemini_params');
        }
        return flags;
    },

    getOpenAIModelFlags(modelName) {
        let flags = [];
        // Model-specific flag (gpt-image-2.5-* IDs also match 'gpt-image-2')
        if (modelName.includes('gpt-image-2')) flags.push('gpt-image-2_params');
        if (modelName.includes('gpt-image-')) flags.push('gpt_image_params');
        flags.push('openai_image_size');
        return flags;
    },

    getIdeogramModelFlags(modelName) {
        let flags = [];
        if (modelName.includes('ideogram-4-')) { flags.push('ideogram_v46_params', 'ideogram_copyright'); return flags; }
        if (modelName.includes('V_4')) { flags.push('ideogram_v4_params', 'ideogram_copyright'); return flags; }
        if (modelName.includes('V_3')) flags.push('ideogram_v3_params');
        else if (modelName.includes('V_2_TURBO')) flags.push('ideogram_v2_params');
        else if (modelName.includes('V_2')) flags.push('ideogram_v2_params');
        else if (modelName.includes('V_1')) flags.push('ideogram_v1_params');
        flags.push('ideogram_aspect');
        // Style and color palette: V2+ only (not V1)
        if (!modelName.includes('V_1')) flags.push('ideogram_style');
        return flags;
    },

    // BFL capability-based flags per model (returns multiple flags)
    // Fallback only, used when the capability map did not load. Mirrors the BFL flags in ModelCapabilities.cs.
    getBflModelFlags(modelName) {
        if (modelName.includes('flux-pro-1.1-ultra')) return ['flux_ultra_params', 'bfl_prompt_enhance'];
        if (modelName.includes('flux-pro-1.1')) return ['flux_pro_params', 'bfl_prompt_enhance'];
        if (modelName.includes('flux-dev')) return ['flux_dev_params', 'fal_img_steps', 'bfl_prompt_enhance'];
        if (modelName.includes('flux-kontext-pro')) return ['flux_kontext_pro_params', 'bfl_prompt_enhance'];
        if (modelName.includes('flux-kontext-max')) return ['flux_kontext_max_params', 'bfl_prompt_enhance'];
        if (modelName.includes('flux-2-pro')) return ['flux_2_pro_params'];
        if (modelName.includes('flux-2-max')) return ['flux_2_max_params'];
        if (modelName.includes('flux-2-flex')) return ['flux_2_flex_params', 'flux_dev_params', 'fal_img_steps'];
        if (modelName.includes('flux-2-klein')) return ['flux_2_klein_params'];
        if (modelName.includes('flux-3-video')) return ['bfl_flux3_params', 'fal_flux3_params', 'fal_video_audio'];
        return [];
    },

    getFalModelFlags(modelName) {
        if (!modelName || !modelName.startsWith('API Models/Fal/')) {
            return ['fal_t2i_params'];
        }
        if (modelName.includes('/Utility/')) {
            return ['fal_utility_params'];
        }
        let isVideo = modelName.endsWith('-t2v') || modelName.endsWith('-i2v') || modelName.endsWith('-ref2v');
        if (!isVideo) {
            if (modelName.includes('/Mochi/')) isVideo = true;
            if (modelName.includes('grok-imagine-video-edit')) isVideo = true;
        }
        if (isVideo) {
            if (modelName.includes('/Kling/')) return ['fal_kling_video_params'];
            if (modelName.includes('/Google/') && modelName.includes('veo')) return ['fal_veo_video_params'];
            if (modelName.includes('seedance') && modelName.includes('2.0')) {
                if (modelName.includes('ref2v')) return ['fal_seedance2_video_params', 'fal_seedance_ref_params'];
                return ['fal_seedance2_video_params'];
            }
            if (modelName.includes('seedance') && modelName.includes('1.0')) return ['fal_seedance1_video_params'];
            if (modelName.includes('/MiniMax/')) return ['fal_minimax_video_params'];
            return ['fal_video_params'];
        }
        let flags = [];
        let isEdit = this.isFalEditModel(modelName);
        if (isEdit) flags.push('fal_i2i_params');
        if (modelName.includes('flux-pro-ultra')) {
            flags.push('fal_aspect_image');
            return flags;
        }
        if (modelName.includes('/Kling/') && modelName.includes('kling-image')) {
            flags.push('fal_aspect_image', 'fal_resolution_image');
            return flags;
        }
        if (modelName.includes('nano-banana-pro')) {
            flags.push('fal_aspect_image', 'fal_resolution_image');
            return flags;
        }
        if (modelName.includes('/Grok/grok-imagine-image') && !modelName.includes('-video')) {
            flags.push('fal_aspect_image');
            return flags;
        }
        if (modelName.includes('/MiniMax/minimax-image')) {
            flags.push('fal_aspect_image');
            return flags;
        }
        if (modelName.includes('/Bria/bria-fibo') && !modelName.includes('-edit')) {
            flags.push('fal_aspect_image', 'fal_t2i_params');
            return flags;
        }
        if (modelName.includes('/ImagineArt/')) {
            flags.push('fal_aspect_image');
            return flags;
        }
        if (modelName.includes('/Recraft/')) {
            flags.push('fal_recraft_params');
            return flags;
        }
        flags.push('fal_t2i_params');
        return flags;
    },

    isFalEditModel(modelName) {
        if (modelName.endsWith('-edit')) return true;
        if (modelName.endsWith('-i2i')) return true;
        if (modelName.includes('kontext')) return true;
        // Dual models that support both t2i and editing (image input optional)
        if (modelName.includes('seedream')) return true;
        if (modelName.includes('omnigen')) return true;
        return false;
    },

    shouldShowCoreParam(curArch, modelName, paramId) {
        // Declared capabilities decide image input: covers reference models (UNO, InstantCharacter)
        // and -ref2v models that the old name patterns never matched.
        const cap = this.capabilityFor(modelName);
        if (cap && paramId === 'initimage') {
            return cap.init_image === true;
        }
        if (cap && paramId === 'batchsize') {
            // Batch Size is images-per-API-call. Swarm's Images param is separate calls and is handled by Swarm.
            return cap.supports_batch === true;
        }
        if (cap && paramId === 'cfgscale') {
            return (cap.flags || []).includes('fal_t2i_params');
        }
        if (cap && paramId === 'steps') {
            // Some models take steps without any guidance scale (Z-Image), so the two are gated separately.
            const flags = cap.flags || [];
            return flags.includes('fal_t2i_params') || flags.includes('fal_img_steps');
        }
        if (curArch === 'fal_api') {
            const flags = this.getFalModelFlags(modelName);
            if (['steps', 'cfgscale'].includes(paramId) && flags.includes('fal_t2i_params')) return true;
            if (paramId === 'initimage' && flags.includes('fal_i2i_params')) return true;
        }
        if (curArch === 'ideogram_api' && modelName.includes('V_4')) {
            // V4 has no seed or mask input; Init Image drives the /remix route
            return paramId === 'initimage';
        }
        const providerConfig = this.coreParamsToShow[curArch];
        if (!providerConfig) return false;
        if (providerConfig['*'] && providerConfig['*'].includes(paramId)) {
            return true;
        }
        const sortedPatterns = Object.keys(providerConfig)
            .filter(p => p !== '*')
            .sort((a, b) => b.length - a.length);
        for (const pattern of sortedPatterns) {
            if (modelName.includes(pattern)) {
                return providerConfig[pattern].includes(paramId);
            }
        }
        return false;
    }
};

featureSetChangers.push(() => {
    if (!gen_param_types) {
        return [[], []];
    }

    const curArch = currentModelHelper.curArch;
    const modelName = currentModelHelper.curModel || '';
    const isApiModel = APIBackendsConfig.providerIds.includes(curArch);
    let sound = curArch == 'api_cloud_audio';
    document.documentElement.classList.toggle('api-sound-selected', sound);

    for (let param of gen_param_types) {
        if (APIBackendsConfig.coreParamsToHide.includes(param.id) || param.id == 'images') {
            if (isApiModel && (param.id != 'images' || sound)) {
                if (!param.hasOwnProperty('original_feature_flag_api')) {
                    param.original_feature_flag_api = param.feature_flag;
                }
                const shouldShow = APIBackendsConfig.shouldShowCoreParam(curArch, modelName, param.id);
                if (shouldShow) {
                    // Clear feature flag entirely so the param is always visible
                    // (restoring original would fail if original flag like "sampling" is incompatible)
                    param.feature_flag = null;
                } else {
                    param.feature_flag = '__api_incompatible__';
                }
            } else if (param.hasOwnProperty('original_feature_flag_api')) {
                param.feature_flag = param.original_feature_flag_api;
                delete param.original_feature_flag_api;
            }
        }
        let inHiddenGroup = false;
        let currentGroup = param.group;
        while (currentGroup) {
            if (APIBackendsConfig.coreGroupsToHide.includes(currentGroup.id)) {
                inHiddenGroup = true;
                break;
            }
            currentGroup = currentGroup.parent;
        }
        if (inHiddenGroup) {
            // The extension registers its own video params inside Swarm's local-only video groups; those must stay
            // controlled by their own feature flags rather than being hidden with the rest of the group.
            const groupFlag = param.hasOwnProperty('original_feature_flag_api_group') ? param.original_feature_flag_api_group : param.feature_flag;
            const isExtensionParam = APIBackendsConfig.isExtensionFlag(groupFlag);
            if (isApiModel && !isExtensionParam) {
                if (!param.hasOwnProperty('original_feature_flag_api_group')) {
                    param.original_feature_flag_api_group = param.feature_flag;
                }
                param.feature_flag = '__api_incompatible__';
            } else if (param.hasOwnProperty('original_feature_flag_api_group')) {
                param.feature_flag = param.original_feature_flag_api_group;
                delete param.original_feature_flag_api_group;
            }
        }
    }
    if (!isApiModel) {
        return [[], APIBackendsConfig.allApiFlags];
    }
    const activeModelFlags = APIBackendsConfig.getActiveModelFlags(curArch, modelName);
    const otherProviderIds = APIBackendsConfig.providerIds.filter(id => id !== curArch);
    // Every model flag that is not active for this model is removed, whichever provider or family set it.
    const inactiveModelFlags = APIBackendsConfig.allModelFlags.filter(f => !activeModelFlags.includes(f));
    const removeFlags = [
        ...APIBackendsConfig.incompatibleFlags,
        ...otherProviderIds,
        ...inactiveModelFlags
    ];
    const addFlags = ['prompt', curArch, ...activeModelFlags];
    if (curArch == 'api_cloud_audio') {
        removeFlags.push('images');
    }
    else {
        addFlags.push('images');
    }
    return [addFlags, removeFlags];
});

// Keep the authorization out of form state. Only a deliberate click adds it to this one Generate call.
function installFalSoundButton(groupId, family, control, label, approval, read) {
    let group = document.getElementById('input_group_content_' + groupId);
    if (!group || group.querySelector('.api-paid-sound')) {
        return;
    }
    let button = document.createElement('button');
    button.type = 'button';
    button.className = 'basic-button api-paid-sound';
    button.innerText = translate(label);
    button.onclick = event => {
        let name = currentModelHelper.curModel;
        let param = gen_param_types.find(p => p.id == control);
        if (!event.isTrusted || button.disabled || !param || !isParamEnabled(param)
            || currentModelHelper.curArch != 'api_cloud_audio' || APIBackendsConfig.capabilityFor(name)?.family != family) {
            return;
        }
        let request = read(document.getElementById('input_' + control).value);
        if (!request) {
            return;
        }
        button.disabled = true;
        try {
            if (!confirm(request.notice)) {
                return;
            }
            let id = Array.from(crypto.getRandomValues(new Uint8Array(16)), b => b.toString(16).padStart(2, '0')).join('');
            mainGenHandler.doGenerate({
                model: name, images: 1, batchsize: 1, automaticvae: null, ...request.values,
                falsoundapproval: approval + ':' + Math.floor(Date.now() / 1000) + ':' + id
            });
        }
        finally {
            setTimeout(updateButton, 1000);
        }
    };
    let toggle = document.getElementById(group.id + '_toggle');
    let updateButton = () => { button.disabled = !toggle?.checked; };
    toggle?.addEventListener('change', updateButton);
    updateButton();
    group.appendChild(button);
}

postParamBuildSteps.push(() => {
    installFalSoundButton('cloudsoundeffects', 'audio.fal_sfx', 'falsoundseconds', 'Generate paid sound once', 'pay-fal', value => {
        let seconds = Number(value);
        if (!Number.isFinite(seconds) || seconds < 0.5 || seconds > 30) {
            showError(translate('Choose a sound duration between 0.5 and 30 seconds.'));
            return;
        }
        return {
            values: { falsoundseconds: seconds },
            notice: translate('Send the prompt to fal for one paid ElevenLabs sound effect? Duration in seconds') + ' ' + seconds
        };
    });
    installFalSoundButton('cloudspeech', 'audio.fal_speech', 'falspeechvoice', 'Generate paid speech once', 'pay-fal-speech', voice => ({
        values: { falspeechvoice: voice },
        notice: translate('Send the prompt to fal for paid ElevenLabs speech? Billed by character. Voice') + ' ' + voice
    }));
    installFalSoundButton('cloudmusic', 'audio.fal_music', 'falmusicseconds', 'Generate paid music once', 'pay-fal-music', value => {
        let seconds = Number(value);
        if (!Number.isInteger(seconds) || seconds < 3 || seconds > 60) {
            showError(translate('Choose a whole number of seconds between 3 and 60.'));
            return;
        }
        let instrumental = document.getElementById('input_falinstrumental').checked;
        return {
            values: { falmusicseconds: seconds, falinstrumental: instrumental },
            notice: translate('Send the prompt to fal for paid ElevenLabs music? Billing rounds up to a whole minute. Duration in seconds') + ' ' + seconds
        };
    });
});
hideParamCallbacks.push(() => {
    // An invisible parameter still participates in getGenInput unless explicitly excluded.
    for (let param of gen_param_types || []) {
        if (param.id == 'falsoundapproval' || (currentModelHelper.curArch == 'api_cloud_audio'
            && param.id == 'negativeprompt')) {
            param.feature_missing = true;
        }
    }
});
backendsRevisedCallbacks.push(() => {
    for (let setting of document.querySelectorAll('#backends_list input[data-name="EnableFalAudio" i]')) {
        let field = setting.closest('.auto-input');
        if (field && !field.parentNode.querySelector('.api-audio-heading')) {
            let heading = document.createElement('strong');
            heading.className = 'api-audio-heading';
            heading.innerText = translate('Cloud Audio (paid)');
            field.before(heading);
        }
    }
});

if (typeof addModelChangeCallback === 'function') {
    addModelChangeCallback(() => {
        if (currentModelHelper.curArch == 'api_cloud_audio' && !APIBackendsConfig.capabilityFor(currentModelHelper.curModel)) {
            loadAPIBackendCapabilities();
        }
        console.log(`[api-backends] Model changed to: ${currentModelHelper.curArch} (${currentModelHelper.curModel})`);
        reviseBackendFeatureSet();
        hideUnsupportableParams();
    });
}

// Load the declared model capabilities, then apply them. If this fails the extension still works via the
// name-pattern fallbacks, just without the fixes that depend on declared data.
function loadAPIBackendCapabilities() {
    if (typeof genericRequest !== 'function') {
        return;
    }
    genericRequest('APIBackendsListModelCapabilities', {}, data => {
        if (!data || !data.models) {
            console.warn('[api-backends] capability map missing from response, falling back to name patterns');
            return;
        }
        APIBackendsConfig.capabilities = data.models;
        document.dispatchEvent(new CustomEvent('api-backends-lyria', { detail: data.lyria === true }));
        console.log(`[api-backends] loaded capabilities for ${Object.keys(data.models).length} models`);
        reviseBackendFeatureSet();
        hideUnsupportableParams();
    }, 0, err => {
        console.warn('[api-backends] failed to load capability map, falling back to name patterns:', err);
    });
}

setTimeout(() => {
    console.log('[api-backends] Initial parameter setup starting');
    loadAPIBackendCapabilities();
    reviseBackendFeatureSet();
    hideUnsupportableParams();
}, 500);

(function() {
    const style = document.createElement('style');
    style.textContent = `
        /* Core keeps these group headers visible even when every control is unavailable. */
        .api-sound-selected #auto-group-controlnet, .api-sound-selected #auto-group-advancedvideo {
            display: none !important;
        }
        #backends_list .auto-checkbox {
            -webkit-appearance: none;
            appearance: none;
            width: 2.5em;
            height: 1.25em;
            margin-left: 0.4rem;
            background-color: var(--toggle-background);
            background-image: url("data:image/svg+xml,%3csvg xmlns='http://www.w3.org/2000/svg' viewBox='-4 -4 8 8'%3e%3ccircle r='3' fill='%234b4b4b'/%3e%3c/svg%3e");
            background-size: contain;
            background-position: left center;
            background-repeat: no-repeat;
            border-radius: 2em;
            border: none;
            cursor: pointer;
            transition: background-position 0.15s ease-in-out, background-color 0.15s ease-in-out;
            vertical-align: middle;
        }
        #backends_list .auto-checkbox:checked {
            background-color: var(--emphasis);
            background-position: right center;
            background-image: url("data:image/svg+xml,%3csvg xmlns='http://www.w3.org/2000/svg' viewBox='-4 -4 8 8'%3e%3ccircle r='3' fill='%23fff'/%3e%3c/svg%3e");
        }
        #backends_list .auto-checkbox:focus {
            outline: 2px solid var(--emphasis);
            outline-offset: 2px;
        }
    `;
    document.head.appendChild(style);
})();
