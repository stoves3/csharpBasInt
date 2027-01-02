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

    _isLittleEndian: (new Uint8Array(new Uint32Array([0x11223344]).buffer))[0] === 0x44,

    _rebuildPalette32: function (cache, paletteRgb) {
        cache.palette = paletteRgb;
        const pal32 = cache.pal32 || (cache.pal32 = new Uint32Array(256));
        if (this._isLittleEndian) {
            for (let i = 0, p = 0; i < 256; i++, p += 3) {
                pal32[i] = (0xFF000000 | (paletteRgb[p + 2] << 16) | (paletteRgb[p + 1] << 8) | paletteRgb[p]) >>> 0;
            }
        } else {
            for (let i = 0, p = 0; i < 256; i++, p += 3) {
                pal32[i] = (((paletteRgb[p] << 24) | (paletteRgb[p + 1] << 16) | (paletteRgb[p + 2] << 8) | 0xFF) >>> 0);
            }
        }
    },

    _flushIndexedToCanvas: function (canvasId) {
        const cache = this._gfxCache[canvasId];
        if (!cache || !cache.pixels || !cache.pal32) return;
        const { ctx, imgData, dst32, pixels, pal32, width, height } = cache;
        const len = Math.min(pixels.length, width * height);
        for (let i = 0; i < len; i++) {
            dst32[i] = pal32[pixels[i]];
        }
        ctx.putImageData(imgData, 0, 0);
    },

    renderIndexedFrame: function (canvasId, width, height, pixels, paletteRgb) {
        try {
            const canvas = document.getElementById(canvasId);
            if (!canvas || !pixels || pixels.length === 0) return false;
            if (canvas.width !== width) canvas.width = width;
            if (canvas.height !== height) canvas.height = height;
            let cache = this._gfxCache[canvasId];
            if (!cache || cache.canvas !== canvas || cache.width !== width || cache.height !== height) {
                const ctx = canvas.getContext('2d');
                if (!ctx) return false;
                const imgData = ctx.createImageData(width, height);
                const dst32 = new Uint32Array(imgData.data.buffer);
                cache = { canvas, ctx, width, height, imgData, dst32, pixels: null, palette: null, pal32: null };
                this._gfxCache[canvasId] = cache;
            }
            cache.pixels = pixels;
            if (paletteRgb && paletteRgb.length >= 768) {
                this._rebuildPalette32(cache, paletteRgb);
            }
            if (!cache.pal32) return false;
            this._flushIndexedToCanvas(canvasId);
            return true;
        } catch (e) {
            return false;
        }
    },

    updatePalette: function (canvasId, paletteRgb) {
        try {
            const canvas = document.getElementById(canvasId);
            const cache = this._gfxCache[canvasId];
            if (!canvas || !cache || cache.canvas !== canvas || !cache.pixels || !paletteRgb || paletteRgb.length < 768) return false;
            this._rebuildPalette32(cache, paletteRgb);
            this._flushIndexedToCanvas(canvasId);
            return true;
        } catch (e) {
            return false;
        }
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
            if (e.key === 'Alt') {
                e.preventDefault();
                return;
            }
            if (e.altKey && (/^[0-9]$/.test(e.key) || /^Numpad[0-9]$/.test(e.code || ''))) {
                e.preventDefault();
                return;
            }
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

    scrollToBottom: function (elementId) {
        const el = document.getElementById(elementId);
        if (el) el.scrollTop = el.scrollHeight;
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
    },

    // ---- GitHub Issue Reporter Helpers ----
    _issueAttachments: [],
    _issuePasteHandler: null,
    _issueDotNetRef: null,
    _issueDraftKey: 'csharpBasInt.issueDraft.v1',

    collectBrowserInfo: async function () {
        const ua = navigator.userAgent || '';
        let browser = 'Unknown';
        let os = 'Unknown';

        // Prefer User-Agent Client Hints when available
        try {
            if (navigator.userAgentData && navigator.userAgentData.getHighEntropyValues) {
                const he = await navigator.userAgentData.getHighEntropyValues(['fullVersionList', 'platform', 'platformVersion']);
                const brands = (he.fullVersionList || navigator.userAgentData.brands || [])
                    .filter(b => b.brand && !/not.?a.?brand/i.test(b.brand));
                const pick = brands.find(b => /edge|chrome|brave|opera|firefox/i.test(b.brand)) || brands[0];
                if (pick) browser = `${pick.brand} ${pick.version || ''}`.trim();
                if (he.platform) os = `${he.platform}${he.platformVersion ? ' ' + he.platformVersion : ''}`.trim();
            }
        } catch { }

        if (browser === 'Unknown') {
            const matchers = [
                ['Edge', /Edg\/([\d.]+)/],
                ['Opera', /OPR\/([\d.]+)/],
                ['Firefox', /Firefox\/([\d.]+)/],
                ['Chrome', /Chrome\/([\d.]+)/],
                ['Safari', /Version\/([\d.]+).*Safari/]
            ];
            for (const [name, rx] of matchers) {
                const m = ua.match(rx);
                if (m) { browser = `${name} ${m[1]}`; break; }
            }
        }

        if (os === 'Unknown') {
            if (/Windows NT 10\.0/.test(ua)) os = 'Windows 10/11';
            else if (/Windows NT 6\.3/.test(ua)) os = 'Windows 8.1';
            else if (/Windows NT 6\.1/.test(ua)) os = 'Windows 7';
            else if (/Mac OS X ([\d_]+)/.test(ua)) os = 'macOS ' + ua.match(/Mac OS X ([\d_]+)/)[1].replace(/_/g, '.');
            else if (/CrOS/.test(ua)) os = 'ChromeOS';
            else if (/Android ([\d.]+)/.test(ua)) os = 'Android ' + ua.match(/Android ([\d.]+)/)[1];
            else if (/iPhone|iPad|iPod/.test(ua)) os = 'iOS';
            else if (/Linux/.test(ua)) os = 'Linux';
        }

        // Best-effort Incognito/Private detection (browsers intentionally hide definitive state)
        let incognito = 'Unknown (not reliably exposed by browser)';
        try {
            if (navigator.storage && navigator.storage.estimate) {
                const est = await navigator.storage.estimate();
                if (est && typeof est.quota === 'number') {
                    const quotaMb = Math.round(est.quota / (1024 * 1024));
                    if (est.quota < 200 * 1024 * 1024) {
                        incognito = `Likely Private/Incognito (quota ~${quotaMb} MB, best-effort)`;
                    } else {
                        incognito = `Likely Standard (quota ~${quotaMb} MB, best-effort)`;
                    }
                }
            }
        } catch { }

        const dpr = window.devicePixelRatio || 1;
        let zoomPct = Math.round(dpr * 100);
        try {
            if (window.outerWidth > 0 && window.innerWidth > 0 && !/Mobi|Android/i.test(ua)) {
                const ratio = window.outerWidth / window.innerWidth;
                if (ratio > 0.25 && ratio < 5) {
                    zoomPct = Math.round(ratio * 100);
                }
            }
        } catch { }

        return {
            browserNameAndVersion: browser,
            operatingSystem: os,
            incognitoOrPrivate: incognito,
            browserProfile: 'Not exposed by browser APIs',
            viewport: `${window.innerWidth}x${window.innerHeight} (screen ${screen.width}x${screen.height}, DPR ${dpr.toFixed(2)})`,
            zoomLevel: `~${zoomPct}% (estimated)`,
            userAgent: ua
        };
    },

    captureCrtNoScanlines: function () {
        try {
            const gfxCanvas = document.getElementById('qbasic-gfx-canvas');
            if (gfxCanvas && gfxCanvas.width > 0 && gfxCanvas.height > 0) {
                const out = document.createElement('canvas');
                // Cap width at 640px for low file size while preserving aspect ratio
                const scale = gfxCanvas.width > 640 ? 640 / gfxCanvas.width : 1;
                out.width = Math.max(1, Math.round(gfxCanvas.width * scale));
                out.height = Math.max(1, Math.round(gfxCanvas.height * scale));
                const ctx = out.getContext('2d');
                ctx.imageSmoothingEnabled = false;
                ctx.drawImage(gfxCanvas, 0, 0, out.width, out.height);
                const jpegUrl = out.toDataURL('image/jpeg', 0.72);
                const pngUrl = out.toDataURL('image/png');
                return pngUrl.length < jpegUrl.length ? pngUrl : jpegUrl;
            }

            const screenEl = document.getElementById('qbasic-crt-screen');
            if (!screenEl) return null;
            const rows = screenEl.querySelectorAll('.crt-row');
            if (!rows || rows.length === 0) return null;

            const charW = 8;
            const charH = 14;
            const numRows = rows.length;
            let numCols = 80;
            const firstText = rows[0].textContent || '';
            if (firstText.length > 0 && firstText.length <= 42) numCols = 40;

            const out = document.createElement('canvas');
            out.width = numCols * charW;
            out.height = numRows * charH;
            const ctx = out.getContext('2d');
            const bgColor = window.getComputedStyle(screenEl).backgroundColor || '#000000';
            ctx.fillStyle = bgColor;
            ctx.fillRect(0, 0, out.width, out.height);
            ctx.font = 'bold 12px monospace';
            ctx.textBaseline = 'top';

            for (let r = 0; r < numRows; r++) {
                const rowEl = rows[r];
                let x = 0;
                const nodes = rowEl.childNodes;
                for (let n = 0; n < nodes.length; n++) {
                    const node = nodes[n];
                    const txt = node.textContent || '';
                    if (!txt) continue;
                    let fg = '#c0c0c0';
                    let bg = null;
                    if (node.nodeType === 1) {
                        const cs = window.getComputedStyle(node);
                        fg = cs.color || fg;
                        if (cs.backgroundColor && cs.backgroundColor !== 'rgba(0, 0, 0, 0)' && cs.backgroundColor !== 'transparent') {
                            bg = cs.backgroundColor;
                        }
                    }
                    if (bg) {
                        ctx.fillStyle = bg;
                        ctx.fillRect(x, r * charH, txt.length * charW, charH);
                    }
                    ctx.fillStyle = fg;
                    for (let c = 0; c < txt.length; c++) {
                        ctx.fillText(txt[c], x + c * charW, r * charH + 1);
                    }
                    x += txt.length * charW;
                }
            }
            const pngUrl = out.toDataURL('image/png');
            const jpegUrl = out.toDataURL('image/jpeg', 0.72);
            return pngUrl.length < jpegUrl.length ? pngUrl : jpegUrl;
        } catch {
            return null;
        }
    },

    loadIssueDraft: function () {
        try {
            const raw = localStorage.getItem(this._issueDraftKey);
            if (!raw) return null;
            return JSON.parse(raw);
        } catch {
            return null;
        }
    },

    saveIssueDraft: function (draft) {
        try {
            localStorage.setItem(this._issueDraftKey, JSON.stringify(draft || {}));
        } catch { }
    },

    clearIssueDraft: function () {
        try {
            localStorage.removeItem(this._issueDraftKey);
        } catch { }
        this._issueAttachments = [];
        try {
            const fileEl = document.getElementById('issue-file-input');
            if (fileEl) fileEl.value = '';
        } catch { }
    },

    getIssueAttachmentsMeta: function () {
        return this._issueAttachments.map((a, idx) => ({
            index: idx,
            fileName: a.file.name,
            contentType: a.file.type || '',
            byteLength: a.file.size,
            isImage: a.isImage,
            isClipboardPaste: a.isClipboardPaste,
            previewUrl: a.previewUrl || null
        }));
    },

    _makeUniquePastedImageName: function (origName, mime) {
        const allowedExts = ['.png', '.gif', '.jpg', '.jpeg', '.svg', '.bmp', '.tif', '.tiff'];
        const extFromMime = {
            'image/png': '.png',
            'image/gif': '.gif',
            'image/jpeg': '.jpg',
            'image/jpg': '.jpg',
            'image/svg+xml': '.svg',
            'image/bmp': '.bmp',
            'image/x-ms-bmp': '.bmp',
            'image/tiff': '.tiff'
        };
        let ext = '';
        if (origName && origName.includes('.')) {
            const candidate = origName.slice(origName.lastIndexOf('.')).toLowerCase();
            if (allowedExts.includes(candidate)) ext = candidate;
        }
        if (!ext) {
            ext = extFromMime[(mime || '').toLowerCase()] || '.png';
        }
        const existing = new Set((this._issueAttachments || []).map(a => (a.file?.name || '').toLowerCase()));
        let seq = (this._issuePasteSeq || 0) + 1;
        while (existing.has(`pasted-image-${seq}${ext}`.toLowerCase())) {
            seq++;
        }
        this._issuePasteSeq = seq;
        return `pasted-image-${seq}${ext}`;
    },

    _validateAndAddIssueFile: function (file, isClipboardPaste) {
        if (!file) return { ok: false, error: 'Empty file.' };
        const allowedExts = ['.png', '.gif', '.jpg', '.jpeg', '.svg', '.bmp', '.tif', '.tiff'];
        const allowedMimes = ['image/png', 'image/gif', 'image/jpeg', 'image/jpg', 'image/svg+xml', 'image/bmp', 'image/x-ms-bmp', 'image/tiff'];
        const mime = (file.type || '').toLowerCase();
        const rawName = file.name || (isClipboardPaste ? 'pasted-image.png' : 'attachment.bin');
        const dotIdx = rawName.lastIndexOf('.');
        const ext = dotIdx >= 0 ? rawName.slice(dotIdx).toLowerCase() : '';
        const looksLikeImage = mime.startsWith('image/') || allowedExts.includes(ext);

        if (looksLikeImage) {
            if (!allowedExts.includes(ext) && !allowedMimes.includes(mime)) {
                return { ok: false, error: `Unsupported image format '${rawName}'. Allowed: PNG, GIF, JPEG, SVG, BMP, TIFF.` };
            }
            if (file.size > 10 * 1024 * 1024) {
                return { ok: false, error: `Image '${rawName}' (${(file.size / 1048576).toFixed(1)} MB) exceeds GitHub's 10 MB limit.` };
            }
        } else {
            if (file.size > 25 * 1024 * 1024) {
                return { ok: false, error: `File '${rawName}' (${(file.size / 1048576).toFixed(1)} MB) exceeds GitHub's 25 MB limit.` };
            }
        }

        // Always give clipboard-pasted images unique names so multiple pasted images never collide in inline Markdown.
        const finalName = (isClipboardPaste && looksLikeImage)
            ? this._makeUniquePastedImageName(file.name, mime)
            : rawName;
        const safeFile = (file.name === finalName)
            ? file
            : new File([file], finalName, { type: file.type || (looksLikeImage ? 'image/png' : 'application/octet-stream') });

        let previewUrl = null;
        if (looksLikeImage && file.size <= 10 * 1024 * 1024) {
            try { previewUrl = URL.createObjectURL(safeFile); } catch { }
        }

        this._issueAttachments.push({
            file: safeFile,
            isImage: looksLikeImage,
            isClipboardPaste: !!isClipboardPaste,
            previewUrl: previewUrl
        });
        return { ok: true, fileName: safeFile.name, isImage: looksLikeImage };
    },

    addIssueFilesFromInput: function (inputId) {
        const input = document.getElementById(inputId);
        const errors = [];
        if (input && input.files) {
            for (const f of input.files) {
                const res = this._validateAndAddIssueFile(f, false);
                if (!res.ok) errors.push(res.error);
            }
            input.value = '';
        }
        return {
            attachments: this.getIssueAttachmentsMeta(),
            errors: errors
        };
    },

    removeIssueAttachment: function (idx) {
        let removedFileName = null;
        if (idx >= 0 && idx < this._issueAttachments.length) {
            const removed = this._issueAttachments.splice(idx, 1)[0];
            if (removed) {
                removedFileName = removed.file ? removed.file.name : null;
                if (removed.previewUrl) {
                    try { URL.revokeObjectURL(removed.previewUrl); } catch { }
                }
            }
        }
        return {
            attachments: this.getIssueAttachmentsMeta(),
            removedFileName: removedFileName
        };
    },

    _insertTextAtTextareaCursor: function (textarea, insertText) {
        const val = textarea.value || '';
        const start = typeof textarea.selectionStart === 'number' ? textarea.selectionStart : val.length;
        const end = typeof textarea.selectionEnd === 'number' ? textarea.selectionEnd : start;
        const before = val.slice(0, start);
        const after = val.slice(end);

        const prefix = before.length === 0 ? '' : (before.endsWith('\n\n') ? '' : (before.endsWith('\n') ? '\n' : '\n\n'));
        const suffix = after.length === 0 ? '' : (after.startsWith('\n\n') ? '' : (after.startsWith('\n') ? '\n' : '\n\n'));

        const nextVal = before + prefix + insertText + suffix + after;
        const nextCaret = before.length + prefix.length + insertText.length + suffix.length;
        textarea.value = nextVal;
        try { textarea.setSelectionRange(nextCaret, nextCaret); } catch { }
        return nextVal;
    },

    attachIssuePasteListener: function (modalId, dotNetRef) {
        this.detachIssuePasteListener();
        this._issueDotNetRef = dotNetRef;
        this._issueModalId = modalId;
        this._issueDragDepth = 0;

        this._issuePasteHandler = (e) => {
            const modal = document.getElementById(modalId);
            if (!modal || !e.clipboardData || !e.clipboardData.items) return;
            const descEl = document.getElementById('issue-desc-input');
            const pastedIntoDesc = !!(descEl && document.activeElement === descEl);
            const errors = [];
            const insertedPlaceholders = [];
            let added = false;
            for (const item of e.clipboardData.items) {
                if (item.kind === 'file') {
                    const f = item.getAsFile();
                    if (f) {
                        const res = this._validateAndAddIssueFile(f, true);
                        if (res.ok) {
                            added = true;
                            if (pastedIntoDesc && res.isImage && res.fileName) {
                                insertedPlaceholders.push(`![${res.fileName}](attachment:${res.fileName})`);
                            }
                        } else {
                            errors.push(res.error);
                        }
                    }
                }
            }
            if ((added || errors.length > 0) && this._issueDotNetRef) {
                e.preventDefault();
                let updatedDescription = null;
                if (pastedIntoDesc && insertedPlaceholders.length > 0 && descEl) {
                    updatedDescription = this._insertTextAtTextareaCursor(descEl, insertedPlaceholders.join('\n\n'));
                }
                this._issueDotNetRef.invokeMethodAsync(
                    'OnClipboardAttachmentsChanged',
                    this.getIssueAttachmentsMeta(),
                    errors,
                    updatedDescription
                ).catch(() => { });
            }
        };

        const setDragHighlight = (active) => {
            const modal = document.getElementById(modalId);
            if (modal) modal.classList.toggle('is-dragover', active);
            const zone = document.getElementById('issue-drop-zone');
            if (zone) zone.classList.toggle('is-dragover', active);
        };

        const hasFiles = (e) => {
            const types = e.dataTransfer && e.dataTransfer.types;
            return !!(types && Array.from(types).includes('Files'));
        };

        this._issueDragEnterHandler = (e) => {
            const modal = document.getElementById(modalId);
            if (!modal || !hasFiles(e)) return;
            e.preventDefault();
            this._issueDragDepth++;
            setDragHighlight(true);
        };

        this._issueDragOverHandler = (e) => {
            const modal = document.getElementById(modalId);
            if (!modal || !hasFiles(e)) return;
            e.preventDefault();
            if (e.dataTransfer) e.dataTransfer.dropEffect = 'copy';
            setDragHighlight(true);
        };

        this._issueDragLeaveHandler = (e) => {
            if (!hasFiles(e)) return;
            this._issueDragDepth = Math.max(0, this._issueDragDepth - 1);
            if (this._issueDragDepth === 0) setDragHighlight(false);
        };

        this._issueDropHandler = (e) => {
            const modal = document.getElementById(modalId);
            if (!modal || !hasFiles(e)) return;
            e.preventDefault();
            this._issueDragDepth = 0;
            setDragHighlight(false);

            const files = e.dataTransfer && e.dataTransfer.files;
            if (!files || files.length === 0) return;

            const errors = [];
            let added = false;
            for (const f of files) {
                const res = this._validateAndAddIssueFile(f, false);
                if (res.ok) added = true;
                else errors.push(res.error);
            }
            if ((added || errors.length > 0) && this._issueDotNetRef) {
                this._issueDotNetRef.invokeMethodAsync(
                    'OnClipboardAttachmentsChanged',
                    this.getIssueAttachmentsMeta(),
                    errors,
                    null
                ).catch(() => { });
            }
        };

        document.addEventListener('paste', this._issuePasteHandler);
        document.addEventListener('dragenter', this._issueDragEnterHandler);
        document.addEventListener('dragover', this._issueDragOverHandler);
        document.addEventListener('dragleave', this._issueDragLeaveHandler);
        document.addEventListener('drop', this._issueDropHandler);
    },

    detachIssuePasteListener: function () {
        if (this._issuePasteHandler) {
            document.removeEventListener('paste', this._issuePasteHandler);
            this._issuePasteHandler = null;
        }
        if (this._issueDragEnterHandler) {
            document.removeEventListener('dragenter', this._issueDragEnterHandler);
            this._issueDragEnterHandler = null;
        }
        if (this._issueDragOverHandler) {
            document.removeEventListener('dragover', this._issueDragOverHandler);
            this._issueDragOverHandler = null;
        }
        if (this._issueDragLeaveHandler) {
            document.removeEventListener('dragleave', this._issueDragLeaveHandler);
            this._issueDragLeaveHandler = null;
        }
        if (this._issueDropHandler) {
            document.removeEventListener('drop', this._issueDropHandler);
            this._issueDropHandler = null;
        }
        if (this._issueModalId) {
            const modal = document.getElementById(this._issueModalId);
            if (modal) modal.classList.remove('is-dragover');
            const zone = document.getElementById('issue-drop-zone');
            if (zone) zone.classList.remove('is-dragover');
            this._issueModalId = null;
        }
        this._issueDragDepth = 0;
        this._issueDotNetRef = null;
    },

    submitIssueMultipart: async function (contextId, issueType, title, description, includeCrtScreenshot) {
        const fd = new FormData();
        fd.append('contextId', contextId || '');
        fd.append('issueType', issueType || 'Bug Report');
        fd.append('title', title || '');
        fd.append('description', description || '');
        fd.append('includeCrtScreenshot', includeCrtScreenshot ? 'true' : 'false');

        const clipIndices = [];
        for (let i = 0; i < this._issueAttachments.length; i++) {
            const a = this._issueAttachments[i];
            fd.append('files', a.file, a.file.name);
            if (a.isClipboardPaste) clipIndices.push(i);
        }
        fd.append('clipboardFlags', clipIndices.join(','));

        const resp = await fetch('/api/github-issue', { method: 'POST', body: fd });
        let data = null;
        try { data = await resp.json(); } catch { }
        if (!resp.ok) {
            return {
                ok: false,
                error: (data && data.message) ? data.message : `Submission failed (HTTP ${resp.status}).`
            };
        }
        return { ok: true, result: data };
    },

    copyTextToClipboard: async function (text) {
        try {
            await navigator.clipboard.writeText(text || '');
            return true;
        } catch {
            return false;
        }
    },

    registerFileDropTarget: function (targetId, inputId) {
        const target = document.getElementById(targetId);
        const input = document.getElementById(inputId);
        if (!target || !input) return false;
        if (target.dataset.dropBound === '1') return true;
        target.dataset.dropBound = '1';

        let depth = 0;
        const hasFiles = (e) => {
            if (!e.dataTransfer || !e.dataTransfer.types) return false;
            return Array.from(e.dataTransfer.types).includes('Files');
        };
        const setActive = (active) => {
            target.classList.toggle('is-dragover', active);
        };

        target.addEventListener('dragenter', (e) => {
            if (!hasFiles(e)) return;
            e.preventDefault();
            e.stopPropagation();
            depth++;
            setActive(true);
        });
        target.addEventListener('dragover', (e) => {
            if (!hasFiles(e)) return;
            e.preventDefault();
            e.stopPropagation();
            if (e.dataTransfer) e.dataTransfer.dropEffect = 'copy';
            setActive(true);
        });
        target.addEventListener('dragleave', (e) => {
            if (!hasFiles(e)) return;
            e.preventDefault();
            e.stopPropagation();
            depth = Math.max(0, depth - 1);
            if (depth === 0) setActive(false);
        });
        target.addEventListener('drop', (e) => {
            if (!hasFiles(e)) return;
            e.preventDefault();
            e.stopPropagation();
            depth = 0;
            setActive(false);
            const dropped = e.dataTransfer && e.dataTransfer.files;
            if (!dropped || dropped.length === 0) return;

            const currentInput = document.getElementById(inputId);
            if (!currentInput) return;
            try {
                const dt = new DataTransfer();
                for (let i = 0; i < dropped.length; i++) {
                    dt.items.add(dropped[i]);
                }
                currentInput.files = dt.files;
                currentInput.dispatchEvent(new Event('change', { bubbles: true }));
            } catch { }
        });
        return true;
    },

    _setNextLineOutsideHandler: null,

    attachSetNextLineOutsideClick: function (basAreaId, buttonId, dotNetRef) {
        this.detachSetNextLineOutsideClick();
        if (!dotNetRef) return;
        const handler = (e) => {
            const target = e.target;
            const basArea = document.getElementById(basAreaId);
            const btn = document.getElementById(buttonId);
            if (btn && target && btn.contains(target)) return;
            if (basArea && target && basArea.contains(target)) return;
            try {
                dotNetRef.invokeMethodAsync('CancelSetNextLineFromOutsideClick');
            } catch { }
        };
        this._setNextLineOutsideHandler = handler;
        document.addEventListener('click', handler, true);
    },

    detachSetNextLineOutsideClick: function () {
        if (this._setNextLineOutsideHandler) {
            document.removeEventListener('click', this._setNextLineOutsideHandler, true);
            this._setNextLineOutsideHandler = null;
        }
    },

    attachMobileKeyboard: function (inputId, dotNetRef) {
        const el = document.getElementById(inputId);
        if (!el || el.dataset.mobileKbdAttached === '1' || !dotNetRef) return;
        el.dataset.mobileKbdAttached = '1';

        const sendKey = (k) => {
            try { dotNetRef.invokeMethodAsync('OnMobileKeyboardKey', k); } catch { }
        };

        el.addEventListener('keydown', (e) => {
            if (e.key === 'Enter' || e.key === 'Backspace' || e.key === 'Escape' || e.key === 'Tab' ||
                e.key === 'ArrowUp' || e.key === 'ArrowDown' || e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
                e.preventDefault();
                sendKey(e.key);
                el.value = '';
            }
        });

        el.addEventListener('input', () => {
            const val = el.value;
            el.value = '';
            if (!val) return;
            for (const ch of val) {
                sendKey(ch);
            }
        });
    },

    focusMobileKeyboard: function (inputId) {
        const el = document.getElementById(inputId);
        if (!el) return;
        try {
            el.focus({ preventScroll: true });
            el.click();
        } catch {
            try { el.focus(); } catch { }
        }
    }
};
