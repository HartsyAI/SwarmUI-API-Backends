// Run with the same playwright-core and Chromium setup as controls.test.cjs.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const { join } = require('node:path');
const { readFileSync } = require('node:fs');
const { chromium } = require('playwright-core');

async function editor(t) {
    const browser = await chromium.launch();
    t.after(() => browser.close());
    const page = await browser.newPage();
    page.setDefaultTimeout(5000);
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    t.after(() => assert.deepEqual(errors, []));
    const html = readFileSync(join(__dirname, '../Tabs/Text2Image/Lyria Edit.html'), 'utf8');
    await page.setContent('<a id="maintab_lyriaedit"></a>' + html);
    await page.evaluate(() => {
        window.session_id = 'caller';
        window.sent = [];
        window.confirm = () => false;
        window.registerMediaButton = (_, button) => window.importResult = button;
        window.AudioLabSend = class {
            static send(url) { window.transfer = url; }
            file() { return Promise.resolve(window.sample); }
        };
        window.sendJsonToServer = (path, body, success, fail) => {
            window.sent.push({ path, body });
            window.finish = () => success(200, { signature: 'state', seconds: 4, audio: 'AAAA' });
            window.fail = fail;
        };
    });
    await page.addScriptTag({ path: join(__dirname, '../Assets/lyria-edit.js') });
    assert.equal(await page.isHidden('#maintab_lyriaedit'), true);
    await page.evaluate(() => document.dispatchEvent(new CustomEvent('api-backends-lyria', { detail: true })));
    // Four seconds of silence, with two isolated sample markers at the trim boundary.
    const wav = Buffer.alloc(44 + 4 * 48000 * 2);
    wav.write('RIFF');
    wav.writeUInt32LE(wav.length - 8, 4);
    wav.write('WAVEfmt ', 8);
    wav.writeUInt32LE(16, 16);
    wav.writeUInt16LE(1, 20);
    wav.writeUInt16LE(1, 22);
    wav.writeUInt32LE(48000, 24);
    wav.writeUInt32LE(96000, 28);
    wav.writeUInt16LE(2, 32);
    wav.writeUInt16LE(16, 34);
    wav.write('data', 36);
    wav.writeUInt32LE(wav.length - 44, 40);
    wav.writeInt16LE(101, 44 + 47999 * 2);
    wav.writeInt16LE(202, 44 + 48000 * 2);
    await page.setInputFiles('[name=source]', { name: 'private.wav', mimeType: 'audio/wav', buffer: wav });
    await page.waitForFunction(() => document.getElementById('lyria-original').src.startsWith('blob:'));
    await page.fill('[name=from]', '1');
    await page.locator('[name=from]').blur();
    await page.fill('[name=instruction]', 'Test edit');
    await page.check('[name=instrumental]');
    return page;
}

test('only the excerpt is sent once, and a signed take can be exported and undone', async t => {
    const page = await editor(t);
    await page.click('[type=submit]');
    assert.equal(await page.evaluate(() => sent.length), 0);
    await page.evaluate(() => window.confirm = () => true);
    await page.click('[type=submit]');
    await page.waitForFunction(() => sent.length === 1);
    const request = await page.evaluate(() => sent[0]);
    assert.equal(request.path, 'API/APIBackendsLyriaEdit');
    assert.equal(request.body.session_id, 'caller');
    assert.match(request.body.approval, /^pay-lyria-extend:\d+:[0-9a-f]{32}$/);
    assert.ok(!JSON.stringify(request).includes('private.wav'));
    const sent = Buffer.from(request.body.audio, 'base64');
    assert.equal(sent.length, 44 + 3 * 192000);
    assert.equal(sent.readInt16LE(44), 202);
    assert.equal(sent.readInt16LE(46), 202);
    assert.equal(await page.isDisabled('[type=submit]'), true);
    await page.evaluate(() => finish());
    const url = await page.getAttribute('#lyria-save', 'href');
    assert.match(url, /^blob:/);
    await page.click('[name=send]');
    assert.equal(await page.evaluate(() => transfer), url);
    await page.selectOption('[name=operation]', 'section');
    await page.fill('[name=end]', '5');
    await page.click('[type=submit]');
    assert.equal(await page.evaluate(() => sent.length), 1);
    await page.fill('[name=end]', '3');
    await page.click('[type=submit]');
    assert.equal(await page.evaluate(() => sent[1].body.signature), 'state');
    assert.equal(await page.evaluate(() => sent[1].body.audio), 'AAAA');
    await page.evaluate(() => finish());
    await page.click('[name=undo]');
    assert.equal(await page.getAttribute('#lyria-save', 'href'), url);
    await page.click('[name=undo]');
    assert.equal(await page.isHidden('#lyria-take'), true);
    assert.equal(await page.evaluate(() => sent.length), 2);
});

test('connection failure never retries, and a session change clears late results', async t => {
    const page = await editor(t);
    await page.evaluate(() => window.confirm = () => true);
    await page.click('[type=submit]');
    await page.waitForFunction(() => sent.length === 1);
    await page.evaluate(() => fail());
    await page.waitForFunction(() => document.getElementById('lyria-status').textContent.includes('billing'));
    assert.equal(await page.evaluate(() => sent.length), 1);
    await page.click('[type=submit]');
    await page.waitForFunction(() => sent.length === 2);
    await page.evaluate(() => { session_id = 'other'; finish(); });
    assert.equal(await page.isHidden('#lyria-take'), true);
    assert.equal(await page.getAttribute('#lyria-original', 'src'), null);
    assert.equal(await page.isDisabled('[type=submit]'), true);
});
