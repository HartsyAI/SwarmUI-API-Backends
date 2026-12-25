// Keep the original selection and signed take history in this tab only.
(function () {
    const element = name => document.getElementById('lyria-' + name);
    const form = element('form');
    if (!form) return;
    const fields = form.elements;
    const status = element('status');
    const submit = form.querySelector('[type=submit]');
    const original = element('original');
    const result = element('result');
    const takes = [];
    let owner, buffer, selection, busy = false;

    function setBusy(value) {
        busy = value;
        for (const fieldset of form.querySelectorAll('fieldset')) fieldset.disabled = value;
    }

    function refresh() {
        const take = takes.at(-1);
        const action = fields.operation.value;
        element('extra').hidden = fields.seconds.disabled = !['extend', 'prepend'].includes(action);
        element('range').hidden = fields.start.disabled = fields.end.disabled = action !== 'section';
        submit.disabled = !selection || (take && !take.signature) || takes.length >= 8;
        element('take').hidden = !take;
        if (take) {
            element('label').textContent = 'Take ' + takes.length + ' · ' + take.seconds.toFixed(2) + ' s';
            if (result.src !== take.url) result.src = take.url;
            element('save').href = take.url;
            element('save').download = 'lyria-take-' + takes.length + '.mp3';
            fields.send.hidden = typeof AudioLabSend === 'undefined';
        }
        else {
            result.removeAttribute('src');
            result.load();
            element('save').removeAttribute('href');
        }
    }

    function clearSelection() {
        for (const take of takes) URL.revokeObjectURL(take.url);
        takes.length = 0;
        if (selection) URL.revokeObjectURL(original.src);
        original.removeAttribute('src');
        original.load();
        selection = null;
        fields.instrumental.checked = false;
        refresh();
    }

    function clearAll() {
        clearSelection();
        buffer = null;
        owner = null;
        form.reset();
        element('source').textContent = status.textContent = '';
        refresh();
    }

    // Copy exactly [start, end) of the decoded buffer into a stereo PCM16 WAV, without metadata.
    function excerpt(start, end) {
        const bytes = new ArrayBuffer(44 + 4 * (end - start));
        const view = new DataView(bytes);
        const label = (at, text) => new Uint8Array(bytes, at, text.length).set(new TextEncoder().encode(text));
        label(0, 'RIFF');
        view.setUint32(4, bytes.byteLength - 8, true);
        label(8, 'WAVEfmt ');
        view.setUint32(16, 16, true);
        view.setUint16(20, 1, true);
        view.setUint16(22, 2, true);
        view.setUint32(24, 48000, true);
        view.setUint32(28, 192000, true);
        view.setUint16(32, 4, true);
        view.setUint16(34, 16, true);
        label(36, 'data');
        view.setUint32(40, bytes.byteLength - 44, true);
        for (let c = 0; c < 2; c++) {
            const source = buffer.getChannelData(Math.min(c, buffer.numberOfChannels - 1));
            for (let i = start; i < end; i++) {
                const value = Math.max(-32768, Math.min(32767, Math.round(source[i] * 32768)));
                view.setInt16(44 + (i - start) * 4 + c * 2, value, true);
            }
        }
        return new Blob([bytes], { type: 'audio/wav' });
    }

    function selectRange() {
        clearSelection();
        if (!buffer) return;
        const start = Math.round(fields.from.valueAsNumber * 48000);
        const end = Math.round(fields.to.valueAsNumber * 48000);
        if (!Number.isFinite(start + end) || start < 0 || end > buffer.length || end - start < 144000 || end - start > 3360000) {
            status.textContent = 'Choose 3 to 70 seconds within the source.';
            return;
        }
        selection = excerpt(start, end);
        original.src = URL.createObjectURL(selection);
        status.textContent = 'Selection ready. No audio has been uploaded.';
        refresh();
    }

    async function load(filePromise) {
        if (busy) return;
        setBusy(true);
        const session = session_id;
        clearAll();
        status.textContent = 'Reading audio locally…';
        try {
            const file = await filePromise;
            if (!file || file.size > 128 * 1024 * 1024) throw new Error();
            const context = new OfflineAudioContext(2, 1, 48000);
            const audio = await context.decodeAudioData(await file.arrayBuffer());
            if (audio.numberOfChannels > 2 || audio.duration < 3) throw new Error();
            if (session !== session_id) return clearAll();
            owner = session;
            buffer = audio;
            element('source').textContent = file.name + ' · ' + audio.duration.toFixed(3) + ' s';
            fields.to.value = Math.min(70, Math.floor(audio.duration * 1000) / 1000);
            selectRange();
        }
        catch {
            status.textContent = 'Choose a readable mono or stereo file of at least 3 seconds, up to 128 MiB.';
        }
        finally { setBusy(false); }
    }

    function encode(blob) {
        return new Promise((resolve, reject) => {
            const reader = new FileReader();
            reader.onload = () => resolve(reader.result.split(',')[1]);
            reader.onerror = reject;
            reader.readAsDataURL(blob);
        });
    }

    function request(body) {
        return new Promise((resolve, reject) => {
            const fail = () => reject(new Error('No edit received. Check billing before retrying.'));
            sendJsonToServer('API/APIBackendsLyriaEdit', body, (code, data) => {
                if (data?.error) reject(new Error(data.error));
                else if (code !== 200 || !data?.audio || !Number.isFinite(data.seconds)) fail();
                else resolve(data);
            }, fail);
        });
    }

    form.addEventListener('submit', async event => {
        event.preventDefault();
        if (busy || submit.disabled || !form.reportValidity()) return;
        if (owner !== session_id) return clearAll();
        const take = takes.at(-1);
        const action = fields.operation.value;
        const instruction = fields.instruction.value.trim();
        const seconds = take?.seconds ?? ((selection.size - 44) / 192000);
        const edit = { action, instruction, instrumental: fields.instrumental.checked };
        if (!instruction) {
            status.textContent = 'Describe the edit first.';
            return;
        }
        if (action === 'section') {
            edit.start = fields.start.valueAsNumber;
            edit.end = fields.end.valueAsNumber;
            if (edit.start >= edit.end || edit.end > seconds + 0.001) {
                status.textContent = 'Select a section inside the current take.';
                return;
            }
        }
        if (!fields.seconds.disabled) {
            edit.seconds = fields.seconds.valueAsNumber;
            if (edit.seconds + seconds > 307) {
                status.textContent = 'The edited result must fit within 307 seconds.';
                return;
            }
        }
        const source = take ? 'take ' + takes.length + ' and its editing state' : 'the selected excerpt';
        if (!confirm('Send ' + source + ' (' + seconds.toFixed(2) + ' s) and instructions to Google for one paid Lyria 4 edit?\n' +
            fields.operation.selectedOptions[0].textContent + ' · Your Google account will be billed.')) return;
        setBusy(true);
        status.textContent = 'Waiting for Google. Keep this tab open.';
        try {
            edit.audio = take ? take.audio : await encode(selection);
            if (take) edit.signature = take.signature;
            if (owner !== session_id) return clearAll();
            const id = Array.from(crypto.getRandomValues(new Uint8Array(16)), n => n.toString(16).padStart(2, '0')).join('');
            edit.approval = 'pay-lyria-' + action + ':' + Math.floor(Date.now() / 1000) + ':' + id;
            const data = await request({ ...edit, session_id: owner });
            if (owner !== session_id) return clearAll();
            const mp3 = Uint8Array.from(atob(data.audio), c => c.charCodeAt(0));
            const url = URL.createObjectURL(new Blob([mp3], { type: 'audio/mpeg' }));
            takes.push({ ...data, url });
            refresh();
            status.textContent = !data.signature ? 'No editing state returned. Download or undo this take.'
                : takes.length >= 8 ? 'Eight takes saved in this tab. Download or undo before editing again.'
                : 'Edit ready. Further edits use this take.';
        }
        catch (error) { status.textContent = error.message || 'Unable to load the edit. Check billing before retrying.'; }
        finally { setBusy(false); }
    });

    fields.source.onchange = () => load(fields.source.files[0]);
    for (const field of [fields.from, fields.to]) {
        field.oninput = clearSelection;
        field.onchange = selectRange;
    }
    fields.operation.onchange = refresh;
    fields.clearAll.onclick = clearAll;
    fields.undo.onclick = () => {
        if (!takes.length) return;
        URL.revokeObjectURL(takes.pop().url);
        refresh();
        status.textContent = takes.length ? 'Restored the previous take.' : 'Restored the original selection.';
    };
    fields.send.onclick = () => {
        if (owner === session_id && takes.length) AudioLabSend.send(takes.at(-1).url);
    };
    const tab = document.getElementById('maintab_lyriaedit');
    if (tab) tab.hidden = true;
    let registered = false;
    document.addEventListener('api-backends-lyria', event => {
        if (tab) tab.hidden = !event.detail;
        if (!event.detail || registered || typeof registerMediaButton !== 'function' || typeof AudioLabSend === 'undefined') return;
        registered = true;
        registerMediaButton('Edit with Lyria', src => {
            if (busy || !tab || tab.hidden) return;
            tab.click();
            const transfer = new AudioLabSend();
            transfer.source = src;
            transfer.abort = new AbortController();
            load(transfer.file());
        }, 'Select an instrumental excerpt for a paid edit', ['audio']);
    });
    setInterval(() => { if (owner != null && owner !== session_id) clearAll(); }, 1000);
    refresh();
})();
