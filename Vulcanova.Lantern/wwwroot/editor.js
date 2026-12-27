for (const form of document.querySelectorAll('form[data-confirm]')) {
    form.addEventListener('submit', event => {
        if (!confirm(form.dataset.confirm)) {
            event.preventDefault();
        }
    });
}

const preview = document.getElementById('preview');

if (preview) {
    const field = id => document.getElementById(id);

    const update = () => {
        preview.dataset.level = field('level').value.toLowerCase();
        field('preview-title').textContent = field('title').value || 'Tytuł';
        field('preview-more').hidden = !field('link').value.trim() && !field('details').value.trim();
        field('preview-close').hidden = !field('can-dismiss').checked;
    };

    const editor = document.querySelector('.editor');
    let request = new AbortController();
    let delay;

    const render = async () => {
        request.abort();
        const { signal } = request = new AbortController();
        let html = {};

        try {
            const response = await fetch('?handler=Preview', { method: 'POST', body: new FormData(editor), signal });
            html = response.ok ? await response.json() : {};
        } catch {
            if (signal.aborted) {
                return;
            }
        }

        const summary = field('preview-summary');
        summary.classList.toggle('formatted', !!html.summary);

        if (html.summary) {
            summary.innerHTML = html.summary;
        } else {
            summary.textContent = field('summary').value || 'Treść karty';
        }

        field('preview-details').innerHTML = html.details ?? '';
        field('preview-details').hidden = !html.details;

        for (const link of preview.parentElement.querySelectorAll('.formatted a')) {
            link.target = '_blank';
            link.rel = 'noopener';
        }
    };

    editor.addEventListener('input', () => {
        update();
        clearTimeout(delay);
        delay = setTimeout(render, 250);
    });
    update();
    render();
}
