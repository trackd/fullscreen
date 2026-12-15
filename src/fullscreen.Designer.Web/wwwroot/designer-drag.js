document.addEventListener('dragstart', event => {
    if (!(event.target instanceof Element) || !event.target.closest('.control, .layer, .terminal-frame') || !event.dataTransfer) return;
    event.dataTransfer.setData('text/plain', 'fullscreen-designer');
    event.dataTransfer.effectAllowed = 'copyMove';
    document.documentElement.classList.add('designer-dragging');
});

document.addEventListener('dragend', () => {
    document.documentElement.classList.remove('designer-dragging');
});
