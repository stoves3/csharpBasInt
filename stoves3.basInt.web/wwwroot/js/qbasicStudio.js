window.qbasicStudio = {
    _audioCtx: null,

    ensureAudio: function () {
        if (!this._audioCtx) {
            const Ctx = window.AudioContext || window.webkitAudioContext;
            if (Ctx) {
                this._audioCtx = new Ctx();
            }
        }
        if (this._audioCtx && this._audioCtx.state === 'suspended') {
            this._audioCtx.resume().catch(() => {});
        }
        return this._audioCtx;
    },

    playPcSpeakerTone: function (freqHz, durationMs, volume) {
        try {
            if (!freqHz || freqHz < 37 || durationMs <= 0) return;
            const ctx = this.ensureAudio();
            if (!ctx) return;

            const osc = ctx.createOscillator();
            const gain = ctx.createGain();
            osc.type = 'square';
            osc.frequency.setValueAtTime(freqHz, ctx.currentTime);

            const vol = Math.max(0.01, Math.min(0.6, volume || 0.2));
            const now = ctx.currentTime;
            const durSec = durationMs / 1000.0;

            gain.gain.setValueAtTime(0.001, now);
            gain.gain.linearRampToValueAtTime(vol, now + 0.004);
            gain.gain.setValueAtTime(vol, now + Math.max(0.005, durSec - 0.008));
            gain.gain.linearRampToValueAtTime(0.0001, now + durSec);

            osc.connect(gain);
            gain.connect(ctx.destination);

            osc.start(now);
            osc.stop(now + durSec + 0.01);
        } catch (e) { }
    },

    renderPixelBuffer: function (canvasId, width, height, rgbaBytes) {
        try {
            const canvas = document.getElementById(canvasId);
            if (!canvas || !rgbaBytes || rgbaBytes.length === 0) return;
            if (canvas.width !== width) canvas.width = width;
            if (canvas.height !== height) canvas.height = height;
            const ctx = canvas.getContext('2d');
            if (!ctx) return;
            const expected = width * height * 4;
            if (rgbaBytes.length !== expected) return;
            const imgData = new ImageData(new Uint8ClampedArray(rgbaBytes.buffer, rgbaBytes.byteOffset, expected), width, height);
            ctx.putImageData(imgData, 0, 0);
        } catch (e) { }
    },

    clearPixelBuffer: function (canvasId) {
        try {
            const canvas = document.getElementById(canvasId);
            if (!canvas) return;
            const ctx = canvas.getContext('2d');
            if (ctx) ctx.clearRect(0, 0, canvas.width, canvas.height);
        } catch (e) { }
    },

    attachCrtKeyGuard: function (elementId) {
        const el = document.getElementById(elementId);
        if (!el || el.dataset.qbKeyGuard === '1') return;
        el.dataset.qbKeyGuard = '1';
        const preventSet = new Set([
            ' ', 'Spacebar', 'Enter', 'Return', 'Escape', 'Esc', 'Backspace', 'Tab',
            'ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'Up', 'Down', 'Left', 'Right',
            'Home', 'End', 'PageUp', 'PageDown', 'Delete', 'Del', 'Insert', 'Ins',
            'F1', 'F2', 'F3', 'F4', 'F5', 'F6', 'F7', 'F8', 'F9', 'F10'
        ]);
        el.addEventListener('keydown', function (e) {
            if (e.ctrlKey || e.metaKey) return;
            if (preventSet.has(e.key)) {
                e.preventDefault();
            }
        });
    },

    focusElement: function (elementId) {
        const el = document.getElementById(elementId);
        if (el) el.focus({ preventScroll: true });
    },

    scrollLineIntoView: function (elementId) {
        const el = document.getElementById(elementId);
        if (el) {
            el.scrollIntoView({ behavior: 'smooth', block: 'center' });
        }
    },

    triggerDownload: function (url) {
        const a = document.createElement('a');
        a.href = url;
        a.download = '';
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
    },

    initSplitter: function (handleId, containerId, cssVarName, minPct, maxPct, defaultPct) {
        const handle = document.getElementById(handleId);
        const container = document.getElementById(containerId);
        if (!handle || !container || handle.dataset.qbSplitterBound === '1') return;
        handle.dataset.qbSplitterBound = '1';

        let dragging = false;

        handle.addEventListener('pointerdown', function (e) {
            dragging = true;
            handle.setPointerCapture(e.pointerId);
            handle.classList.add('is-dragging');
            document.body.style.userSelect = 'none';
            document.body.style.cursor = 'col-resize';
            e.preventDefault();
        });

        handle.addEventListener('pointermove', function (e) {
            if (!dragging) return;
            const rect = container.getBoundingClientRect();
            if (rect.width <= 0) return;
            const rawPct = ((e.clientX - rect.left) / rect.width) * 100;
            const clamped = Math.max(minPct || 25, Math.min(maxPct || 75, rawPct));
            container.style.setProperty(cssVarName, clamped.toFixed(2) + '%');
        });

        const endDrag = function (e) {
            if (!dragging) return;
            dragging = false;
            try { handle.releasePointerCapture(e.pointerId); } catch (_) { }
            handle.classList.remove('is-dragging');
            document.body.style.userSelect = '';
            document.body.style.cursor = '';
        };

        handle.addEventListener('pointerup', endDrag);
        handle.addEventListener('pointercancel', endDrag);

        handle.addEventListener('dblclick', function () {
            container.style.setProperty(cssVarName, (defaultPct || 50) + '%');
        });
    },

    attachCrtMouse: function (elementId, dotNetRef) {
        const el = document.getElementById(elementId);
        if (!el || !dotNetRef || el.dataset.qbMouseBound === '1') return;
        el.dataset.qbMouseBound = '1';

        let lastMoveTs = 0;
        const sendMouse = function (e, force) {
            const now = performance.now();
            if (!force && now - lastMoveTs < 32) return;
            lastMoveTs = now;
            const rect = el.getBoundingClientRect();
            if (rect.width <= 0 || rect.height <= 0) return;
            const nx = Math.max(0, Math.min(1, (e.clientX - rect.left) / rect.width));
            const ny = Math.max(0, Math.min(1, (e.clientY - rect.top) / rect.height));
            // DOM e.buttons bit0=LMB, bit1=RMB, bit2=MMB matches MS-DOS INT 33h AX=3 BX directly!
            const mask = (e.buttons || 0) & 7;
            try { dotNetRef.invokeMethodAsync('OnCrtMouse', nx, ny, mask); } catch (_) { }
        };

        el.addEventListener('mousemove', function (e) { sendMouse(e, false); });
        el.addEventListener('mousedown', function (e) { sendMouse(e, true); });
        el.addEventListener('mouseup', function (e) { sendMouse(e, true); });
        el.addEventListener('contextmenu', function (e) { e.preventDefault(); });
    }
};
