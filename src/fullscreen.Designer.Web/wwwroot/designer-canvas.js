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
        const { columns, rows, cellWidth, cellHeight, cells, graphemes, context, family } = renderer;
        const width = columns * cellWidth;
        const height = rows * cellHeight;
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
        const fonts = [
            `${cellHeight}px ${family}`,
            `bold ${cellHeight}px ${family}`,
            `italic ${cellHeight}px ${family}`,
            `italic bold ${cellHeight}px ${family}`
        ];
        let activeFont = -1;
        let foreground;
        const lines = [];
        for (let row = 0; row < rows; row++) {
            const y = row * cellHeight;
            const start = row * columns * cellBytes;
            for (let column = 0; column < columns;) {
                const background = cells.getUint32(start + column * cellBytes + 8, true);
                let end = column + 1;
                while (end < columns && cells.getUint32(start + end * cellBytes + 8, true) === background) end++;
                context.fillStyle = colorCss(renderer, background);
                context.fillRect(column * cellWidth, y, (end - column) * cellWidth, cellHeight);
                column = end;
            }
            foreground = undefined;

            let line = '';
            for (let column = 0; column < columns; column++) {
                const offset = start + column * cellBytes;
                const flags = cells.getInt32(offset + 12, true);
                const cellsWide = flags >> 8;
                if (!cellsWide) continue;
                const glyph = cells.getInt32(offset, true);
                const text = glyph < 0 ? graphemes[-glyph - 1] ?? '' : glyph <= 32 ? ' ' : String.fromCodePoint(glyph);
                line += text;
                if (text === ' ' && !(flags & 12)) continue;

                const ink = cells.getUint32(offset + 4, true);
                if (foreground !== ink) context.fillStyle = colorCss(renderer, foreground = ink);
                const font = flags & 3;
                if (activeFont !== font) context.font = fonts[activeFont = font];
                context.globalAlpha = flags & 16 ? .75 : 1;
                const x = column * cellWidth;
                const glyphWidth = cellsWide * cellWidth;
                context.fillText(text, x, y, glyphWidth);
                if (flags & 4) context.fillRect(x, y + cellHeight - 2, glyphWidth, 1);
                if (flags & 8) context.fillRect(x, y + Math.floor(cellHeight / 2), glyphWidth, 1);
                context.globalAlpha = 1;
            }
            lines.push(line.trimEnd());
        }
        const transcript = lines.join('\n');
        const transcriptElement = canvas.nextElementSibling;
        if (transcriptElement.textContent !== transcript) transcriptElement.textContent = transcript;
    }

    window.fullscreenCanvas = {
        draw(canvas, columns, rows, cellWidth, cellHeight, bytes, graphemes) {
            let renderer = renderers.get(canvas);
            if (!renderer) {
                const context = canvas.getContext('2d');
                if (!context) throw new Error('Canvas 2D is unavailable.');
                const family = getComputedStyle(canvas).fontFamily;
                renderer = { context, family, colors: new Map() };
                renderers.set(canvas, renderer);
                const primaryFont = family.split(',', 1)[0];
                document.fonts.load(`${cellHeight}px ${primaryFont}`).then(loaded => {
                    if (loaded.length && canvas.isConnected) paint(canvas, renderer);
                }).catch(() => {});
            }
            Object.assign(renderer, { columns, rows, cellWidth, cellHeight, graphemes,
                cells: new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength) });
            paint(canvas, renderer);
        }
    };
})();
