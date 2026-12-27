window.qbasicStudio = {
    _audioCtx: null,
    _midiGain: null,
    _pcmGain: null,
    _percBuffer: null,
    _soundCardVolume: 0.5,
    _soundCardEnabled: true,
    _gfxCache: {},

    ensureAudio: function () {
        if (!this._audioCtx) {
            const Ctx = window.AudioContext || window.webkitAudioContext;
            if (Ctx) {
                const ctx = new Ctx({ latencyHint: 'playback' });
                this._audioCtx = ctx;
                this._midiGain = ctx.createGain();
                this._midiGain.gain.value = this._soundCardEnabled ? this._soundCardVolume : 0;
                this._midiGain.connect(ctx.destination);
                this._pcmGain = ctx.createGain();
                this._pcmGain.gain.value = this._soundCardEnabled ? this._soundCardVolume : 0;
                this._pcmGain.connect(ctx.destination);
                // Pre-compute reusable percussion noise buffer once (zero alloc per drum hit)
                const n = Math.floor(ctx.sampleRate * 0.06);
                const b = ctx.createBuffer(1, n, ctx.sampleRate);
                const d = b.getChannelData(0);
                for (let i = 0; i < n; i++) d[i] = (Math.random() * 2 - 1) * Math.exp(-i / (n * 0.25));
                this._percBuffer = b;
            }
        }
        if (this._audioCtx && this._audioCtx.state === 'suspended') {
            this._audioCtx.resume().catch(() => {});
        }
        return this._audioCtx;
    },

    setSoundCardVolume: function (volume, enabled) {
        const vol = Math.max(0, Math.min(1, Number.isFinite(volume) ? volume : 0.5));
        this._soundCardVolume = vol;
        this._soundCardEnabled = enabled !== false;
        const target = this._soundCardEnabled ? vol : 0;
        if (this._audioCtx) {
            const now = this._audioCtx.currentTime;
            if (this._midiGain) this._midiGain.gain.setTargetAtTime(target, now, 0.015);
            if (this._pcmGain) this._pcmGain.gain.setTargetAtTime(target, now, 0.015);
        }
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

    playPcm8: function (base64, sampleRate, volume) {
        try {
            this.stopPcm();
            if (typeof volume === 'number') this.setSoundCardVolume(volume, this._soundCardEnabled);
            const ctx = this.ensureAudio();
            if (!ctx || !base64 || !this._pcmGain) return;
            const bin = atob(base64);
            const len = bin.length;
            if (len === 0) return;
            const buf = ctx.createBuffer(1, len, Math.max(4000, Math.min(48000, sampleRate || 11025)));
            const ch = buf.getChannelData(0);
            for (let i = 0; i < len; i++) ch[i] = (bin.charCodeAt(i) - 128) / 128.0;
            const src = ctx.createBufferSource();
            src.buffer = buf;
            src.connect(this._pcmGain);
            src.onended = () => { if (this._pcmSource === src) this._pcmSource = null; };
            this._pcmSource = src;
            src.start();
        } catch (e) { }
    },

    stopPcm: function () {
        try {
            if (this._pcmSource) {
                this._pcmSource.stop();
                this._pcmSource.disconnect();
                this._pcmSource = null;
            }
        } catch (e) { }
    },

    playMidi: function (flatEvents, volume) {
        try {
            this.stopMidi();
            if (typeof volume === 'number') this.setSoundCardVolume(volume, this._soundCardEnabled);
            const ctx = this.ensureAudio();
            if (!ctx || !flatEvents || flatEvents.length < 4 || !this._midiGain) return;

            const events = [];
            let durationSec = 0;
            for (let i = 0; i + 3 < flatEvents.length; i += 4) {
                const tSec = flatEvents[i] / 1000.0;
                events.push({ t: tSec, st: flatEvents[i + 1], d1: flatEvents[i + 2], d2: flatEvents[i + 3], endT: 0 });
                if (tSec > durationSec) durationSec = tSec;
            }
            if (events.length === 0) return;
            durationSec = Math.max(durationSec + 0.25, 0.5);

            // Pre-pair each NoteOn with its NoteOff time so notes are sample-accurately stopped on the audio thread
            const pendingOn = new Map();
            for (let i = 0; i < events.length; i++) {
                const ev = events[i];
                const type = ev.st & 0xF0;
                const ch = ev.st & 0x0F;
                if (ch === 9) continue;
                const key = (ch << 8) | ev.d1;
                if (type === 0x90 && ev.d2 > 0) {
                    const prev = pendingOn.get(key);
                    if (prev) prev.endT = ev.t;
                    pendingOn.set(key, ev);
                } else if (type === 0x80 || (type === 0x90 && ev.d2 === 0)) {
                    const prev = pendingOn.get(key);
                    if (prev) { prev.endT = ev.t; pendingOn.delete(key); }
                }
            }
            for (const [, ev] of pendingOn) ev.endT = durationSec;

            // Hardware-clock lookahead scheduler: immune to Blazor SignalR / main-thread jitter up to 400ms
            const lookaheadSec = 0.45;
            const intervalMs = 50;
            const masterOut = this._midiGain;
            const percBuf = this._percBuffer;
            let idx = 0;
            let loopStartCtx = ctx.currentTime + 0.04;
            const activeNodes = new Set();

            const schedule = () => {
                if (!this._midiState || this._midiState.id !== stateId) return;
                const now = ctx.currentTime;
                const horizon = now + lookaheadSec;

                while (loopStartCtx < horizon) {
                    while (idx < events.length && loopStartCtx + events[idx].t <= horizon) {
                        const ev = events[idx++];
                        const startT = Math.max(now, loopStartCtx + ev.t);
                        const type = ev.st & 0xF0;
                        const ch = ev.st & 0x0F;
                        if (type !== 0x90 || ev.d2 <= 0) continue;

                        if (ch === 9) {
                            if (!percBuf) continue;
                            try {
                                const src = ctx.createBufferSource();
                                src.buffer = percBuf;
                                const g = ctx.createGain();
                                g.gain.value = (ev.d2 / 127) * 0.42;
                                src.connect(g);
                                g.connect(masterOut);
                                activeNodes.add(src);
                                src.onended = () => activeNodes.delete(src);
                                src.start(startT);
                            } catch (e) { }
                            continue;
                        }

                        try {
                            const freq = 440 * Math.pow(2, (ev.d1 - 69) / 12);
                            const osc = ctx.createOscillator();
                            osc.type = (ch % 3 === 0) ? 'triangle' : (ch % 3 === 1 ? 'sawtooth' : 'square');
                            osc.frequency.setValueAtTime(freq, startT);

                            const g = ctx.createGain();
                            const amp = Math.max(0.005, (ev.d2 / 127) * 0.24);
                            const endT = Math.max(startT + 0.02, loopStartCtx + (ev.endT || durationSec));
                            const releaseEnd = endT + 0.04;

                            g.gain.setValueAtTime(0.0001, startT);
                            g.gain.linearRampToValueAtTime(amp, startT + 0.008);
                            g.gain.setValueAtTime(amp, Math.max(startT + 0.009, endT - 0.005));
                            g.gain.exponentialRampToValueAtTime(0.0001, releaseEnd);

                            osc.connect(g);
                            g.connect(masterOut);
                            activeNodes.add(osc);
                            osc.onended = () => { activeNodes.delete(osc); try { osc.disconnect(); g.disconnect(); } catch (e) { } };
                            osc.start(startT);
                            osc.stop(releaseEnd + 0.01);
                        } catch (e) { }
                    }

                    if (idx >= events.length) {
                        idx = 0;
                        loopStartCtx += durationSec;
                    } else {
                        break;
                    }
                }
            };

            const stateId = (this._midiSeq = (this._midiSeq || 0) + 1);
            const timer = setInterval(schedule, intervalMs);
            this._midiState = { id: stateId, timer, activeNodes };
            schedule();
        } catch (e) { }
    },

    stopMidi: function () {
        try {
            if (this._midiState) {
                clearInterval(this._midiState.timer);
                for (const node of this._midiState.activeNodes) {
                    try { node.stop(); node.disconnect(); } catch (e) { }
                }
                this._midiState.activeNodes.clear();
                this._midiState = null;
            }
        } catch (e) { }
    },

    _flushIndexedToCanvas: function (canvasId) {
        const cache = this._gfxCache[canvasId];
        if (!cache || !cache.pixels || !cache.palette) return;
        const { ctx, imgData, pixels, palette, width, height } = cache;
        const dst = imgData.data;
        const len = Math.min(pixels.length, width * height);
        for (let i = 0; i < len; i++) {
            const idx = pixels[i];
            const d = i << 2;
            if (idx === 0) {
                dst[d] = 0; dst[d + 1] = 0; dst[d + 2] = 0; dst[d + 3] = 0;
            } else {
                const p = idx * 3;
                dst[d] = palette[p];
                dst[d + 1] = palette[p + 1];
                dst[d + 2] = palette[p + 2];
                dst[d + 3] = 255;
            }
        }
        ctx.putImageData(imgData, 0, 0);
    },

    renderIndexedFrame: function (canvasId, width, height, pixels, paletteRgb) {
        try {
            const canvas = document.getElementById(canvasId);
            if (!canvas || !pixels || pixels.length === 0) return;
            if (canvas.width !== width) canvas.width = width;
            if (canvas.height !== height) canvas.height = height;
            let cache = this._gfxCache[canvasId];
            if (!cache || cache.canvas !== canvas || cache.width !== width || cache.height !== height) {
                const ctx = canvas.getContext('2d');
                if (!ctx) return;
                cache = { canvas, ctx, width, height, imgData: ctx.createImageData(width, height), pixels: null, palette: null };
                this._gfxCache[canvasId] = cache;
            }
            cache.pixels = pixels;
            if (paletteRgb && paletteRgb.length >= 768) cache.palette = paletteRgb;
            this._flushIndexedToCanvas(canvasId);
        } catch (e) { }
    },

    updatePalette: function (canvasId, paletteRgb) {
        try {
            const cache = this._gfxCache[canvasId];
            if (!cache || !paletteRgb || paletteRgb.length < 768) return;
            cache.palette = paletteRgb;
            this._flushIndexedToCanvas(canvasId);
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
            delete this._gfxCache[canvasId];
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

    scrollLineIntoView: function (elementId, blockMode, flash) {
        const el = document.getElementById(elementId);
        if (el) {
            el.scrollIntoView({ behavior: 'smooth', block: blockMode || 'center' });
            if (flash) {
                el.classList.remove('line-jump-flash');
                void el.offsetWidth;
                el.classList.add('line-jump-flash');
                setTimeout(() => el.classList.remove('line-jump-flash'), 1600);
            }
        }
    },

    triggerDownload: function (url, fileName) {
        const a = document.createElement('a');
        a.href = url;
        if (fileName) a.download = fileName;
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

            let lo = minPct || 25;
            let hi = maxPct || 75;
            // Ensure the main workspace left column never collapses narrower than a legible CRT screen
            if (containerId === 'workspace-main' || containerId === 'left-column-host') {
                const minLeftPx = Math.min(rect.width * 0.65, containerId === 'left-column-host' ? 340 : 380);
                const minRightPx = Math.min(rect.width * 0.45, 300);
                lo = Math.max(lo, (minLeftPx / rect.width) * 100);
                hi = Math.min(hi, ((rect.width - minRightPx - 8) / rect.width) * 100);
                if (hi < lo) { lo = 50; hi = 50; }
            }

            const rawPct = ((e.clientX - rect.left) / rect.width) * 100;
            const clamped = Math.max(lo, Math.min(hi, rawPct));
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
        let activeTouchPointerId = null;

        const sendCoords = function (clientX, clientY, mask, force) {
            const now = performance.now();
            if (!force && now - lastMoveTs < 24) return;
            lastMoveTs = now;
            const rect = el.getBoundingClientRect();
            if (rect.width <= 0 || rect.height <= 0) return;
            const nx = Math.max(0, Math.min(1, (clientX - rect.left) / rect.width));
            const ny = Math.max(0, Math.min(1, (clientY - rect.top) / rect.height));
            // bit0=LMB, bit1=RMB, bit2=MMB matches MS-DOS INT 33h AX=3 BX directly
            try { dotNetRef.invokeMethodAsync('OnCrtMouse', nx, ny, mask); } catch (_) { }
        };

        el.addEventListener('pointerdown', function (e) {
            window.qbasicStudio.ensureAudio();
            if (e.pointerType === 'touch' || e.pointerType === 'pen') {
                activeTouchPointerId = e.pointerId;
                try { el.setPointerCapture(e.pointerId); } catch (_) { }
                // Touch acts as left-button press at exact coordinates (INT 33h mouse parity)
                sendCoords(e.clientX, e.clientY, 1, true);
            } else {
                sendCoords(e.clientX, e.clientY, (e.buttons || 0) & 7, true);
            }
        });

        el.addEventListener('pointermove', function (e) {
            if (e.pointerType === 'touch' || e.pointerType === 'pen') {
                if (activeTouchPointerId !== e.pointerId) return;
                sendCoords(e.clientX, e.clientY, 1, false);
            } else {
                sendCoords(e.clientX, e.clientY, (e.buttons || 0) & 7, false);
            }
        });

        const endPointer = function (e) {
            if (e.pointerType === 'touch' || e.pointerType === 'pen') {
                if (activeTouchPointerId !== e.pointerId) return;
                activeTouchPointerId = null;
                try { el.releasePointerCapture(e.pointerId); } catch (_) { }
                sendCoords(e.clientX, e.clientY, 0, true);
            } else {
                sendCoords(e.clientX, e.clientY, (e.buttons || 0) & 7, true);
            }
        };

        el.addEventListener('pointerup', endPointer);
        el.addEventListener('pointercancel', endPointer);
        el.addEventListener('contextmenu', function (e) { e.preventDefault(); });
    },

    positionImagePopover: function (popoverEl, clientX, clientY) {
        if (!popoverEl) return;
        const margin = 10;
        const gap = 14;
        const vw = window.innerWidth || document.documentElement.clientWidth || 1280;
        const vh = window.innerHeight || document.documentElement.clientHeight || 720;

        const panel = popoverEl.closest('.internals-panel');
        let minX = margin;
        let maxX = vw - margin;
        let minY = margin;
        let maxY = vh - margin;

        if (panel) {
            const pRect = panel.getBoundingClientRect();
            // Keep popover within the Internals panel horizontal bounds (so right-side Internals never spills over CRT)
            if (pRect.width >= 280) {
                minX = Math.max(margin, pRect.left + margin);
                maxX = Math.min(vw - margin, pRect.right - margin);
            }
            if (pRect.height >= 160) {
                minY = Math.max(margin, pRect.top + margin);
                maxY = Math.min(vh - margin, pRect.bottom - margin);
            }
        }

        popoverEl.style.maxWidth = Math.max(220, Math.floor(maxX - minX)) + 'px';
        const rect = popoverEl.getBoundingClientRect();
        const pw = Math.max(rect.width || 280, 220);
        const ph = Math.max(rect.height || 240, 140);

        // Prefer to the right of cursor; flip left of cursor if it would overflow right bound
        let left = clientX + gap;
        if (left + pw > maxX) {
            left = clientX - pw - gap;
        }
        left = Math.max(minX, Math.min(left, maxX - pw));

        let top = clientY - 24;
        if (top + ph > maxY) {
            top = maxY - ph;
        }
        top = Math.max(minY, top);

        popoverEl.style.left = Math.round(left) + 'px';
        popoverEl.style.top = Math.round(top) + 'px';
    }
};
