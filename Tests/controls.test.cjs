// Run with node --test Tests/controls.test.cjs and playwright-core plus Chromium installed.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const { join } = require('node:path');
const { chromium } = require('playwright-core');

async function fixture(t) {
    let browser = await chromium.launch();
    t.after(() => browser.close());
    let page = await browser.newPage();
    page.setDefaultTimeout(5000);
    let errors = [];
    page.on('pageerror', error => errors.push(error.message));
    t.after(() => assert.deepEqual(errors, []));
    await page.setContent(`<script>
        let featureSetChangers = [], currentModelHelper = {}, gen_param_types = [{id:'steps', feature_flag:'sampling'}];
        function reviseBackendFeatureSet() {}
        function hideUnsupportableParams() {}
    </script>`);
    await page.addScriptTag({ path: join(__dirname, '../Assets/api-backends.js') });
    return page;
}

test('fal video and local Generate controls switch without AudioLab', async t => {
    let page = await fixture(t);
    let result = await page.evaluate(() => {
        let model = 'API Models/Fal/test';
        APIBackendsConfig.capabilities = { [model]: { modality: 'video', flags: ['fal_video_audio'] } };
        currentModelHelper = {curArch:'fal_api', curModel:model};
        let [active] = featureSetChangers[0]();
        currentModelHelper = {curArch:'sdxl', curModel:'local'};
        let [,removed] = featureSetChangers[0]();
        return [active.includes('fal_video_audio'), removed.includes('fal_video_audio'), gen_param_types[0].feature_flag];
    });
    assert.deepEqual(result, [true, true, 'sampling']);
});
