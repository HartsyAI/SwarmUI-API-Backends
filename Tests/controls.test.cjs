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
        let hideParamCallbacks = [], postParamBuildSteps = [], backendsRevisedCallbacks = [], featureSetChangers = [], currentModelHelper = {}, gen_param_types = [{id:'steps', feature_flag:'sampling'}];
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

test('only a confirmed button click can authorize a single sound', async t => {
    let page = await fixture(t);
    await page.evaluate(() => {
        window.translate = s => s;
        window.calls = [];
        window.mainGenHandler = {doGenerate: args => calls.push(args)};
        window.isParamEnabled = () => true;
        document.body.innerHTML = '<div id="input_group_content_cloudsoundeffects"><input id="input_falsoundseconds" value="1.5">' +
            '<input type="checkbox" id="input_group_content_cloudsoundeffects_toggle"></div>';
        gen_param_types.push({id:'images',feature_flag:null}, {id:'falsoundseconds'}, {id:'falsoundapproval'});
        currentModelHelper = {curModel:'sample', curArch:'api_cloud_audio'};
        postParamBuildSteps[0]();
        postParamBuildSteps[0]();
    });
    let button = page.locator('.api-paid-sound');
    assert.equal(await button.count(), 1);
    assert.ok(await button.isDisabled());
    await page.locator('input[type=checkbox]').check();
    let flags = await page.evaluate(() => featureSetChangers[0]()[0]);
    assert.ok(!flags.includes('api_fal_sfx'));
    await button.click();
    assert.equal(await page.evaluate(() => calls.length), 0);
    await page.evaluate(() => {
        APIBackendsConfig.capabilities = { sample: {family:'audio.fal_sfx', flags:['api_fal_sfx']} };
        featureSetChangers[0]();
        hideParamCallbacks[0]();
    });
    assert.ok(await page.evaluate(() => gen_param_types.find(p => p.id == 'falsoundapproval').feature_missing));
    page.once('dialog', d => d.dismiss());
    await button.click();
    assert.equal(await page.evaluate(() => calls.length), 0);
    page.once('dialog', d => d.accept());
    await button.click();
    assert.ok(await button.isDisabled());
    let calls = await page.evaluate(() => window.calls);
    assert.equal(calls.length, 1);
    assert.match(calls[0].falsoundapproval, /^pay-fal:[0-9]+:[a-f0-9]{32}$/);
    assert.deepEqual([calls[0].images, calls[0].batchsize, calls[0].falsoundseconds], [1, 1, 1.5]);
    for (let arch of ['fal_api', 'kokoro_tts', 'sdxl']) {
        let result = await page.evaluate(arch => {
            currentModelHelper = {curArch:arch, curModel:'other'};
            let [, removed] = featureSetChangers[0]();
            return [removed.includes('api_fal_sfx'), gen_param_types.find(p => p.id == 'images').feature_flag];
        }, arch);
        assert.deepEqual(result, [true, null]);
    }
});

test('speech requires the matching model and confirms the selected preset voice', async t => {
    let page = await fixture(t);
    await page.evaluate(() => {
        window.translate = s => s;
        window.calls = [];
        window.mainGenHandler = {doGenerate: args => calls.push(args)};
        window.isParamEnabled = () => true;
        document.body.innerHTML = '<div id="input_group_content_cloudspeech"><select id="input_falspeechvoice"><option>Aria</option></select>' +
            '<input type="checkbox" checked id="input_group_content_cloudspeech_toggle"></div>';
        gen_param_types.push({id:'falspeechvoice'});
        currentModelHelper = {curModel:'other', curArch:'api_cloud_audio'};
        APIBackendsConfig.capabilities = { speech: {family:'audio.fal_speech', flags:['api_fal_speech']} };
        postParamBuildSteps[0]();
    });
    let button = page.getByText('Generate paid speech once');
    await button.click();
    await page.evaluate(() => currentModelHelper.curModel = 'speech');
    page.once('dialog', d => d.dismiss());
    await button.click();
    assert.equal(await page.evaluate(() => calls.length), 0);
    let notice;
    page.once('dialog', d => { notice = d.message(); return d.accept(); });
    await button.click();
    assert.match(notice, /Aria/);
    let calls = await page.evaluate(() => window.calls);
    assert.equal(calls.length, 1);
    assert.equal(calls[0].falspeechvoice, 'Aria');
    assert.equal(calls[0].falsoundseconds, undefined);
    assert.match(calls[0].falsoundapproval, /^pay-fal-speech:[0-9]+:[a-f0-9]{32}$/);
});

test('music confirms rounded billing and submits one short instrumental', async t => {
    let page = await fixture(t);
    await page.evaluate(() => {
        window.translate = s => s;
        window.calls = [];
        window.mainGenHandler = {doGenerate: args => calls.push(args)};
        window.isParamEnabled = () => true;
        window.showError = msg => window.error = msg;
        document.body.innerHTML = '<div id="input_group_content_cloudmusic"><input id="input_falmusicseconds" value="3.5">' +
            '<input type="checkbox" checked id="input_falinstrumental"><input type="checkbox" checked id="input_group_content_cloudmusic_toggle"></div>';
        gen_param_types.push({id:'falmusicseconds'}, {id:'falinstrumental'});
        currentModelHelper = {curModel:'music', curArch:'api_cloud_audio'};
        APIBackendsConfig.capabilities = { music: {family:'audio.fal_music', flags:['api_fal_music']} };
        postParamBuildSteps[0]();
    });
    let button = page.getByText('Generate paid music once');
    await button.click();
    assert.match(await page.evaluate(() => window.error), /whole number/);
    await page.locator('#input_falmusicseconds').fill('15');
    page.once('dialog', d => d.dismiss());
    await button.click();
    assert.equal(await page.evaluate(() => calls.length), 0);
    let notice;
    page.once('dialog', d => { notice = d.message(); return d.accept(); });
    await button.click();
    assert.match(notice, /rounds up to a whole minute.*15/);
    let calls = await page.evaluate(() => window.calls);
    assert.equal(calls.length, 1);
    assert.equal(calls[0].falmusicseconds, 15);
    assert.equal(calls[0].falinstrumental, true);
    assert.match(calls[0].falsoundapproval, /^pay-fal-music:[0-9]+:[a-f0-9]{32}$/);
});

test('fal assets asks once, separates input modes and keeps the original files', async t => {
    let page = await fixture(t);
    let html = require('node:fs').readFileSync(join(__dirname, '../Tabs/Text2Image/Fal Assets.html'), 'utf8');
    await page.evaluate(markup => {
        document.body.insertAdjacentHTML('beforeend', markup + '<a id="maintab_threed"></a>');
        window.session_id = 'test-session';
        window.submissions = [];
        window.sendJsonToServer = (route, payload, callback) => {
            submissions.push({route, payload});
            let files = payload.action == 'material' ? { height: 'https://v3.fal.media/height.png' } : { glb: 'https://fal.media/shape.glb' };
            callback(200, { files });
        };
    }, html);
    await page.addScriptTag({ path: join(__dirname, '../Assets/fal-assets.js') });
    let submit = page.getByText('Generate with fal credits');
    await page.locator('[name=image_url]').fill('https://example.org/photo.jpg');
    await page.locator('[name=texture]').uncheck();
    page.once('dialog', dialog => dialog.dismiss());
    await submit.click();
    assert.equal(await page.evaluate(() => submissions.length), 0);
    page.on('dialog', dialog => dialog.accept());
    await submit.click();
    assert.equal(await page.getByText('Import into ThreeD').count(), 1);
    await page.locator('[name=workflow]').selectOption('texture');
    await page.locator('[name=mesh_url]').fill('https://example.org/mesh.glb');
    await submit.click();
    await page.locator('[name=workflow]').selectOption('material');
    await submit.click();
    let calls = await page.evaluate(() => submissions);
    assert.equal(calls.length, 3);
    assert.equal(calls[0].route, 'API/APIBackendsFalAssets');
    assert.equal(calls[0].payload.texture, false);
    assert.equal(calls[0].payload.texture_resolution, undefined);
    assert.equal(calls[1].payload.mesh_url, 'https://example.org/mesh.glb');
    assert.equal(calls[1].payload.geometry_quality, undefined);
    assert.equal(calls[2].payload.mesh_url, undefined);
    assert.equal(calls[2].payload.tile, true);
    assert.match(calls[2].payload.approval, /^pay-fal-material:[0-9]+:[a-f0-9]{32}$/);
    assert.equal(await page.getByText('height PNG').getAttribute('href'), 'https://v3.fal.media/height.png');
});
