document.addEventListener('dragstart', event => {
    if (!(event.target instanceof Element) || !event.dataTransfer) return;
    const source = event.target.closest('.control, .layer, .terminal-frame');
    if (!source) return;
    if (source.matches('.terminal-frame')) {
        const label = source.dataset.dragLabel;
        if (!label) {
            event.preventDefault();
            return;
        }
        const preview = document.createElement('span');
        preview.className = 'designer-drag-preview';
        preview.textContent = label;
        document.body.append(preview);
        event.dataTransfer.setDragImage(preview, 12, 12);
        // Keep the element in the viewport until the browser has captured it.
        requestAnimationFrame(() => preview.remove());
    }
    event.dataTransfer.setData('text/plain', 'fullscreen-designer');
    event.dataTransfer.effectAllowed = 'copyMove';
});

window.fullscreenRevealLayer = () => {
    const layer = document.querySelector('.layers .layer[aria-pressed="true"]');
    layer?.scrollIntoView({ block: 'nearest', inline: 'nearest', container: 'nearest' });
};

window.fullscreenRevealProperty = property => {
    requestAnimationFrame(() => {
        const label = [...document.querySelectorAll('.inspector label')]
            .find(item => item.firstChild?.textContent.trim() === property);
        label?.querySelector('input, select, textarea')?.focus();
    });
};
