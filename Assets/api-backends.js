/**
 * API Backends Feature Handler for SwarmUI
 * Integrates API-based image generation services with SwarmUI's feature system.
 */

let APIBackendsConfig = {
    capabilities: {},
    selectedApiModel: null,
    providerIds: ['openai_api', 'ideogram_api', 'bfl_api', 'grok_api', 'google_api', 'fal_api'],

    knownFlags: new Set(),

    /** Cache the flags once per session, outside Swarm's periodic visibility updates. */
    setCapabilities(models) {
        this.capabilities = models;
        this.knownFlags = new Set(this.providerIds);
        for (let entry of Object.values(models)) {
            for (let flag of entry.flags) {
                this.knownFlags.add(flag);
            }
        }
    },

    /** Look up the declaration for the selected model, including its full provider path. */
    capabilityFor(modelName) {
        return this.capabilities[modelName];
    },

    coreParamsToHide: [
        'steps', 'cfgscale', 'width', 'height', 'sidelength', 'aspectratio',
        'seed', 'batchsize', 'initimage', 'initimagecreativity', 'initimageresettonorm',
        'initimagenoise', 'maskimage', 'maskblur', 'maskgrow', 'maskshrinkgrow',
        'useinpaintingencode', 'initimagerecompositemask', 'unsamplepprompt', 'zeronegative',
        'seamlesstileable', 'cascadelatentcompression', 'sd3textencs',
        'fluxguidancescale', 'fluxdisableguidance', 'clipstopatlayer',
        'vaetilesize', 'vaetileoverlap', 'removebackground', 'automaticvae',
        'modelspecificenhancements', 'altresolutionheightmult', 'rawresolution',
        'outputintermediateimages', 'justloadmodel', 'noseedincrement'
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
    ],

    /** Apply the model's declared controls before Swarm computes visibility and generation inputs. */
    revise() {
        if (!gen_param_types) {
            return [[], []];
        }
        let arch = currentModelHelper.curArch;
        let isApi = this.providerIds.includes(arch);
        let model = isApi ? this.capabilityFor(currentModelHelper.curModel) : null;
        let known = this.knownFlags;
        // Two models can share feature flags but use different core controls, e.g. text and edit.
        if (this.selectedApiModel != (model ?? null)) {
            this.selectedApiModel = model ?? null;
            scheduleParamUnsupportUpdate();
        }
        for (let param of gen_param_types) {
            if (Object.hasOwn(param, 'original_feature_flag_api')) {
                param.feature_flag = param.original_feature_flag_api;
                delete param.original_feature_flag_api;
            }
            if (!isApi) {
                continue;
            }
            // A supported core control can otherwise inherit a local-only feature flag.
            if (this.coreParamsToHide.includes(param.id)) {
                param.original_feature_flag_api = param.feature_flag;
                param.feature_flag = model?.core_params?.includes(param.id) ? null : '__api_incompatible__';
                continue;
            }
            let flags = param.feature_flag?.split(',') || [];
            if (flags.some(flag => known.has(flag))) {
                continue;
            }
            // Leave Swarm's backend features intact for the next local model.
            if (flags.some(flag => this.incompatibleFlags.includes(flag))) {
                param.original_feature_flag_api = param.feature_flag;
                param.feature_flag = '__api_incompatible__';
                continue;
            }
            for (let group = param.group; group; group = group.parent) {
                if (this.coreGroupsToHide.includes(group.id)) {
                    param.original_feature_flag_api = param.feature_flag;
                    param.feature_flag = '__api_incompatible__';
                    break;
                }
            }
        }
        if (!isApi) {
            return [[], [...known]];
        }
        let active = [arch, ...(model?.flags || [])];
        return [active, [...known].filter(flag => !active.includes(flag))];
    }
};

featureSetChangers.push(() => APIBackendsConfig.revise());

// The session cookie can still refer to the previous server until Swarm finishes GetNewSession.
sessionReadyCallbacks.push(() => {
    genericRequest('APIBackendsListModelCapabilities', {}, data => {
        APIBackendsConfig.setCapabilities(data.models);
        reviseBackendFeatureSet();
        hideUnsupportableParams();
    });
});
