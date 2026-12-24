// GLB and 16-bit maps must reach the user without Swarm's image conversion.
(function () {
    let form = document.getElementById('fal-assets-form');
    if (!form) return;
    let fields = form.elements;
    let button = form.querySelector('button[type=submit]');
    let status = document.getElementById('fal-assets-status');
    let results = document.getElementById('fal-assets-results');
    for (let side of ['left', 'right', 'back', 'top', 'bottom']) {
        let label = document.createElement('label');
        label.textContent = side[0].toUpperCase() + side.slice(1) + ' view';
        let input = document.createElement('input');
        input.type = 'url';
        input.name = side + '_image_url';
        input.className = 'form-control';
        label.append(input);
        document.getElementById('fal-asset-views').append(label);
    }
    function refresh() {
        for (let group of form.querySelectorAll('[data-mode]')) {
            group.hidden = group.disabled = !group.dataset.mode.split(' ').includes(fields.workflow.value);
        }
        fields.texture_resolution.disabled = fields.workflow.value == 'shape' && !fields.texture.checked;
    }
    form.addEventListener('change', refresh);
    refresh();

    // Keep signed URLs and large mesh payloads out of genericRequest's error logs.
    function request(route, body) {
        return new Promise((resolve, reject) => {
            let failed = () => reject(new Error('Connection lost. Check your results before retrying.'));
            sendJsonToServer('API/' + route, { ...body, session_id }, (code, data) => {
                if (data?.error) reject(new Error(data.error));
                else if (code != 200 || !data) failed();
                else resolve(data);
            }, failed);
        });
    }

    async function importMesh(url, control) {
        control.disabled = true;
        status.textContent = 'Importing into ThreeD…';
        try {
            let response = await fetch(url, { credentials: 'omit', redirect: 'error' });
            if (!response.ok) throw new Error();
            let blob = await response.blob();
            if (blob.size > 100 * 1024 * 1024) throw new Error();
            let mesh = await new Promise((resolve, reject) => {
                let reader = new FileReader();
                reader.onload = () => resolve(reader.result);
                reader.onerror = reject;
                reader.readAsDataURL(blob);
            });
            let saved = await request('ThreeDImportModel', { mesh, mesh_format: 'glb', name: 'Seed3D ' + new Date().toLocaleString() });
            if (!saved.success) throw new Error();
            status.textContent = 'Saved in your ThreeD library.';
        } catch {
            control.disabled = false;
            status.textContent = 'Import failed. Download the GLB and use Import a model in ThreeD.';
        }
    }

    function showFiles(files) {
        let group = document.createElement('div');
        group.className = 'd-flex flex-wrap gap-2 border rounded p-3';
        for (let [type, url] of Object.entries(files)) {
            let link = document.createElement('a');
            link.href = url;
            link.target = '_blank';
            link.rel = 'noopener noreferrer';
            link.className = 'btn btn-outline-secondary';
            link.textContent = type == 'glb' ? 'Open GLB' : type.replaceAll('_', ' ') + ' PNG';
            group.append(link);
        }
        if (files.glb && document.getElementById('maintab_threed')) {
            let control = document.createElement('button');
            control.className = 'btn btn-secondary';
            control.textContent = 'Import into ThreeD';
            control.onclick = () => importMesh(files.glb, control);
            group.append(control);
        }
        results.prepend(group);
    }

    form.addEventListener('submit', async event => {
        event.preventDefault();
        if (!event.isTrusted || button.disabled || !confirm('Send these inputs to fal and pay for one ' + fields.workflow.selectedOptions[0].text + ' request?')) return;
        let body = Object.fromEntries(new FormData(form));
        body.action = body.workflow;
        delete body.workflow;
        for (let box of form.querySelectorAll('input[type=checkbox]:enabled')) body[box.name] = box.checked;
        let id = Array.from(crypto.getRandomValues(new Uint8Array(16)), b => b.toString(16).padStart(2, '0')).join('');
        body.approval = 'pay-fal-' + body.action + ':' + Math.floor(Date.now() / 1000) + ':' + id;
        button.disabled = true;
        status.textContent = 'Generating… This can take several minutes.';
        try {
            let data = await request('APIBackendsFalAssets', body);
            showFiles(data.files);
            status.textContent = 'Ready. Open a file to save it.';
        } catch (error) {
            status.textContent = error.message;
        } finally {
            button.disabled = false;
        }
    });
})();
