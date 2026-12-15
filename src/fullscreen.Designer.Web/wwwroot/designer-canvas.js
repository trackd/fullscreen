(() => {
    const renderers = new WeakMap();
    const maxPixels = 16_000_000;
    const maxDimension = 8192;
    const cellBytes = 16;

    function colorCss(renderer, packed) {
        let css = renderer.colors.get(packed);
        if (css === undefined) {
            css = '#' + packed.toString(16).padStart(8, '0');
            if (renderer.colors.size === 256) renderer.colors.clear();
            renderer.colors.set(packed, css);
        }
        return css;
    }

    function paint(canvas, renderer) {
        const { columns, rows, cellWidth, cellHeight, cells, graphemes, context, fonts, frame, stage } = renderer;
        const bounds = frame.getBoundingClientRect();
        const clip = stage.getBoundingClientRect();
        const left = clip.left + stage.clientLeft - bounds.left;
        const top = clip.top + stage.clientTop - bounds.top;
        // Include neighboring cells for glyphs whose ink crosses a cell or viewport boundary.
        const firstColumn = Math.max(0, Math.floor(left / cellWidth) - 1);
        const firstRow = Math.max(0, Math.floor(top / cellHeight) - 1);
        const lastColumn = Math.min(columns, Math.ceil((left + stage.clientWidth) / cellWidth) + 1);
        const lastRow = Math.min(rows, Math.ceil((top + stage.clientHeight) / cellHeight) + 1);
        const width = Math.max(0, lastColumn - firstColumn) * cellWidth;
        const height = Math.max(0, lastRow - firstRow) * cellHeight;
        if (!width || !height) {
            canvas.hidden = true;
            if (canvas.width !== 1) canvas.width = 1;
            if (canvas.height !== 1) canvas.height = 1;
            return;
        }
        canvas.hidden = false;
        const xOffset = firstColumn * cellWidth;
        const yOffset = firstRow * cellHeight;
        const geometry = `${xOffset},${yOffset},${width},${height}`;
        if (renderer.geometry !== geometry) {
            renderer.geometry = geometry;
            Object.assign(canvas.style, {
                left: `${xOffset}px`, top: `${yOffset}px`, width: `${width}px`, height: `${height}px`
            });
        }
        const scale = Math.min(devicePixelRatio || 1, Math.sqrt(maxPixels / (width * height)),
            maxDimension / Math.max(width, height));
        const bitmapWidth = Math.max(1, Math.floor(width * scale));
        const bitmapHeight = Math.max(1, Math.floor(height * scale));
        if (canvas.width !== bitmapWidth) canvas.width = bitmapWidth;
        if (canvas.height !== bitmapHeight) canvas.height = bitmapHeight;
        context.setTransform(bitmapWidth / width, 0, 0, bitmapHeight / height, 0, 0);
        context.clearRect(0, 0, width, height);
        context.textBaseline = 'top';
        context.fontKerning = 'none';
        let activeFont = -1;
        let foreground;
        for (let row = firstRow; row < lastRow; row++) {
            const y = (row - firstRow) * cellHeight;
            const start = row * columns * cellBytes;
            for (let column = firstColumn; column < lastColumn;) {
                const background = cells.getUint32(start + column * cellBytes + 8, true);
                let end = column + 1;
                while (end < lastColumn && cells.getUint32(start + end * cellBytes + 8, true) === background) end++;
                context.fillStyle = colorCss(renderer, background);
                context.fillRect((column - firstColumn) * cellWidth, y, (end - column) * cellWidth, cellHeight);
                column = end;
            }
            foreground = undefined;

            for (let column = Math.max(0, firstColumn - 1); column < lastColumn; column++) {
                const offset = start + column * cellBytes;
                const flags = cells.getInt32(offset + 12, true);
                const cellsWide = flags >> 8;
                if (!cellsWide) continue;
                const glyph = cells.getInt32(offset, true);
                const text = glyph < 0 ? graphemes[-glyph - 1] ?? '' : glyph <= 32 ? ' ' : String.fromCodePoint(glyph);
                if (text === ' ' && !(flags & 12)) continue;

                const ink = cells.getUint32(offset + 4, true);
                if (foreground !== ink) context.fillStyle = colorCss(renderer, foreground = ink);
                const font = flags & 3;
                if (activeFont !== font) context.font = fonts[activeFont = font];
                context.globalAlpha = flags & 16 ? .75 : 1;
                const x = (column - firstColumn) * cellWidth;
                const glyphWidth = cellsWide * cellWidth;
                context.fillText(text, x, y, glyphWidth);
                if (flags & 4) context.fillRect(x, y + cellHeight - 2, glyphWidth, 1);
                if (flags & 8) context.fillRect(x, y + Math.floor(cellHeight / 2), glyphWidth, 1);
                context.globalAlpha = 1;
            }
        }
    }

    function updateTranscript(canvas, { columns, rows, cells, graphemes }) {
        const lines = [];
        for (let row = 0; row < rows; row++) {
            let line = '';
            for (let column = 0; column < columns; column++) {
                const offset = (row * columns + column) * cellBytes;
                if (!(cells.getInt32(offset + 12, true) >> 8)) continue;
                const glyph = cells.getInt32(offset, true);
                line += glyph < 0 ? graphemes[-glyph - 1] ?? '' : glyph <= 32 ? ' ' : String.fromCodePoint(glyph);
            }
            lines.push(line.trimEnd());
        }
        const transcript = lines.join('\n');
        const transcriptElement = canvas.nextElementSibling;
        if (transcriptElement.textContent !== transcript) transcriptElement.textContent = transcript;
    }

    function queuePaint(canvas) {
        const renderer = renderers.get(canvas);
        if (!renderer || renderer.animationFrame) return;
        renderer.animationFrame = requestAnimationFrame(() => {
            renderer.animationFrame = 0;
            if (canvas.isConnected) paint(canvas, renderer);
        });
    }

    document.addEventListener('scroll', event => {
        if (event.target instanceof Element && event.target.matches('.stage')) {
            queuePaint(event.target.querySelector('.terminal-frame canvas'));
        }
    }, { capture: true, passive: true });
    window.addEventListener('resize', () => document.querySelectorAll('.terminal-frame canvas').forEach(queuePaint));

    window.fullscreenCanvas = {
        draw(canvas, columns, rows, cellWidth, cellHeight, bytes, graphemes) {
            let renderer = renderers.get(canvas);
            if (!renderer) {
                const context = canvas.getContext('2d');
                if (!context) throw new Error('Canvas 2D is unavailable.');
                renderer = { context, colors: new Map(), frame: canvas.parentElement, stage: canvas.closest('.stage') };
                renderers.set(canvas, renderer);
            }
            if (renderer.cellHeight !== cellHeight) {
                const family = getComputedStyle(canvas).fontFamily;
                renderer.fonts = ['', 'bold ', 'italic ', 'italic bold '].map(style => `${style}${cellHeight}px ${family}`);
                const primaryFont = family.split(',', 1)[0];
                document.fonts.load(`${cellHeight}px ${primaryFont}`).then(loaded => {
                    if (loaded.length && canvas.isConnected) paint(canvas, renderer);
                }).catch(() => {});
            }
            Object.assign(renderer, { columns, rows, cellWidth, cellHeight, graphemes,
                cells: new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength) });
            paint(canvas, renderer);
            updateTranscript(canvas, renderer);
        }
    };
})();
