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

    playPcm8: function (base64, sampleRate, volume) {
        try {
            this.stopPcm();
            const ctx = this.ensureAudio();
            if (!ctx || !base64) return;
            const bin = atob(base64);
            const len = bin.length;
            if (len === 0) return;
            const buf = ctx.createBuffer(1, len, Math.max(4000, Math.min(48000, sampleRate || 11025)));
            const ch = buf.getChannelData(0);
            for (let i = 0; i < len; i++) ch[i] = (bin.charCodeAt(i) - 128) / 128.0;
            const src = ctx.createBufferSource();
            src.buffer = buf;
            const gain = ctx.createGain();
            gain.gain.value = Math.max(0.02, Math.min(0.8, volume || 0.3));
            src.connect(gain);
            gain.connect(ctx.destination);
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
            const ctx = this.ensureAudio();
            if (!ctx || !flatEvents || flatEvents.length < 4) return;
            const events = [];
            let durationMs = 0;
            for (let i = 0; i + 3 < flatEvents.length; i += 4) {
                const t = flatEvents[i];
                events.push({ t, st: flatEvents[i + 1], d1: flatEvents[i + 2], d2: flatEvents[i + 3] });
                if (t > durationMs) durationMs = t;
            }
            if (events.length === 0) return;
            durationMs = Math.max(durationMs + 250, 500);
            const vol = Math.max(0.02, Math.min(0.5, volume || 0.25));
            const voices = new Map();
            let idx = 0;
            let loopStart = performance.now();

            const noteOff = (ch, note) => {
                const k = (ch << 8) | note;
                const v = voices.get(k);
                if (v) {
                    try {
                        const now = ctx.currentTime;
                        v.gain.gain.cancelScheduledValues(now);
                        v.gain.gain.setValueAtTime(Math.max(0.0001, v.gain.gain.value), now);
                        v.gain.gain.exponentialRampToValueAtTime(0.0001, now + 0.04);
                        v.osc.stop(now + 0.05);
                    } catch (e) { }
                    voices.delete(k);
                }
            };

            const playPerc = (vel) => {
                try {
                    const n = Math.floor(ctx.sampleRate * 0.06);
                    const b = ctx.createBuffer(1, n, ctx.sampleRate);
                    const d = b.getChannelData(0);
                    for (let i = 0; i < n; i++) d[i] = (Math.random() * 2 - 1) * Math.exp(-i / (n * 0.25));
                    const src = ctx.createBufferSource();
                    src.buffer = b;
                    const g = ctx.createGain();
                    g.gain.value = vol * (vel / 127) * 0.35;
                    src.connect(g);
                    g.connect(ctx.destination);
                    src.start();
                } catch (e) { }
            };

            const tick = () => {
                const elapsed = performance.now() - loopStart;
                while (idx < events.length && events[idx].t <= elapsed + 40) {
                    const ev = events[idx++];
                    const type = ev.st & 0xF0;
                    const ch = ev.st & 0x0F;
                    if (type === 0x90 && ev.d2 > 0) {
                        if (ch === 9) { playPerc(ev.d2); continue; }
                        noteOff(ch, ev.d1);
                        const freq = 440 * Math.pow(2, (ev.d1 - 69) / 12);
                        const osc = ctx.createOscillator();
                        osc.type = (ch % 3 === 0) ? 'triangle' : (ch % 3 === 1 ? 'sawtooth' : 'square');
                        osc.frequency.setValueAtTime(freq, ctx.currentTime);
                        const g = ctx.createGain();
                        const amp = Math.max(0.005, vol * (ev.d2 / 127) * 0.22);
                        g.gain.setValueAtTime(0.001, ctx.currentTime);
                        g.gain.linearRampToValueAtTime(amp, ctx.currentTime + 0.01);
                        osc.connect(g);
                        g.connect(ctx.destination);
                        osc.start();
                        voices.set((ch << 8) | ev.d1, { osc, gain: g });
                    } else if (type === 0x80 || (type === 0x90 && ev.d2 === 0)) {
                        noteOff(ch, ev.d1);
                    }
                }
                if (elapsed >= durationMs) {
                    for (const [k, v] of voices) { try { v.osc.stop(); } catch (e) { } }
                    voices.clear();
                    idx = 0;
                    loopStart = performance.now();
                }
            };

            const timer = setInterval(tick, 25);
            this._midiState = { timer, voices };
        } catch (e) { }
    },

    stopMidi: function () {
        try {
            if (this._midiState) {
                clearInterval(this._midiState.timer);
                for (const [, v] of this._midiState.voices) { try { v.osc.stop(); } catch (e) { } }
                this._midiState.voices.clear();
                this._midiState = null;
            }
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

    clearInputValue: function (elementId) {
        const el = document.getElementById(elementId);
        if (el) el.value = '';
    },

    scrollLineIntoView: function (elementId) {
        const el = document.getElementById(elementId);
        if (el) {
            el.scrollIntoView({ behavior: 'smooth', block: 'center' });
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
        const sendCoords = function (clientX, clientY, mask, force) {
            const now = performance.now();
            if (!force && now - lastMoveTs < 32) return;
            lastMoveTs = now;
            const rect = el.getBoundingClientRect();
            if (rect.width <= 0 || rect.height <= 0) return;
            const nx = Math.max(0, Math.min(1, (clientX - rect.left) / rect.width));
            const ny = Math.max(0, Math.min(1, (clientY - rect.top) / rect.height));
            try { dotNetRef.invokeMethodAsync('OnCrtMouse', nx, ny, mask); } catch (_) { }
        };

        const sendMouse = function (e, force) {
            // DOM e.buttons bit0=LMB, bit1=RMB, bit2=MMB matches MS-DOS INT 33h AX=3 BX directly!
            sendCoords(e.clientX, e.clientY, (e.buttons || 0) & 7, force);
        };

        el.addEventListener('mousemove', function (e) { sendMouse(e, false); });
        el.addEventListener('mousedown', function (e) { sendMouse(e, true); });
        el.addEventListener('mouseup', function (e) { sendMouse(e, true); });
        el.addEventListener('contextmenu', function (e) { e.preventDefault(); });

        // Mobile & touch screen CRT support (maps touch/drag -> INT 33h mouse and text-mode tap -> soft keyboard)
        let touchStartX = 0, touchStartY = 0, lastTouchX = 0, lastTouchY = 0, maxTouchMove = 0;
        const isMobileTouchView = () =>
            window.innerWidth <= 900 || (window.matchMedia && window.matchMedia('(pointer: coarse)').matches);

        el.addEventListener('touchstart', function (e) {
            if (!e.touches || e.touches.length === 0) return;
            const t = e.touches[0];
            touchStartX = lastTouchX = t.clientX;
            touchStartY = lastTouchY = t.clientY;
            maxTouchMove = 0;
            this.ensureAudio && this.ensureAudio();
            window.qbasicStudio.ensureAudio();
            sendCoords(t.clientX, t.clientY, 1, true);
        }, { passive: true });

        el.addEventListener('touchmove', function (e) {
            if (!e.touches || e.touches.length === 0) return;
            const t = e.touches[0];
            lastTouchX = t.clientX;
            lastTouchY = t.clientY;
            const dist = Math.hypot(t.clientX - touchStartX, t.clientY - touchStartY);
            if (dist > maxTouchMove) maxTouchMove = dist;
            if (el.classList.contains('is-graphics-mode')) {
                e.preventDefault();
            }
            sendCoords(t.clientX, t.clientY, 1, false);
        }, { passive: false });

        const endTouch = function (e) {
            sendCoords(lastTouchX, lastTouchY, 0, true);
            if (maxTouchMove < 10 && isMobileTouchView() && !el.classList.contains('is-graphics-mode')) {
                const kbd = document.getElementById('crt-mobile-kbd-input');
                if (kbd) kbd.focus({ preventScroll: true });
            }
        };

        el.addEventListener('touchend', endTouch, { passive: true });
        el.addEventListener('touchcancel', endTouch, { passive: true });
    }
};
