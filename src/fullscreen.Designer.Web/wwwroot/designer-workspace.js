(() => {
    const key = 'fullscreen-designer.workspace.v1';
    const minWidth = 180;
    const maxWidth = 480;
    const initialized = new WeakSet();
    const defaultControlsWidth = 250;
    const defaultPropertiesWidth = 255;

    function clampWidth(width) {
        return Math.min(maxWidth, Math.max(minWidth, Math.round(width)));
    }

    window.fullscreenWorkspace = workspace => {
        if (!workspace || initialized.has(workspace)) return;
        initialized.add(workspace);
        let saved;
        try {
            saved = JSON.parse(localStorage.getItem(key));
        } catch {
            // Workspace controls also work when storage is disabled.
        }
        const state = {
            controls: saved?.controls !== false,
            properties: saved?.properties !== false,
            settings: saved?.settings !== false,
            source: saved?.source !== false,
            focus: saved?.focus === true,
            collapsed: saved?.collapsed ?? {},
            controlsWidth: Number.isFinite(saved?.controlsWidth) ? clampWidth(saved.controlsWidth) : defaultControlsWidth,
            propertiesWidth: Number.isFinite(saved?.propertiesWidth) ? clampWidth(saved.propertiesWidth) : defaultPropertiesWidth
        };
        const menu = workspace.querySelector('.workspace-menu');
        menu.addEventListener('keydown', event => {
            if (event.key !== 'Escape' || !menu.open) return;
            event.preventDefault();
            event.stopPropagation();
            menu.open = false;
            menu.querySelector('summary').focus();
        });
        document.addEventListener('pointerdown', event => {
            if (menu.open && !menu.contains(event.target)) menu.open = false;
        });
        const toggles = [...workspace.querySelectorAll('[data-workspace-toggle]')];
        const handles = [...workspace.querySelectorAll('[data-workspace-resize]')];
        const docks = [...workspace.querySelectorAll('[data-workspace-dock]')];

        const visibleMaximum = () => Math.max(minWidth, Math.min(maxWidth, Math.floor(window.innerWidth * .29)));
        const visibleWidth = width => Math.min(visibleMaximum(), width);

        function persist() {
            try {
                localStorage.setItem(key, JSON.stringify(state));
            } catch {
                // Storage can be unavailable in private or embedded sessions.
            }
        }

        function render() {
            workspace.dataset.controlsVisible = String(state.controls && !state.focus);
            workspace.dataset.propertiesVisible = String(state.properties && !state.focus);
            workspace.dataset.settingsVisible = String(state.settings && !state.focus);
            workspace.dataset.sourceVisible = String(state.source && !state.focus);
            workspace.dataset.focusPreview = String(state.focus);
            workspace.style.setProperty('--workspace-controls-width', state.controlsWidth + 'px');
            workspace.style.setProperty('--workspace-properties-width', state.propertiesWidth + 'px');
            for (const toggle of toggles) {
                const pane = toggle.dataset.workspaceToggle;
                toggle.disabled = pane !== 'focus' && state.focus;
                toggle.setAttribute('aria-pressed', String(pane === 'focus' ? state.focus : state[pane] && !state.focus));
            }
            for (const dock of docks) {
                const side = dock.dataset.workspaceDock;
                const collapsed = state.collapsed[side + 'Dock'] === true;
                dock.parentElement.dataset.dockCollapsed = String(collapsed);
                document.getElementById(dock.getAttribute('aria-controls')).hidden = collapsed;
                const label = (collapsed ? 'Expand ' : 'Collapse ') +
                    (side === 'controls' ? 'Controls and Layers' : 'Properties');
                dock.setAttribute('aria-expanded', String(!collapsed));
                dock.setAttribute('aria-label', label);
                dock.title = label;
                dock.firstElementChild.textContent = (side === 'controls') === collapsed ? '›' : '‹';
            }
            for (const handle of handles) {
                handle.setAttribute('aria-valuemax', visibleMaximum());
                handle.setAttribute('aria-valuenow', visibleWidth(state[handle.dataset.workspaceResize + 'Width']));
            }
            const canvas = workspace.querySelector('.terminal-frame canvas');
            if (canvas) window.fullscreenCanvas.repaint(canvas);
        }

        for (const dock of docks) {
            dock.addEventListener('click', () => {
                const key = dock.dataset.workspaceDock + 'Dock';
                state.collapsed[key] = !state.collapsed[key];
                render();
                persist();
            });
        }

        const panels = workspace.querySelectorAll('[data-workspace-panel]');
        menu.querySelector('[data-workspace-reset]').addEventListener('click', () => {
            Object.assign(state, {
                controls: true,
                properties: true,
                settings: true,
                source: true,
                focus: false,
                collapsed: {},
                controlsWidth: defaultControlsWidth,
                propertiesWidth: defaultPropertiesWidth
            });
            for (const panel of panels) panel.open = true;
            render();
            persist();
            menu.open = false;
            menu.querySelector('summary').focus();
        });

        for (const panel of panels) {
            const name = panel.dataset.workspacePanel;
            panel.open = state.collapsed[name] !== true;
            panel.addEventListener('toggle', () => {
                if ((state.collapsed[name] === true) === !panel.open) return;
                state.collapsed[name] = !panel.open;
                render();
                persist();
            });
        }

        for (const toggle of toggles) {
            toggle.addEventListener('click', () => {
                const pane = toggle.dataset.workspaceToggle;
                state[pane] = !state[pane];
                render();
                persist();
            });
        }

        for (const handle of handles) {
            const pane = handle.dataset.workspaceResize;
            const width = pane + 'Width';
            const direction = pane === 'controls' ? 1 : -1;
            let drag;

            handle.addEventListener('pointerdown', event => {
                if (event.button !== 0 || drag) return;
                event.preventDefault();
                handle.focus();
                drag = { id: event.pointerId, x: event.clientX, width: visibleWidth(state[width]) };
                handle.setPointerCapture(event.pointerId);
            });
            handle.addEventListener('pointermove', event => {
                if (event.pointerId !== drag?.id) return;
                state[width] = visibleWidth(clampWidth(drag.width + direction * (event.clientX - drag.x)));
                render();
            });
            handle.addEventListener('lostpointercapture', event => {
                if (event.pointerId !== drag?.id) return;
                drag = undefined;
                persist();
            });
            handle.addEventListener('keydown', event => {
                const step = event.shiftKey ? 40 : 10;
                const next = {
                    ArrowLeft: visibleWidth(state[width]) - direction * step,
                    ArrowRight: visibleWidth(state[width]) + direction * step,
                    Home: minWidth,
                    End: maxWidth
                }[event.key];
                if (!Number.isFinite(next)) return;
                event.preventDefault();
                state[width] = visibleWidth(clampWidth(next));
                render();
                persist();
            });
        }
        window.addEventListener('resize', render);
        render();
    };
})();
