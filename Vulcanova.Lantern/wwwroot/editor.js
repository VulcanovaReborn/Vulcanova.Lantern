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
        field('preview-summary').textContent = field('summary').value || 'Treść karty';
        field('preview-more').hidden = !field('link').value.trim() && !field('details').value.trim();
        field('preview-close').hidden = !field('can-dismiss').checked;
    };

    document.querySelector('.editor').addEventListener('input', update);
    update();
}
