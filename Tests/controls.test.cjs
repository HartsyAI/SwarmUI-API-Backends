// Run with node --test Tests/controls.test.cjs and playwright-core plus Chromium installed.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const { existsSync, readdirSync } = require('node:fs');
const { join } = require('node:path');
const { chromium } = require('playwright-core');

test('API models use Generate without adding separate Swarm tabs', () => {
    let folder = join(__dirname, '../Tabs/Text2Image');
    let tabs = existsSync(folder) ? readdirSync(folder).filter(name => /\.html$/i.test(name)) : [];
    assert.deepEqual(tabs, []);
});

async function fixture(t, beforeLoad) {
    let browser = await chromium.launch();
    t.after(() => browser.close());
    let page = await browser.newPage();
    page.setDefaultTimeout(5000);
    let errors = [];
    page.on('pageerror', error => errors.push(error.message));
    t.after(() => assert.deepEqual(errors, []));
    await page.setContent(`<script>
        let sessionReadyCallbacks = [], featureSetChangers = [], currentModelHelper = {}, gen_param_types = [{id:'steps', feature_flag:'sampling'}];
        function reviseBackendFeatureSet() {}
        function hideUnsupportableParams() {}
        let refreshes = 0;
        function scheduleParamUnsupportUpdate() { refreshes++; }
    </script>`);
    await beforeLoad?.(page);
    await page.addScriptTag({ path: join(__dirname, '../Assets/api-backends.js') });
    return page;
}

test('capabilities wait for the new Swarm session even with a stale cookie', async t => {
    let page = await fixture(t, async page => {
        await page.clock.install();
        await page.evaluate(() => {
            window.session_id = 'stale';
            window.requests = [];
            window.genericRequest = (route, body, done) => {
                requests.push([route, session_id]);
                done({ models: { sample: { flags: ['fal_video_audio'] } } });
            };
        });
    });
    await page.clock.fastForward(5000);
    assert.deepEqual(await page.evaluate(() => requests), []);
    await page.evaluate(() => {
        session_id = 'fresh';
        for (let callback of sessionReadyCallbacks) {
            callback();
        }
    });
    assert.deepEqual(await page.evaluate(() => requests), [['APIBackendsListModelCapabilities', 'fresh']]);
    assert.deepEqual(await page.evaluate(() => APIBackendsConfig.capabilityFor('sample').flags), ['fal_video_audio']);
});

test('fal video and local Generate controls switch and restore local flags', async t => {
    let page = await fixture(t);
    let result = await page.evaluate(() => {
        let model = 'API Models/Fal/test';
        APIBackendsConfig.setCapabilities({ [model]: { modality: 'video', flags: ['fal_video_audio'] } });
        currentModelHelper = {curArch:'fal_api', curModel:model};
        let [active] = featureSetChangers[0]();
        currentModelHelper = {curArch:'sdxl', curModel:'local'};
        let [,removed] = featureSetChangers[0]();
        return [active.includes('fal_video_audio'), removed.includes('fal_video_audio'), gen_param_types[0].feature_flag];
    });
    assert.deepEqual(result, [true, true, 'sampling']);
});

test('editing uses core mask and batch controls and leaves ACE-Step intact', async t => {
    let page = await fixture(t);
    let result = await page.evaluate(() => {
        let edit = 'API Models/Fal/Ideogram/ideogram-v3-edit';
        APIBackendsConfig.setCapabilities({
            [edit]: { flags: ['fal_img_safety'], core_params: ['initimage', 'maskimage', 'batchsize'] }
        });
        gen_param_types.push(
            {id:'maskimage', group:{id:'initimage'}, feature_flag:'comfyui'},
            {id:'batchsize', group:{id:'swarminternal'}, feature_flag:null},
            {id:'lyrics', group:{id:'texttoaudio'}, feature_flag:'audio_ace_inputs'},
            {id:'localcontrol', feature_flag:'controlnet'},
            {id:'donotsave', group:{id:'swarminternal'}, feature_flag:null},
            {id:'unsamplerprompt', group:{id:'initimage'}, feature_flag:null},
            {id:'audiosilentprefixduration', group:{id:'otherfixes'}, feature_flag:null},
            {id:'textencodedimage', group:{id:'imageprompting'}, feature_flag:null}
        );
        let flags = () => gen_param_types.map(p => p.feature_flag);
        let original = flags();
        currentModelHelper = {curArch:'fal_api', curModel:edit};
        featureSetChangers[0]();
        let [, removed] = featureSetChangers[0]();
        let editing = flags();
        currentModelHelper = {curArch:'ace-step-1_5', curModel:'local-audio'};
        let [, hidden] = featureSetChangers[0]();
        return {original, editing, restored:flags(), removed, hidden};
    });
    let hidden = '__api_incompatible__';
    assert.deepEqual(result.editing, [hidden, null, null, hidden, hidden, null, hidden, hidden, hidden]);
    assert.deepEqual(result.restored, result.original);
    assert.ok(!result.removed.includes('controlnet'));
    assert.ok(!result.hidden.includes('audio_ace_inputs'));
    assert.ok(result.hidden.includes('fal_img_safety'));
});

test('switching between text and edit models refreshes shared controls once per change', async t => {
    let page = await fixture(t);
    let result = await page.evaluate(() => {
        APIBackendsConfig.setCapabilities({
            text: { flags: ['fal_aspect_image'], core_params: [] },
            edit: { flags: ['fal_aspect_image'], core_params: ['initimage'] }
        });
        gen_param_types = [{id:'initimage', feature_flag:null}];
        currentModelHelper = {curArch:'fal_api', curModel:'text'};
        featureSetChangers[0]();
        let before = gen_param_types[0].feature_flag;
        currentModelHelper.curModel = 'edit';
        featureSetChangers[0]();
        featureSetChangers[0]();
        return [before, gen_param_types[0].feature_flag, refreshes];
    });
    assert.deepEqual(result, ['__api_incompatible__', null, 2]);
});
